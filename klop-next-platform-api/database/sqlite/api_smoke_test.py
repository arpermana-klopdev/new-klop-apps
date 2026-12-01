#!/usr/bin/env python3
import hashlib
import json
import os
from pathlib import Path
import socket
import sqlite3
import subprocess
import sys
import tempfile
import threading
import time
import uuid
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timedelta, timezone
import urllib.error
import urllib.request


ROOT = Path(__file__).resolve().parents[2]
API_PROJECT = ROOT / "src" / "KLOP.Platform.Api"
API_DLL = API_PROJECT / "bin" / "Release" / "net10.0" / "KLOP.Platform.Api.dll"
PROVISIONER = ROOT / "database" / "sqlite" / "provision.py"
STUDIO_SOURCE = ROOT / "database" / "studio" / "v1.2" / "KlopPlatform.db"


def file_hash(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def free_port() -> int:
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


class ConnectionTrap:
    def __init__(self) -> None:
        self.listener = socket.socket()
        self.listener.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        self.listener.bind(("127.0.0.1", 0))
        self.listener.listen()
        self.listener.settimeout(0.1)
        self.port = self.listener.getsockname()[1]
        self.count = 0
        self.stopping = threading.Event()
        self.thread = threading.Thread(target=self._accept, daemon=True)
        self.thread.start()

    def _accept(self) -> None:
        while not self.stopping.is_set():
            try:
                connection, _ = self.listener.accept()
            except TimeoutError:
                continue
            except OSError:
                return
            self.count += 1
            connection.close()

    def close(self) -> None:
        self.stopping.set()
        self.listener.close()
        self.thread.join(timeout=2)


def provision(output: Path) -> None:
    subprocess.run(
        [sys.executable, "-B", str(PROVISIONER), "--output", str(output)],
        check=True,
        cwd=ROOT,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
    )


def setup_personal_registration(runtime_path: Path) -> None:
    subprocess.run(
        [
            sys.executable,
            "-B",
            str(ROOT / "database" / "sqlite" / "setup_personal_registration.py"),
            "--runtime",
            str(runtime_path),
        ],
        check=True,
        cwd=ROOT,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
    )


def assert_provision_refused(output: Path, sidecars: list[Path], expected_code: int = 2) -> None:
    before_source = file_hash(STUDIO_SOURCE)
    before_output = file_hash(output) if output.is_file() else None
    before_sidecars = {path: path.read_bytes() for path in sidecars}
    result = subprocess.run(
        [sys.executable, "-B", str(PROVISIONER), "--output", str(output)],
        cwd=ROOT,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
    )
    assert result.returncode == expected_code, result.stdout
    assert file_hash(STUDIO_SOURCE) == before_source
    assert (file_hash(output) if output.is_file() else None) == before_output
    assert {path: path.read_bytes() for path in sidecars} == before_sidecars


def make_environment(
    runtime_path: Path,
    environment_name: str,
    temp_root: Path,
    sql_port: int,
    **overrides: str,
) -> dict[str, str]:
    environment = os.environ.copy()
    for key in (
        "KeyVault__VaultUri",
        "OTEL_EXPORTER_OTLP_ENDPOINT",
        "HTTP_PROXY",
        "HTTPS_PROXY",
        "ALL_PROXY",
    ):
        environment.pop(key, None)
    environment.update(
        {
            "ASPNETCORE_ENVIRONMENT": environment_name,
            "DOTNET_ENVIRONMENT": environment_name,
            "Database__Provider": "SQLite",
            "Database__SQLite__Path": str(runtime_path),
            "KeyVault__VaultUri": "",
            "AllowedHosts": "localhost;127.0.0.1",
            "Logging__File__Path": str(temp_root / "api.log"),
            "Sql__Server": f"127.0.0.1,{sql_port}",
            "Sql__Database": "unused-sqlite-smoke",
            "Sql__Authentication": "IntegratedSecurity",
        }
    )
    environment.update(overrides)
    return environment


def rejected_startup(environment: dict[str, str], expected_message: str | None) -> None:
    result = subprocess.run(
        ["dotnet", str(API_DLL)],
        cwd=API_PROJECT,
        env=environment,
        stdout=subprocess.PIPE,
        stderr=subprocess.STDOUT,
        text=True,
        timeout=45,
    )
    assert result.returncode != 0, result.stdout
    if expected_message is not None:
        assert expected_message in result.stdout, result.stdout
    else:
        assert "System.InvalidOperationException" in result.stdout, result.stdout


def get_json(opener: urllib.request.OpenerDirector, url: str) -> tuple[int, dict]:
    request = urllib.request.Request(url, headers={"Accept": "application/json"})
    try:
        response = opener.open(request, timeout=5)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        return response.status, json.loads(response.read())


def post_json(opener: urllib.request.OpenerDirector, url: str, data: dict) -> tuple[int, dict]:
    request = urllib.request.Request(
        url,
        data=json.dumps(data).encode(),
        headers={"Accept": "application/json", "Content-Type": "application/json"},
        method="POST",
    )
    try:
        response = opener.open(request, timeout=5)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        return response.status, json.loads(response.read())


def get_bytes(opener: urllib.request.OpenerDirector, url: str) -> tuple[int, dict, bytes]:
    request = urllib.request.Request(url, headers={"Accept": "application/pdf"})
    try:
        response = opener.open(request, timeout=5)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        return response.status, dict(response.headers), response.read()


def assert_envelope(value: dict, success: bool) -> None:
    assert set(value) == {"success", "data", "error", "meta"}, value
    assert value["success"] is success, value
    assert isinstance(value["meta"], dict) and value["meta"].get("requestId"), value


def smoke_host(
    runtime_path: Path,
    env: dict[str, str],
    directory: Path,
    registration_enabled: bool = False,
) -> None:
    port = free_port()
    url = f"http://127.0.0.1:{port}"
    env["ASPNETCORE_URLS"] = url
    output_log = (directory / "host-output.log").open("w+")
    process = subprocess.Popen(
        ["dotnet", str(API_DLL)],
        cwd=API_PROJECT,
        env=env,
        stdout=output_log,
        stderr=subprocess.STDOUT,
        text=True,
    )
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    try:
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            if process.poll() is not None:
                output_log.flush()
                output_log.seek(0)
                raise AssertionError(f"API host exited during startup:\n{output_log.read()}")
            try:
                status, live = get_json(opener, f"{url}/health/live")
                if status == 200 and live == {"status": "live"}:
                    break
            except (OSError, ValueError):
                time.sleep(0.1)
        else:
            raise AssertionError("API host did not become live.")

        assert get_json(opener, f"{url}/health/live") == (200, {"status": "live"})
        assert get_json(opener, f"{url}/health/ready") == (200, {"status": "healthy"})

        status, organizations = get_json(opener, f"{url}/api/v1/master/organization-types")
        assert status == 200
        assert_envelope(organizations, True)
        assert organizations["error"] is None
        with sqlite3.connect(runtime_path) as connection:
            expected_organizations = [
                {
                    "organizationTypeId": row[0],
                    "code": row[1],
                    "name": row[2],
                    "countryCode": row[3],
                }
                for row in connection.execute(
                    """
                    SELECT OrganizationTypeId, Code, Name, CountryCode
                    FROM mst__OrganizationTypes WHERE IsActive = 1
                    ORDER BY SortOrder, Code
                    """
                )
            ]
            expected_tenants = [
                {"code": row[0], "name": row[1]}
                for row in connection.execute(
                    """
                    SELECT Code, Name FROM mst__TenantTypes WHERE IsActive = 1
                    ORDER BY SortOrder, Code
                    """
                )
            ]
        assert organizations["data"] == expected_organizations, organizations
        assert len(expected_organizations) == 7

        status, tenants = get_json(opener, f"{url}/api/v1/master/tenant-types")
        assert status == 200
        assert_envelope(tenants, True)
        assert tenants["error"] is None
        assert tenants["data"] == expected_tenants, tenants
        assert len(expected_tenants) == 2

        status, protected = get_json(opener, f"{url}/api/v1/auth/me")
        assert status == 401, protected

        status, unavailable = post_json(
            opener,
            f"{url}/api/v1/auth/verify-email",
            {"userId": 1, "token": "synthetic-unavailable-flow-token"},
        )
        assert status == 503, unavailable
        assert set(unavailable) == {
            "type", "title", "status", "detail", "instance",
            "success", "error", "meta",
        }, unavailable
        assert unavailable["success"] is False
        assert unavailable["error"] == {
            "code": "FEATURE_UNAVAILABLE",
            "message": "This feature is temporarily unavailable with the selected provider.",
        }
        assert unavailable["title"] == "FEATURE_UNAVAILABLE"
        assert unavailable["status"] == 503
        assert unavailable["detail"] == unavailable["error"]["message"]
        assert unavailable["instance"] == "/api/v1/auth/verify-email"
        assert isinstance(unavailable["meta"], dict) and unavailable["meta"].get("requestId")
        assert str(runtime_path) not in json.dumps(unavailable)
        assert "synthetic-unavailable-flow-token" not in json.dumps(unavailable)

        if registration_enabled:
            exercise_registration(opener, url, runtime_path, directory)
        else:
            status, policy = get_json(opener, f"{url}/api/v1/auth/registration-policy")
            assert status == 200 and policy["data"]["allowedRegistrationTypes"] == [], policy
            status, missing_terms = get_json(
                opener, f"{url}/api/v1/public/legal/terms/current?registrationType=PERSONAL"
            )
            assert status == 404 and missing_terms["error"]["code"] == "TERMS_UNAVAILABLE", missing_terms
            status, rejected = post_json(
                opener,
                f"{url}/api/v1/auth/register",
                registration_payload("disabled@example.invalid", str(uuid.uuid4())),
            )
            assert status == 400 or status == 403, rejected
    finally:
        process.terminate()
        try:
            process.wait(timeout=10)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait(timeout=5)
        output_log.close()


def registration_payload(email: str, terms_id: str) -> dict:
    return {
        "email": email,
        "displayName": "Local SQLite E2E",
        "password": "Local-E2E-Password-567!",
        "registrationType": "PERSONAL",
        "termsDocumentVersionId": terms_id,
        "termsAccepted": True,
    }


def response_has_no_sensitive_values(response: dict, *values: str) -> None:
    encoded = json.dumps(response)
    for value in values:
        assert value not in encoded, response


def counts(connection: sqlite3.Connection, email: str) -> dict[str, int]:
    normalized = email.strip().upper()
    user = connection.execute(
        "SELECT UserId FROM iam__Users WHERE NormalizedEmail = ?", (normalized,)
    ).fetchone()
    user_id = user[0] if user else -1
    application = connection.execute(
        """
        SELECT ApplicationId, RequestId, CorrelationId
        FROM reg__RegistrationApplications WHERE UserId = ?
        """,
        (user_id,),
    ).fetchone()
    application_id = application[0] if application else -1
    consent_id = connection.execute(
        "SELECT ConsentId FROM leg__UserLegalConsents WHERE ApplicationId = ? LIMIT 1",
        (application_id,),
    ).fetchone() if application_id != -1 else None
    return {
        "users": connection.execute(
            "SELECT COUNT(*) FROM iam__Users WHERE NormalizedEmail = ?", (normalized,)
        ).fetchone()[0],
        "credentials": connection.execute(
            "SELECT COUNT(*) FROM iam__UserCredentials WHERE UserId = ?", (user_id,)
        ).fetchone()[0],
        "challenges": connection.execute(
            "SELECT COUNT(*) FROM iam__VerificationChallenges WHERE UserId = ?", (user_id,)
        ).fetchone()[0],
        "applications": connection.execute(
            "SELECT COUNT(*) FROM reg__RegistrationApplications WHERE UserId = ?", (user_id,)
        ).fetchone()[0],
        "history": connection.execute(
            "SELECT COUNT(*) FROM reg__RegistrationApplicationHistory WHERE ApplicationId = ?",
            (application_id,),
        ).fetchone()[0],
        "consents": connection.execute(
            "SELECT COUNT(*) FROM leg__UserLegalConsents WHERE ApplicationId = ?", (application_id,)
        ).fetchone()[0],
        "audits": connection.execute(
            "SELECT COUNT(*) FROM aud__AuditEvents WHERE RequestId = ? AND CorrelationId = ?",
            (application[1], application[2]) if application else ("", ""),
        ).fetchone()[0] if consent_id else 0,
    }


def registration_table_counts(connection: sqlite3.Connection) -> dict[str, int]:
    tables = (
        "iam__Users",
        "iam__UserCredentials",
        "iam__VerificationChallenges",
        "reg__RegistrationApplications",
        "reg__RegistrationApplicationHistory",
        "leg__UserLegalConsents",
        "aud__AuditEvents",
    )
    return {
        table: connection.execute(f'SELECT COUNT(*) FROM "{table}"').fetchone()[0]
        for table in tables
    }


def exercise_registration(
    opener: urllib.request.OpenerDirector, url: str, runtime_path: Path, directory: Path
) -> None:
    status, policy = get_json(opener, f"{url}/api/v1/auth/registration-policy")
    assert status == 200 and policy["data"]["allowedRegistrationTypes"] == ["PERSONAL"], policy

    status, terms = get_json(
        opener, f"{url}/api/v1/public/legal/terms/current?registrationType=PERSONAL"
    )
    if status != 200 or terms.get("success") is not True:
        output_log = directory / "host-output.log"
        host_output = output_log.read_text(errors="replace") if output_log.exists() else ""
        raise AssertionError(f"Current Terms request failed: {terms}\n{host_output}")
    metadata = terms["data"]
    assert metadata["registrationType"] == "PERSONAL"
    assert metadata["publicationStatus"] == "PUBLISHED"
    assert metadata["contentHash"] and metadata["version"] == "LOCAL-NONPRODUCTION-1.0"
    status, headers, pdf = get_bytes(opener, f"{url}{metadata['documentUrl']}")
    assert status == 200 and headers.get("Content-Type", "").startswith("application/pdf")
    assert pdf.startswith(b"%PDF-") and b"NON-PRODUCTION LOCAL TEST FIXTURE" in pdf
    assert hashlib.sha256(pdf).hexdigest() == metadata["contentHash"]

    with sqlite3.connect(runtime_path) as connection:
        storage_reference, original_title = connection.execute(
            "SELECT StorageReference, Title FROM leg__LegalDocumentVersions WHERE DocumentVersionId = ?",
            (metadata["documentVersionId"].replace("-", ""),),
        ).fetchone()
    legal_file = runtime_path.parent / "legal-documents" / f"{storage_reference}.pdf"
    original_pdf = legal_file.read_bytes()

    def reject_unavailable_document(email: str) -> None:
        with sqlite3.connect(runtime_path) as connection:
            before = registration_table_counts(connection)
        status, response = post_json(
            opener, f"{url}/api/v1/auth/register",
            registration_payload(email, metadata["documentVersionId"]),
        )
        assert status == 503 and response["error"]["code"] == "LEGAL_DOCUMENT_UNAVAILABLE", response
        response_has_no_sensitive_values(response, email, "Local-E2E-Password-567!")
        with sqlite3.connect(runtime_path) as connection:
            assert registration_table_counts(connection) == before
            assert counts(connection, email) == {
                "users": 0, "credentials": 0, "challenges": 0, "applications": 0,
                "history": 0, "consents": 0, "audits": 0,
            }

    with sqlite3.connect(runtime_path) as connection:
        connection.execute(
            """
            UPDATE leg__LegalDocumentVersions SET Title = ''
            WHERE DocumentVersionId = ?
            """,
            (metadata["documentVersionId"].replace("-", ""),),
        )
    try:
        reject_unavailable_document("invalid-terms-metadata@example.invalid")
    finally:
        with sqlite3.connect(runtime_path) as connection:
            connection.execute(
                """
                UPDATE leg__LegalDocumentVersions SET Title = ?
                WHERE DocumentVersionId = ?
                """,
                (original_title, metadata["documentVersionId"].replace("-", "")),
            )

    legal_file.write_bytes(b"%PDF-corrupt")
    try:
        reject_unavailable_document("corrupt-terms-pdf@example.invalid")
    finally:
        legal_file.write_bytes(original_pdf)

    legal_file.unlink()
    try:
        reject_unavailable_document("missing-terms-pdf@example.invalid")
    finally:
        legal_file.write_bytes(original_pdf)

    email = "sqlite-registration-e2e@example.invalid"
    password = "Local-E2E-Password-567!"
    payload = registration_payload(email, metadata["documentVersionId"])
    status, accepted = post_json(opener, f"{url}/api/v1/auth/register", payload)
    assert status == 202, accepted
    assert_envelope(accepted, True)
    assert "no verification email is delivered" in accepted["data"]["message"]
    response_has_no_sensitive_values(accepted, email, password, metadata["contentHash"])

    with sqlite3.connect(runtime_path) as connection:
        connection.row_factory = sqlite3.Row
        user = connection.execute(
            "SELECT UserId, Email, NormalizedEmail, DisplayName, EmailVerifiedAtUtc, IsActive "
            "FROM iam__Users WHERE NormalizedEmail = ?",
            (email.upper(),),
        ).fetchone()
        assert user and user["Email"] == email and user["IsActive"] == 1
        assert user["EmailVerifiedAtUtc"] is None
        credential = connection.execute(
            "SELECT PasswordHash FROM iam__UserCredentials WHERE UserId = ?", (user["UserId"],)
        ).fetchone()
        encoded_hash = credential["PasswordHash"]
        assert encoded_hash.startswith("pbkdf2-sha256$") and password not in encoded_hash
        _, iterations, salt, digest = encoded_hash.split("$")
        import base64
        import hashlib as hashlib_module
        assert hashlib_module.pbkdf2_hmac(
            "sha256", password.encode(), base64.b64decode(salt), int(iterations), dklen=32
        ) == base64.b64decode(digest)
        challenge = connection.execute(
            """
            SELECT c.TokenHash, c.ExpiresAtUtc, p.Code
            FROM iam__VerificationChallenges c
            JOIN mst__VerificationPurposes p ON p.VerificationPurposeId = c.VerificationPurposeId
            WHERE c.UserId = ?
            """,
            (user["UserId"],),
        ).fetchone()
        assert challenge and len(challenge["TokenHash"]) == 32
        assert challenge["ExpiresAtUtc"] > datetime.now(timezone.utc).isoformat()
        assert challenge["Code"] == "EMAIL_CONFIRMATION"
        application = connection.execute(
            """
            SELECT a.ApplicationId, a.IsCurrent, a.TenantId, s.Code
            FROM reg__RegistrationApplications a
            JOIN mst__TenantTypes t ON t.TenantTypeId = a.TenantTypeId
            JOIN mst__OnboardingStatuses s ON s.OnboardingStatusId = a.OnboardingStatusId
            WHERE a.UserId = ?
            """,
            (user["UserId"],),
        ).fetchone()
        assert application and application["IsCurrent"] == 1
        assert application["TenantId"] is None and application["Code"] == "DRAFT"
        history = connection.execute(
            """
            SELECT EventCode, RequestId, CorrelationId
            FROM reg__RegistrationApplicationHistory WHERE ApplicationId = ?
            """,
            (application["ApplicationId"],),
        ).fetchone()
        assert history and history["EventCode"] == "REGISTRATION_ACCEPTED"
        consent = connection.execute(
            """
            SELECT DocumentVersionId, DocumentContentHash, ConsentPurposeCode, SourceCode,
                   RequestId, CorrelationId
            FROM leg__UserLegalConsents WHERE ApplicationId = ?
            """,
            (application["ApplicationId"],),
        ).fetchone()
        assert consent and consent["DocumentVersionId"] == metadata["documentVersionId"].replace("-", "")
        assert consent["DocumentContentHash"].hex() == metadata["contentHash"]
        assert consent["ConsentPurposeCode"] == "TERMS_AND_CONDITIONS"
        assert consent["SourceCode"] == "PUBLIC_REGISTRATION"
        assert consent["RequestId"] == history["RequestId"]
        assert consent["CorrelationId"] == history["CorrelationId"]
        audits = list(connection.execute(
            """
            SELECT TargetType, ChangeSummaryJson FROM aud__AuditEvents
            WHERE RequestId = ? AND CorrelationId = ?
            ORDER BY AuditEventId
            """,
            (history["RequestId"], history["CorrelationId"]),
        ))
        assert [row["TargetType"] for row in audits] == ["LEGAL_CONSENT", "USER"]
        summaries = " ".join(row["ChangeSummaryJson"] or "" for row in audits)
        assert email not in summaries and password not in summaries
        forbidden = ("ten__Tenants", "ten__TenantMemberships", "iam__PlatformRoleAssignments",
                     "iam__TenantRoleAssignments", "iam__AuthSessions", "iam__RefreshTokens")
        assert all(connection.execute(f'SELECT COUNT(*) FROM "{table}"').fetchone()[0] == 0
                   for table in forbidden)

        initial_counts = counts(connection, email)
    assert initial_counts["users"] == initial_counts["credentials"] == 1
    assert initial_counts["challenges"] == initial_counts["applications"] == 1
    assert initial_counts["history"] == initial_counts["consents"] == 1
    assert initial_counts["audits"] == 2
    assert password.encode() not in runtime_path.read_bytes()

    duplicate_payload = dict(payload)
    duplicate_payload["email"] = f"  {email.upper()}  "
    status, duplicate = post_json(opener, f"{url}/api/v1/auth/register", duplicate_payload)
    assert status == 202 and duplicate["data"] == accepted["data"], duplicate
    with sqlite3.connect(runtime_path) as connection:
        assert counts(connection, email) == initial_counts

    old_id, future_id, organization_id = create_stale_terms(runtime_path, metadata["documentVersionId"])
    for invalid_id in (old_id, future_id, organization_id):
        status, response = post_json(
            opener, f"{url}/api/v1/auth/register", registration_payload(
                f"stale-{invalid_id}@example.invalid", str(uuid.UUID(invalid_id))
            )
        )
        if status != 409 or response.get("error", {}).get("code") != "TERMS_VERSION_OUTDATED":
            output_log = directory / "host-output.log"
            host_output = output_log.read_text(errors="replace") if output_log.exists() else ""
            raise AssertionError(f"Stale Terms rejection failed: {response}\n{host_output}")
        response_has_no_sensitive_values(response, "stale-" + invalid_id, password)

    status, response = post_json(
        opener, f"{url}/api/v1/auth/register",
        {**registration_payload("false-terms@example.invalid", metadata["documentVersionId"]),
         "termsAccepted": False},
    )
    assert status == 400, response
    status, response = post_json(
        opener, f"{url}/api/v1/auth/register",
        {**registration_payload("missing-terms@example.invalid", metadata["documentVersionId"]),
         "termsDocumentVersionId": str(uuid.UUID(int=0))},
    )
    assert status == 400, response
    status, response = post_json(
        opener, f"{url}/api/v1/auth/register",
        {**registration_payload("weak-password@example.invalid", metadata["documentVersionId"]),
         "password": "short"},
    )
    assert status == 400, response
    status, response = post_json(
        opener, f"{url}/api/v1/auth/register",
        {**registration_payload("organization@example.invalid", metadata["documentVersionId"]),
         "registrationType": "ORGANIZATION"},
    )
    assert status == 400 and response["error"]["code"] == "VALIDATION_FAILED", response

    with sqlite3.connect(runtime_path) as connection:
        connection.execute(
            """
            UPDATE cfg__SystemConfigurations SET ConfigurationValue = 'false'
            WHERE ConfigurationKey = 'registration.personal.enabled'
            """
        )
    status, response = post_json(
        opener, f"{url}/api/v1/auth/register",
        registration_payload("disabled-policy@example.invalid", metadata["documentVersionId"]),
    )
    assert status == 403 and response["error"]["code"] == "REGISTRATION_DISABLED", response
    with sqlite3.connect(runtime_path) as connection:
        connection.execute(
            """
            UPDATE cfg__SystemConfigurations SET ConfigurationValue = 'true'
            WHERE ConfigurationKey = 'registration.personal.enabled'
            """
        )
        connection.execute(
            """
            UPDATE cfg__SystemConfigurations SET ConfigurationValue = 'invalid'
            WHERE ConfigurationKey = 'legal.maximum_upload_bytes'
            """
        )
    status, response = post_json(
        opener, f"{url}/api/v1/auth/register",
        registration_payload("invalid-config@example.invalid", metadata["documentVersionId"]),
    )
    assert status == 503 and response["error"]["code"] == "FEATURE_UNAVAILABLE", response
    with sqlite3.connect(runtime_path) as connection:
        connection.execute(
            """
            UPDATE cfg__SystemConfigurations SET ConfigurationValue = '1048576'
            WHERE ConfigurationKey = 'legal.maximum_upload_bytes'
            """
        )
        connection.execute(
            """
            UPDATE mst__AuditResultTypes SET IsActive = 0 WHERE Code = 'SUCCESS'
            """
        )
    status, response = post_json(
        opener, f"{url}/api/v1/auth/register",
        registration_payload("missing-master@example.invalid", metadata["documentVersionId"]),
    )
    assert status == 503 and response["error"]["code"] == "FEATURE_UNAVAILABLE", response
    with sqlite3.connect(runtime_path) as connection:
        connection.execute("UPDATE mst__AuditResultTypes SET IsActive = 1 WHERE Code = 'SUCCESS'")
        connection.execute(
            """
            CREATE TRIGGER smoke_fail_registration_audit BEFORE INSERT ON aud__AuditEvents
            WHEN NEW.TargetType = 'USER'
            BEGIN SELECT RAISE(FAIL, 'injected late audit failure'); END
            """
        )
    status, response = post_json(
        opener, f"{url}/api/v1/auth/register",
        registration_payload("rollback@example.invalid", metadata["documentVersionId"]),
    )
    assert status == 500 and response["error"]["code"] == "SERVER_ERROR", response
    response_has_no_sensitive_values(response, "rollback@example.invalid", password, str(runtime_path))
    with sqlite3.connect(runtime_path) as connection:
        assert counts(connection, "rollback@example.invalid")["users"] == 0
        connection.execute("DROP TRIGGER smoke_fail_registration_audit")

    concurrent_email = "concurrent-registration@example.invalid"
    concurrent_requests = [
        {**registration_payload(concurrent_email, metadata["documentVersionId"]),
         "displayName": f"Concurrent {index}"}
        for index in range(2)
    ]
    with ThreadPoolExecutor(max_workers=2) as pool:
        results = list(pool.map(
            lambda value: post_json(opener, f"{url}/api/v1/auth/register", value),
            concurrent_requests,
        ))
    assert all(status == 202 for status, _ in results), results
    assert results[0][1]["data"] == results[1][1]["data"]
    with sqlite3.connect(runtime_path) as connection:
        assert counts(connection, concurrent_email)["users"] == 1

    legal_file.write_bytes(b"%PDF-corrupt")
    status, response = get_json(
        opener, f"{url}/api/v1/public/legal/terms/{metadata['documentVersionId']}/file"
    )
    assert status == 503 and response["error"]["code"] == "LEGAL_DOCUMENT_UNAVAILABLE", response
    legal_file.write_bytes(original_pdf)

    with sqlite3.connect(runtime_path) as connection:
        connection.execute(
            """
            UPDATE leg__LegalDocumentVersions SET StorageReference = ?
            WHERE DocumentVersionId = ?
            """,
            ("0" * 32, metadata["documentVersionId"].replace("-", "")),
        )
    status, response = get_json(
        opener, f"{url}/api/v1/public/legal/terms/{metadata['documentVersionId']}/file"
    )
    assert status == 503 and response["error"]["code"] == "LEGAL_DOCUMENT_UNAVAILABLE", response


def create_stale_terms(runtime_path: Path, current_id: str) -> tuple[str, str, str]:
    current_id = current_id.replace("-", "")
    with sqlite3.connect(runtime_path) as connection:
        current = connection.execute(
            "SELECT LegalDocumentId, Title, StorageReference, ContentHash, MimeType, FileSizeBytes "
            "FROM leg__LegalDocumentVersions WHERE DocumentVersionId = ?",
            (current_id,),
        ).fetchone()
        assert current
        legal_document_id, title, storage_reference, content_hash, mime_type, file_size = current
        org_id = connection.execute(
            "SELECT TenantTypeId FROM mst__TenantTypes WHERE Code = 'ORGANIZATION'"
        ).fetchone()[0]
        personal_id = connection.execute(
            "SELECT TenantTypeId FROM mst__TenantTypes WHERE Code = 'PERSONAL'"
        ).fetchone()[0]
        now = datetime.now(timezone.utc)
        old_id = uuid.uuid4().hex
        future_id = uuid.uuid4().hex
        organization_id = uuid.uuid4().hex
        for version_id, code, effective in (
            (old_id, "OLD-LOCAL-TERMS", (now - timedelta(days=2)).isoformat(timespec="milliseconds").replace("+00:00", "Z")),
            (future_id, "FUTURE-LOCAL-TERMS", (now + timedelta(days=2)).isoformat(timespec="milliseconds").replace("+00:00", "Z")),
            (organization_id, "WRONG-SCOPE-LOCAL-TERMS", (now - timedelta(days=1)).isoformat(timespec="milliseconds").replace("+00:00", "Z")),
        ):
            connection.execute(
                """
                INSERT INTO leg__LegalDocumentVersions
                    (DocumentVersionId, LegalDocumentId, VersionIdentifier, Title, EffectiveAtUtc,
                     PublicationStatus, StorageReference, ContentHash, MimeType, FileSizeBytes,
                     ApprovedAtUtc, PublishedAtUtc)
                VALUES (?, ?, ?, ?, ?, 'PUBLISHED', ?, ?, ?, ?, ?, ?)
                """,
                (version_id, legal_document_id, code, title, effective, storage_reference,
                 content_hash, mime_type, file_size, effective, effective),
            )
        connection.execute(
            "INSERT INTO leg__LegalDocumentVersionScopes (DocumentVersionId, TenantTypeId) VALUES (?, ?)",
            (old_id, personal_id),
        )
        connection.execute(
            "INSERT INTO leg__LegalDocumentVersionScopes (DocumentVersionId, TenantTypeId) VALUES (?, ?)",
            (future_id, personal_id),
        )
        connection.execute(
            "INSERT INTO leg__LegalDocumentVersionScopes (DocumentVersionId, TenantTypeId) VALUES (?, ?)",
            (organization_id, org_id),
        )
    return old_id, future_id, organization_id


def main() -> int:
    assert API_DLL.is_file(), f"Build the API before running this smoke test: {API_DLL}"
    with tempfile.TemporaryDirectory(prefix="klop-sqlite-api-smoke-") as temporary_directory:
        directory = Path(temporary_directory)
        runtime_directory = directory / "runtime"
        runtime_directory.mkdir()
        runtime_path = runtime_directory / "KlopPlatform.db"
        provision(runtime_path)

        for suffix in ("-wal", "-shm", "-journal"):
            blocked_output = directory / f"blocked{suffix}.db"
            sidecar = Path(f"{blocked_output}{suffix}")
            sidecar.write_bytes(f"pre-existing {suffix} sidecar".encode())
            assert_provision_refused(blocked_output, [sidecar])
            assert not blocked_output.exists()

        with sqlite3.connect(runtime_path) as connection:
            smtp_host = connection.execute(
                """
                UPDATE cfg__SystemConfigurations SET ConfigurationValue = '127.0.0.1'
                WHERE ConfigurationKey = 'smtp.host'
                """
            )
            assert smtp_host.rowcount == 1

        sql_trap = ConnectionTrap()
        smtp_trap = ConnectionTrap()
        try:
            with sqlite3.connect(runtime_path) as connection:
                smtp_port = connection.execute(
                    """
                    UPDATE cfg__SystemConfigurations SET ConfigurationValue = ?
                    WHERE ConfigurationKey = 'smtp.port'
                    """,
                    (str(smtp_trap.port),),
                )
                assert smtp_port.rowcount == 1

            refused_sidecar = Path(f"{runtime_path}-wal")
            refused_sidecar.write_bytes(b"existing runtime sidecar")
            assert_provision_refused(runtime_path, [refused_sidecar])
            refused_sidecar.unlink()
            runtime_hash = file_hash(runtime_path)
            source_hash = file_hash(STUDIO_SOURCE)

            with tempfile.TemporaryDirectory(prefix="klop-sqlite-startup-") as startup_temp:
                startup_root = Path(startup_temp)
                missing_path = startup_root / "missing.db"
                base_env = make_environment(
                    runtime_path, "Development", startup_root, sql_trap.port
                )
                rejected_startup(
                    {**base_env, "Database__SQLite__Path": str(missing_path)},
                    None,
                )
                assert not missing_path.exists()

                invalid_path = startup_root / "corrupt.db"
                invalid_path.write_bytes(b"not-a-sqlite-database")
                invalid_hash = file_hash(invalid_path)
                rejected_startup(
                    {**base_env, "Database__SQLite__Path": str(invalid_path)},
                    "The SQLite runtime database is unavailable or invalid.",
                )
                assert file_hash(invalid_path) == invalid_hash

                production_path = startup_root / "production-must-not-touch.db"
                production_env = make_environment(
                    production_path, "Production", startup_root, sql_trap.port
                )
                rejected_startup(
                    production_env,
                    "SQLite is only available in the Development environment.",
                )
                assert not production_path.exists()

            development_env = make_environment(
                runtime_path,
                "Development",
                directory,
                sql_trap.port,
                **{"Database__SQLite__Path": str(runtime_path)},
            )
            smoke_host(runtime_path, development_env, directory)
            assert file_hash(runtime_path) == runtime_hash
            assert file_hash(STUDIO_SOURCE) == source_hash
            assert not any(Path(f"{runtime_path}{suffix}").exists()
                           for suffix in ("-wal", "-shm", "-journal"))
            time.sleep(0.2)
            assert sql_trap.count == 0, "SQLite startup attempted SQL Server network I/O."
            assert smtp_trap.count == 0, "SQLite API attempted SMTP network I/O."

            registration_directory = directory / "registration"
            registration_runtime_directory = registration_directory / "runtime"
            registration_runtime_directory.mkdir(parents=True)
            registration_runtime_path = registration_runtime_directory / "KlopPlatform.db"
            provision(registration_runtime_path)
            setup_personal_registration(registration_runtime_path)
            with sqlite3.connect(registration_runtime_path) as connection:
                for key, value in (
                    ("security.auth_requests_per_minute", "120"),
                    ("smtp.host", "127.0.0.1"),
                    ("smtp.port", str(smtp_trap.port)),
                ):
                    updated = connection.execute(
                        """
                        UPDATE cfg__SystemConfigurations
                        SET ConfigurationValue = ?
                        WHERE ConfigurationKey = ?
                        """,
                        (value, key),
                    )
                    assert updated.rowcount == 1
            registration_env = make_environment(
                registration_runtime_path,
                "Development",
                registration_directory,
                sql_trap.port,
                **{
                    "Database__SQLite__Path": str(registration_runtime_path),
                    "LegalDocuments__StorageRoot": str(
                        registration_runtime_directory / "legal-documents"
                    ),
                },
            )
            smoke_host(
                registration_runtime_path,
                registration_env,
                registration_directory,
                registration_enabled=True,
            )
            time.sleep(0.2)
            assert sql_trap.count == 0, "SQLite registration attempted SQL Server network I/O."
            assert smtp_trap.count == 0, "SQLite registration attempted SMTP network I/O."
        finally:
            sql_trap.close()
            smtp_trap.close()
    print("Provisioned SQLite API host smoke checks passed.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
