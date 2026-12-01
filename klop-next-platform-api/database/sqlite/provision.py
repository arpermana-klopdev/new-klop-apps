#!/usr/bin/env python3
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import sqlite3
import sys


SOURCE_SHA256 = "c86aefcd447f569f6f4dd519f32aa2fae8f12cbba45d0d446a3fc726ab4140b2"
RUNTIME_SCHEMA_VERSION = 120
SEED = {
    "auth.access_token_minutes": ("15", "INTEGER", "PLAIN"),
    "auth.refresh_token_days": ("7", "INTEGER", "PLAIN"),
    "auth.email_verification_hours": ("24", "INTEGER", "PLAIN"),
    "security.max_login_attempts": ("5", "INTEGER", "PLAIN"),
    "security.password.min_length": ("12", "INTEGER", "PLAIN"),
    "security.auth_requests_per_minute": ("10", "INTEGER", "PLAIN"),
    "database.command_timeout_seconds": ("5", "INTEGER", "PLAIN"),
    "registration.personal.enabled": ("false", "BOOLEAN", "PLAIN"),
    "registration.organization.enabled": ("false", "BOOLEAN", "PLAIN"),
    "registration.legal_consent_enforcement": ("true", "BOOLEAN", "PLAIN"),
    "notification.email_verification_templates.enabled": ("false", "BOOLEAN", "PLAIN"),
    "notification.email_verification_delivery_audit.enabled": ("false", "BOOLEAN", "PLAIN"),
    "auth.jwt.issuer": ("https://localhost:5001", "STRING", "PLAIN"),
    "auth.jwt.audience": ("klop-platform-development", "STRING", "PLAIN"),
    "web.allowed_origin": ("https://localhost:5173", "STRING", "PLAIN"),
    "smtp.host": ("disabled.invalid", "STRING", "PLAIN"),
    "smtp.port": ("2525", "INTEGER", "PLAIN"),
    "smtp.from": ("no-reply@example.invalid", "STRING", "PLAIN"),
    "smtp.require_tls": ("true", "BOOLEAN", "PLAIN"),
    "smtp.username": (None, "STRING", "PLAIN"),
    "auth.signing_key_ref": (None, "STRING", "KEYVAULT_REFERENCE"),
    "smtp.password_ref": (None, "STRING", "KEYVAULT_REFERENCE"),
}
REQUIRED_TABLES = {
    "cfg__SystemConfigurations",
    "mst__OrganizationTypes",
    "mst__TenantTypes",
}
EMPTY_RUNTIME_TABLES = (
    "iam__Users",
    "iam__UserCredentials",
    "iam__ExternalIdentities",
    "iam__VerificationChallenges",
    "iam__PlatformRoleAssignments",
    "iam__TenantRoleAssignments",
    "iam__AuthSessions",
    "iam__RefreshTokens",
    "ten__Tenants",
    "ten__Organizations",
    "ten__TenantMemberships",
    "reg__RegistrationApplications",
    "reg__RegistrationApplicationHistory",
    "reg__PersonalOnboardingDetails",
    "reg__OrganizationOnboardingDetails",
    "leg__LegalDocuments",
    "leg__LegalDocumentVersions",
    "leg__LegalDocumentVersionScopes",
    "leg__UserLegalConsents",
    "aud__AuditEvents",
    "aud__BusinessEvents",
    "aud__SecurityEvents",
    "mst__RolePermissions",
)
SIDECAR_SUFFIXES = ("-wal", "-shm", "-journal")


def digest(path: Path) -> str:
    hasher = hashlib.sha256()
    with path.open("rb") as source:
        for chunk in iter(lambda: source.read(1024 * 1024), b""):
            hasher.update(chunk)
    return hasher.hexdigest()


def source_root() -> Path:
    return Path(__file__).resolve().parents[2]


