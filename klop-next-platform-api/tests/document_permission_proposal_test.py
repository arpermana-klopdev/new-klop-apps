"""Static checks only: never connect to or execute against a database."""

import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
PROPOSAL = ROOT / "database/proposals/v1.13/001_document_permissions_APPROVAL_TEMPLATE.sql"
V110 = ROOT / "database/migrations/v1.10/003_tenant_permission_policy_APPROVAL_TEMPLATE.sql"


class DocumentPermissionProposalTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.sql = PROPOSAL.read_text(encoding="utf-8")
        cls.policy = V110.read_text(encoding="utf-8")
        cls.executable = re.sub(r"--[^\n]*", "", cls.sql)

    def test_exact_tenant_permission_codes(self):
        codes = re.findall(r"^\('(document\.[^']+)'", self.sql, re.MULTILINE)
        self.assertEqual(
            codes,
            [
                "document.read",
                "document.upload",
                "document.group.manage",
                "document.preview",
                "document.review",
            ],
        )
        self.assertIn("WHERE Code='TENANT' AND IsActive=1", self.sql)

    def test_default_guard_precedes_persistent_writes(self):
        self.assertIn(':setvar KLOP_APPLY_CHANGES "NO"', self.sql)
        self.assertIn(':setvar KLOP_APPROVAL_TICKET "UNSET"', self.sql)
        guard = self.sql.index("IF @ApplyChanges<>N'APPROVED'")
        self.assertLess(guard, self.sql.index("BEGIN TRANSACTION"))
        self.assertLess(guard, self.sql.index("INSERT mst.Permissions"))
        self.assertIn("@ApprovalTicket IN(N'',N'UNSET')", self.sql)
        self.assertIn("DB_NAME()<>N'$(KLOP_EXPECTED_DATABASE)'", self.sql)

    def test_hold_policy_and_no_assignment_writes(self):
        self.assertIn("Code='HOLD' AND IsActive=1 AND AllowsEffective=0 AND AllowsMatrixEdit=0", self.sql)
        self.assertIn("seed.Description,'HOLD'", self.sql)
        self.assertIn("JOIN mst.RolePermissions mapping WITH(UPDLOCK,HOLDLOCK)", self.sql)
        self.assertIn("ROLLBACK TRANSACTION", self.sql)
        self.assertNotRegex(
            self.executable,
            r"(?i)\b(?:INSERT|UPDATE|DELETE|MERGE)\s+(?:INTO\s+|FROM\s+)?"
            r"(?:mst\.RolePermissions|iam\.\w*Assignments)\b",
        )
        self.assertNotRegex(self.executable, r"(?i)\b(?:GRANT|CREATE\s+DATABASE|ALTER\s+PROCEDURE)\b")

    def test_v110_uses_hold_and_tenant_type_to_deny_effective_permissions(self):
        self.assertIn("('HOLD',N'Hold',CONVERT(BIT,0),CONVERT(BIT,0))", self.policy)
        self.assertIn("mapping.TenantTypeId=tenantType.TenantTypeId", self.policy)
        self.assertIn("readiness.AllowsEffective=1", self.policy)
        self.assertIn("tenantStatus.Code IN('ACTIVE','PENDING')", self.policy)
        self.assertIn("PENDING tenants", self.sql)


if __name__ == "__main__":
    unittest.main()
