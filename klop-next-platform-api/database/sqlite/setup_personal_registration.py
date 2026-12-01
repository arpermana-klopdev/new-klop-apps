#!/usr/bin/env python3
import argparse
import hashlib
import os
from pathlib import Path
import sqlite3
import stat
import sys
import uuid
from datetime import datetime, timezone


ROOT = Path(__file__).resolve().parents[2]
STUDIO_SOURCE = ROOT / "database" / "studio" / "v1.2" / "KlopPlatform.db"
SOURCE_SHA256 = "c86aefcd447f569f6f4dd519f32aa2fae8f12cbba45d0d446a3fc726ab4140b2"
RUNTIME_VERSION = 121
RUNTIME_RECIPE = "sqlite-registration-v1.0"
MAXIMUM_UPLOAD_BYTES = 1_048_576
SIDECARS = ("-wal", "-shm", "-journal")


def has_reparse_point(path: Path) -> bool:
    if path.is_symlink():
        return True
    try:
        return bool(path.lstat().st_file_attributes & stat.FILE_ATTRIBUTE_REPARSE_POINT)
    except AttributeError:
        return False


def validate_path(path: Path) -> Path:
    path = Path(os.path.abspath(path))
    for component in (path, *path.parents):
        if has_reparse_point(component):
            raise ValueError("unsafe-path")
    if not path.is_file() or path.stat().st_nlink != 1:
        raise ValueError("unsafe-runtime-file")
    return path