def provision(output: Path) -> None:
    root = source_root()
    source = root / "database" / "studio" / "v1.2" / "KlopPlatform.db"
    expected_source = source.resolve()
    requested_destination = output if output.is_absolute() else root / output
    if any(path.is_symlink() for path in (requested_destination, *requested_destination.parents)):
        raise ValueError("unsafe-output")
    destination = requested_destination
    destination = destination.resolve()
    studio_directory = (root / "database" / "studio").resolve()

    if not source.is_file() or digest(source) != SOURCE_SHA256:
        raise ValueError("pinned-source-invalid")
    if expected_source == destination or studio_directory in destination.parents:
        raise ValueError("unsafe-output")
    if destination.exists() or destination.is_symlink():
        raise FileExistsError("output-exists")
    if any(
        Path(f"{destination}{suffix}").exists() or Path(f"{destination}{suffix}").is_symlink()
        for suffix in SIDECAR_SUFFIXES
    ):
        raise FileExistsError("output-sidecar-exists")
    if source.stat().st_nlink != 1:
        raise ValueError("pinned-source-linked")

    destination.parent.mkdir(parents=True, exist_ok=True)
    descriptor = os.open(destination, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    created = True
    try:
        with os.fdopen(descriptor, "wb") as target, source.open("rb") as source_file:
            shutil.copyfileobj(source_file, target)
        if destination.stat().st_nlink != 1 or destination.stat().st_size != source.stat().st_size:
            raise ValueError("runtime-copy-invalid")

        connection = sqlite3.connect(destination, timeout=5)
        try:
            connection.execute("PRAGMA foreign_keys = ON")
            connection.execute("BEGIN IMMEDIATE")
            tables = {
                row[0] for row in connection.execute(
                    "SELECT name FROM sqlite_master WHERE type = 'table'"
                )
            }
            if not REQUIRED_TABLES.issubset(tables):
                raise ValueError("source-schema-invalid")
            if "runtime__Metadata" in tables:
                raise ValueError("source-runtime-metadata-invalid")
            for key, (value, value_type, storage_type) in SEED.items():
                cursor = connection.execute(
                    """
                    UPDATE cfg__SystemConfigurations
                    SET ConfigurationValue = ?, IsActive = 1,
                        UpdatedAtUtc = strftime('%Y-%m-%dT%H:%M:%fZ','now'),
                        UpdatedByUserId = NULL, RowVersion = randomblob(8)
                    WHERE ConfigurationKey = ? AND ValueType = ? AND StorageType = ?
                    """,
                    (value, key, value_type, storage_type),
                )
                if cursor.rowcount != 1:
                    raise ValueError("runtime-setting-contract-invalid")
            for table in EMPTY_RUNTIME_TABLES:
                if connection.execute(f'SELECT COUNT(*) FROM "{table}"').fetchone() != (0,):
                    raise ValueError("runtime-source-data-invalid")
            connection.execute(
                """
                CREATE TABLE runtime__Metadata (
                    Key TEXT PRIMARY KEY NOT NULL,
                    Value TEXT NOT NULL
                )
                """
            )
            connection.executemany(
                "INSERT INTO runtime__Metadata (Key, Value) VALUES (?, ?)",
                [
                    ("runtime_recipe", "sqlite-provisioner-v1.2"),
                    ("runtime_source_sha256", SOURCE_SHA256),
                ],
            )
            connection.execute(f"PRAGMA user_version = {RUNTIME_SCHEMA_VERSION}")
            if connection.execute("PRAGMA foreign_key_check").fetchone() is not None:
                raise ValueError("runtime-foreign-key-check-failed")
            if connection.execute("PRAGMA integrity_check").fetchone() != ("ok",):
                raise ValueError("runtime-integrity-check-failed")
            connection.commit()
            if connection.execute("PRAGMA user_version").fetchone() != (RUNTIME_SCHEMA_VERSION,):
                raise ValueError("runtime-version-invalid")
        finally:
            connection.close()

        if digest(source) != SOURCE_SHA256:
            raise ValueError("pinned-source-changed")
    except Exception:
        if created:
            destination.unlink(missing_ok=True)
            for suffix in SIDECAR_SUFFIXES:
                Path(f"{destination}{suffix}").unlink(missing_ok=True)
        raise


def main() -> int:
    root = source_root()
    parser = argparse.ArgumentParser(description="Provision a local Development-only SQLite runtime copy.")
    parser.add_argument(
        "--output",
        type=Path,
        default=root / "database" / "runtime" / "KlopPlatform.db",
        help="New database path; existing files are never overwritten.",
    )
    arguments = parser.parse_args()
    try:
        provision(arguments.output)
    except FileExistsError:
        print("Provisioning stopped: output already exists; it was not changed.", file=sys.stderr)
        return 2
    except Exception:
        print("Provisioning failed safely; no existing database was overwritten.", file=sys.stderr)
        return 1
    print("Development SQLite runtime provisioned successfully.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
