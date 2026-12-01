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


def assert_envelope(value: dict, success: bool) -> None:
    assert set(value) == {"success", "data", "error", "meta"}, value
    assert value["success"] is success, value
    assert isinstance(value["meta"], dict) and value["meta"].get("requestId"), value


def smoke_host(runtime_path: Path, env: dict[str, str], directory: Path) -> None:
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
    finally:
        process.terminate()
        try:
            process.wait(timeout=10)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait(timeout=5)
        output_log.close()


def main() -> int:
    assert API_DLL.is_file(), f"Build the API before running this smoke test: {API_DLL}"
    with tempfile.TemporaryDirectory(prefix="klop-sqlite-api-smoke-") as temporary_directory:
        directory = Path(temporary_directory)
        runtime_path = directory / "KlopPlatform.db"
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
        finally:
            sql_trap.close()
            smtp_trap.close()
    print("Provisioned SQLite API host smoke checks passed.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