def digest(path: Path) -> str:
    value = hashlib.sha256()
    with path.open("rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            value.update(chunk)
    return value.hexdigest()


def runtime_connection(path: Path, read_only: bool) -> sqlite3.Connection:
    if read_only:
        return sqlite3.connect(f"{path.as_uri()}?mode=ro", uri=True, timeout=5)
    connection = sqlite3.connect(path, timeout=5, isolation_level=None)
    connection.execute("PRAGMA foreign_keys = ON")
    connection.execute("PRAGMA busy_timeout = 5000")
    return connection


def validate_runtime(path: Path) -> int:
    source = validate_path(STUDIO_SOURCE)
    runtime = validate_path(path)
    if digest(source) != SOURCE_SHA256 or (source.stat().st_dev, source.stat().st_ino) == (
        runtime.stat().st_dev,
        runtime.stat().st_ino,
    ):
        raise ValueError("runtime-provenance-invalid")
    studio_directory = (ROOT / "database" / "studio").resolve()
    if runtime == source or studio_directory == runtime.parent or studio_directory in runtime.parents:
        raise ValueError("unsafe-runtime-location")
    for suffix in SIDECARS:
        sidecar = Path(f"{runtime}{suffix}")
        if sidecar.exists() or sidecar.is_symlink():
            raise ValueError("unsafe-runtime-sidecar")
    with runtime_connection(runtime, read_only=True) as connection:
        connection.execute("PRAGMA query_only = ON")
        if connection.execute("PRAGMA integrity_check").fetchone() != ("ok",):
            raise ValueError("runtime-integrity-failed")
        if connection.execute("PRAGMA foreign_key_check").fetchone() is not None:
            raise ValueError("runtime-foreign-key-check-failed")
        version = connection.execute("PRAGMA user_version").fetchone()[0]
        if version not in (120, RUNTIME_VERSION):
            raise ValueError("runtime-version-invalid")
        metadata = dict(connection.execute("SELECT Key, Value FROM runtime__Metadata"))
        expected_recipe = RUNTIME_RECIPE if version == RUNTIME_VERSION else "sqlite-provisioner-v1.2"
        if metadata.get("runtime_recipe") != expected_recipe or metadata.get(
            "runtime_source_sha256"
        ) != SOURCE_SHA256:
            raise ValueError("runtime-provenance-invalid")
        if version == 120:
            if connection.execute(
                """
                SELECT COUNT(*) FROM cfg__SystemConfigurations
                WHERE (ConfigurationKey = 'registration.personal.enabled'
                       AND ConfigurationValue = 'false' AND IsActive = 1
                       AND ValueType = 'BOOLEAN' AND StorageType = 'PLAIN')
                   OR (ConfigurationKey = 'registration.organization.enabled'
                       AND ConfigurationValue = 'false' AND IsActive = 1
                       AND ValueType = 'BOOLEAN' AND StorageType = 'PLAIN')
                   OR (ConfigurationKey = 'registration.legal_consent_enforcement'
                       AND ConfigurationValue = 'true' AND IsActive = 1
                       AND ValueType = 'BOOLEAN' AND StorageType = 'PLAIN')
                """
            ).fetchone()[0] != 3:
                raise ValueError("runtime-policy-invalid")
            for table in (
                "iam__Users", "iam__UserCredentials", "iam__ExternalIdentities",
                "iam__VerificationChallenges", "iam__PlatformRoleAssignments",
                "iam__TenantRoleAssignments", "iam__AuthSessions", "iam__RefreshTokens",
                "ten__Tenants", "ten__Organizations", "ten__TenantMemberships",
                "reg__RegistrationApplications", "reg__RegistrationApplicationHistory",
                "leg__LegalDocuments", "leg__LegalDocumentVersions",
                "leg__LegalDocumentVersionScopes", "leg__UserLegalConsents",
                "aud__AuditEvents", "aud__BusinessEvents", "aud__SecurityEvents",
            ):
                if connection.execute(f'SELECT COUNT(*) FROM "{table}"').fetchone()[0] != 0:
                    raise ValueError("runtime-has-existing-data")
        return version


def make_test_pdf() -> bytes:
    content = (
        "BT /F1 14 Tf 50 750 Td "
        "(NON-PRODUCTION LOCAL TEST FIXTURE) Tj "
        "0 -28 Td (NOT LEGAL TERMS - DO NOT USE IN PRODUCTION) Tj "
        "0 -28 Td (Synthetic PERSONAL registration flow test document.) Tj ET"
    ).encode("ascii")
    objects = [
        b"<< /Type /Catalog /Pages 2 0 R >>",
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources "
        b"<< /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        b"<< /Length " + str(len(content)).encode("ascii") + b" >>\nstream\n"
        + content + b"\nendstream",
    ]
    output = bytearray(b"%PDF-1.4\n")
    offsets = [0]
    for number, body in enumerate(objects, start=1):
        offsets.append(len(output))
        output.extend(f"{number} 0 obj\n".encode("ascii") + body + b"\nendobj\n")
    xref_offset = len(output)
    output.extend(f"xref\n0 {len(offsets)}\n".encode("ascii"))
    output.extend(b"0000000000 65535 f \n")
    for offset in offsets[1:]:
        output.extend(f"{offset:010d} 00000 n \n".encode("ascii"))
    output.extend(
        f"trailer\n<< /Size {len(offsets)} /Root 1 0 R >>\n"
        f"startxref\n{xref_offset}\n%%EOF\n".encode("ascii")
    )
    return bytes(output)


def private_storage(path: Path) -> Path:
    directory = path.parent / "legal-documents"
    if not directory.exists():
        directory.mkdir(mode=0o700)
    if has_reparse_point(directory) or not directory.is_dir():
        raise ValueError("unsafe-storage-root")
    if os.name != "nt" and directory.stat().st_mode & 0o077:
        raise ValueError("storage-root-not-private")
    return directory


def require_typed_setting(connection: sqlite3.Connection, key: str, value_type: str) -> None:
    row = connection.execute(
        """
        SELECT ValueType, StorageType FROM cfg__SystemConfigurations
        WHERE ConfigurationKey = ?
        """,
        (key,),
    ).fetchone()
    if row != (value_type, "PLAIN"):
        raise ValueError("runtime-setting-contract-invalid")


def update_flag(connection: sqlite3.Connection, key: str, value: str) -> None:
    require_typed_setting(connection, key, "BOOLEAN")
    cursor = connection.execute(
        """
        UPDATE cfg__SystemConfigurations
        SET ConfigurationValue = ?, IsActive = 1,
            UpdatedAtUtc = strftime('%Y-%m-%dT%H:%M:%fZ','now'),
            UpdatedByUserId = NULL, RowVersion = randomblob(8)
        WHERE ConfigurationKey = ? AND ValueType = 'BOOLEAN' AND StorageType = 'PLAIN'
        """,
        (value, key),
    )
    if cursor.rowcount != 1:
        raise ValueError("runtime-setting-contract-invalid")


def install_maximum_upload_setting(connection: sqlite3.Connection) -> None:
    existing = connection.execute(
        """
        SELECT ValueType, StorageType FROM cfg__SystemConfigurations
        WHERE ConfigurationKey = 'legal.maximum_upload_bytes'
        """
    ).fetchone()
    if existing is None:
        connection.execute(
            """
            INSERT INTO cfg__SystemConfigurations
                (ConfigurationKey, ConfigurationValue, ValueType, Category, StorageType,
                 Description, DefaultValue, RequiresApproval, IsActive, IsSystem, IsEditable,
                 IsSensitive, RequiresRestart)
            VALUES
                ('legal.maximum_upload_bytes', ?, 'INTEGER', 'Legal', 'PLAIN',
                 'Maximum local public legal PDF size in bytes.', ?, 0, 1, 1, 0, 0, 0)
            """,
            (str(MAXIMUM_UPLOAD_BYTES), str(MAXIMUM_UPLOAD_BYTES)),
        )
        return
    raise ValueError("runtime-setting-already-exists")


def verify_existing(path: Path, storage: Path) -> None:
    with runtime_connection(path, read_only=True) as connection:
        metadata = dict(connection.execute("SELECT Key, Value FROM runtime__Metadata"))
        if metadata.get("runtime_recipe") != RUNTIME_RECIPE or metadata.get(
            "runtime_source_sha256"
        ) != SOURCE_SHA256:
            raise ValueError("runtime-provenance-invalid")
        settings = dict(connection.execute(
            """
            SELECT ConfigurationKey, ConfigurationValue FROM cfg__SystemConfigurations
            WHERE ConfigurationKey IN (
                'registration.personal.enabled',
                'registration.organization.enabled',
                'registration.legal_consent_enforcement',
                'legal.maximum_upload_bytes'
            ) AND IsActive = 1
            """
        ))
        if settings != {
            "registration.personal.enabled": "true",
            "registration.organization.enabled": "false",
            "registration.legal_consent_enforcement": "true",
            "legal.maximum_upload_bytes": str(MAXIMUM_UPLOAD_BYTES),
        }:
            raise ValueError("runtime-policy-invalid")
        row = connection.execute(
            """
            SELECT v.StorageReference, v.FileSizeBytes, v.ContentHash, v.MimeType
            FROM leg__LegalDocumentVersions v
            JOIN leg__LegalDocuments d ON d.LegalDocumentId = v.LegalDocumentId
            JOIN leg__LegalDocumentVersionScopes s ON s.DocumentVersionId = v.DocumentVersionId
            JOIN mst__TenantTypes t ON t.TenantTypeId = s.TenantTypeId
            WHERE d.DocumentTypeCode = 'TERMS_AND_CONDITIONS'
              AND v.VersionIdentifier = 'LOCAL-NONPRODUCTION-1.0'
              AND t.Code = 'PERSONAL' AND v.PublicationStatus = 'PUBLISHED'
            """
        ).fetchone()
        if row is None:
            raise ValueError("runtime-terms-invalid")
        reference, expected_size, expected_hash, mime_type = row
        if mime_type != "application/pdf":
            raise ValueError("runtime-terms-invalid")
        pdf = storage / f"{reference}.pdf"
        if has_reparse_point(pdf) or not pdf.is_file() or pdf.stat().st_nlink != 1:
            raise ValueError("runtime-terms-invalid")
        data = pdf.read_bytes()
        if len(data) != expected_size or hashlib.sha256(data).digest() != expected_hash or not data.startswith(
            b"%PDF-"
        ) or b"NON-PRODUCTION LOCAL TEST FIXTURE" not in data:
            raise ValueError("runtime-terms-invalid")


def setup(path: Path) -> None:
    path = validate_path(path)
    if path.name != "KlopPlatform.db" or path.parent.name != "runtime":
        raise ValueError("unsafe-runtime-location")
    source = validate_path(STUDIO_SOURCE)
    if digest(source) != SOURCE_SHA256 or (source.stat().st_dev, source.stat().st_ino) == (
        path.stat().st_dev,
        path.stat().st_ino,
    ):
        raise ValueError("runtime-provenance-invalid")
    version = validate_runtime(path)
    if version == RUNTIME_VERSION:
        storage = path.parent / "legal-documents"
        if has_reparse_point(storage) or not storage.is_dir():
            raise ValueError("unsafe-storage-root")
        if os.name != "nt" and storage.stat().st_mode & 0o077:
            raise ValueError("storage-root-not-private")
        verify_existing(path, storage)
        return

    storage = private_storage(path)
    pdf_bytes = make_test_pdf()
    storage_reference = uuid.uuid4().hex
    pdf_path = storage / f"{storage_reference}.pdf"
    if pdf_path.exists() or pdf_path.is_symlink():
        raise ValueError("runtime-terms-path-conflict")
    now = datetime.now(timezone.utc).isoformat(timespec="milliseconds").replace("+00:00", "Z")
    document_id = uuid.uuid4().hex
    version_id = uuid.uuid4().hex
    content_hash = hashlib.sha256(pdf_bytes).digest()
    created_file = False

    try:
        descriptor = os.open(pdf_path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
        with os.fdopen(descriptor, "wb") as target:
            target.write(pdf_bytes)
            target.flush()
            os.fsync(target.fileno())
        created_file = True
        if pdf_path.stat().st_nlink != 1 or digest(pdf_path) != content_hash.hex():
            raise ValueError("runtime-terms-file-invalid")

        with runtime_connection(path, read_only=False) as connection:
            connection.execute("BEGIN IMMEDIATE")
            try:
                if connection.execute("PRAGMA user_version").fetchone()[0] != 120:
                    raise ValueError("runtime-version-invalid")
                tenant_type_id = connection.execute(
                    "SELECT TenantTypeId FROM mst__TenantTypes WHERE Code = 'PERSONAL' AND IsActive = 1"
                ).fetchone()
                if tenant_type_id is None:
                    raise ValueError("runtime-master-invalid")
                for key in ("registration.personal.enabled", "registration.organization.enabled",
                            "registration.legal_consent_enforcement"):
                    require_typed_setting(connection, key, "BOOLEAN")
                if connection.execute(
                    """
                    SELECT COUNT(*) FROM cfg__SystemConfigurations
                    WHERE (ConfigurationKey = 'registration.personal.enabled'
                           AND ConfigurationValue = 'false' AND IsActive = 1)
                       OR (ConfigurationKey = 'registration.organization.enabled'
                           AND ConfigurationValue = 'false' AND IsActive = 1)
                       OR (ConfigurationKey = 'registration.legal_consent_enforcement'
                           AND ConfigurationValue = 'true' AND IsActive = 1)
                    """
                ).fetchone()[0] != 3:
                    raise ValueError("runtime-policy-invalid")

                updated = connection.execute(
                    "UPDATE runtime__Metadata SET Value = ? WHERE Key = 'runtime_recipe'",
                    (RUNTIME_RECIPE,),
                )
                if updated.rowcount != 1:
                    raise ValueError("runtime-provenance-invalid")
                if connection.execute(
                    "SELECT Value FROM runtime__Metadata WHERE Key = 'runtime_source_sha256'"
                ).fetchone() != (SOURCE_SHA256,):
                    raise ValueError("runtime-provenance-invalid")
                install_maximum_upload_setting(connection)
                connection.execute(
                    """
                    INSERT INTO leg__LegalDocuments (LegalDocumentId, DocumentTypeCode)
                    VALUES (?, 'TERMS_AND_CONDITIONS')
                    """,
                    (document_id,),
                )
                connection.execute(
                    """
                    INSERT INTO leg__LegalDocumentVersions
                        (DocumentVersionId, LegalDocumentId, VersionIdentifier, Title, EffectiveAtUtc,
                         PublicationStatus, StorageReference, ContentHash, MimeType, FileSizeBytes,
                         ApprovedAtUtc, PublishedAtUtc)
                    VALUES (?, ?, 'LOCAL-NONPRODUCTION-1.0',
                            'NON-PRODUCTION LOCAL TEST TERMS - NOT LEGAL TERMS',
                            ?, 'PUBLISHED', ?, ?, 'application/pdf', ?, ?, ?)
                    """,
                    (version_id, document_id, now, storage_reference, content_hash,
                     len(pdf_bytes), now, now),
                )
                connection.execute(
                    """
                    INSERT INTO leg__LegalDocumentVersionScopes (DocumentVersionId, TenantTypeId)
                    VALUES (?, ?)
                    """,
                    (version_id, tenant_type_id[0]),
                )
                update_flag(connection, "registration.legal_consent_enforcement", "true")
                update_flag(connection, "registration.organization.enabled", "false")
                update_flag(connection, "registration.personal.enabled", "true")
                connection.execute("PRAGMA user_version = 121")
                if connection.execute("PRAGMA foreign_key_check").fetchone() is not None:
                    raise ValueError("runtime-foreign-key-check-failed")
                if connection.execute("PRAGMA integrity_check").fetchone() != ("ok",):
                    raise ValueError("runtime-integrity-check-failed")
                connection.commit()
            except Exception:
                connection.rollback()
                raise
        verify_existing(path, storage)
    except Exception:
        if created_file:
            pdf_path.unlink(missing_ok=True)
        raise


def main() -> int:
    parser = argparse.ArgumentParser(
        description="Explicitly enable local PERSONAL registration with synthetic non-production Terms."
    )
    parser.add_argument(
        "--runtime",
        type=Path,
        default=ROOT / "database" / "runtime" / "KlopPlatform.db",
        help="Existing disposable runtime database; it is never created or replaced.",
    )
    arguments = parser.parse_args()
    try:
        setup(arguments.runtime)
    except Exception:
        print("Local PERSONAL registration setup failed safely; inspect the disposable runtime manually.",
              file=sys.stderr)
        return 1
    print("Local PERSONAL registration is enabled with synthetic non-production Terms.")
    print("Set LegalDocuments__StorageRoot to the runtime's legal-documents directory and restart the API.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
