using KLOP.Platform.Application;
using Xunit;

namespace KLOP.Platform.UnitTests;

public sealed class SystemConfigurationSqlContractTests
{
    [Fact]
    public void AuthorizationDeltaAddsTheSameConfigurationPermissionSetToBothProcedures()
    {
        var delta = ReadMigration("v1.12/004_configuration_authorization_delta_APPROVAL_TEMPLATE.sql");
        foreach (var permission in SystemConfigurationPermissions.All)
            Assert.True(CountOccurrences(delta, $"'{permission}'") >= 3, $"{permission} is missing from the authorization delta.");

        Assert.Contains("iam.usp_ValidateSessionAccess", delta, StringComparison.Ordinal);
        Assert.Contains("readiness.AllowsEffective=1", delta, StringComparison.Ordinal);
        Assert.Contains("assignment.UserId=@ActorUserId", delta, StringComparison.Ordinal);
        Assert.DoesNotContain("INSERT mst.RolePermissions", delta, StringComparison.OrdinalIgnoreCase);
        foreach (var prior in new[]
                 {
                     "platform.legal_documents.read", "platform.legal_documents.draft.create",
                     "platform.legal_documents.draft.edit", "platform.legal_documents.draft.preview",
                     "platform.legal_documents.submit", "platform.legal_documents.approve",
                     "platform.legal_documents.publish", "platform.legal_documents.archive",
                     "platform.registrations.read", "platform.role_permissions.read",
                     "platform.role_permissions.update", "platform.notifications.read",
                     "platform.notifications.draft.create", "platform.notifications.draft.edit",
                     "platform.notifications.draft.preview", "platform.notifications.submit",
                     "platform.notifications.approve", "platform.notifications.activate",
                     "platform.notifications.archive", "platform.notifications.history",
                     "platform.notifications.settings.read"
                 })
            Assert.True(CountOccurrences(delta, $"'{prior}'") >= 2, $"{prior} was not preserved.");
    }

    [Fact]
    public void CandidatePolicyIsLockedAndOnlyItsBoundedIntegerValueCanBeWritten()
    {
        var schema = ReadMigration("v1.12/001_configuration_schema_APPROVAL_TEMPLATE.sql");
        var procedures = ReadMigration("v1.12/002_configuration_procedures_APPROVAL_TEMPLATE.sql");

        Assert.Contains("'database.command_timeout_seconds','Database','INTEGER','PLAIN',1,1,120", schema,
            StringComparison.Ordinal);
        Assert.Contains("MinimumInteger,MaximumInteger,IsManageable,ManagementStatus", schema,
            StringComparison.Ordinal);
        Assert.Contains("SELECT @TargetVersion=VersionNumber", procedures, StringComparison.Ordinal);
        Assert.Contains("@Manageable IS NULL OR @Manageable<>1", procedures, StringComparison.Ordinal);
        Assert.True(CountOccurrences(procedures, "@ProposedInteger NOT BETWEEN 1 AND 120") >= 4);
        Assert.True(CountOccurrences(procedures, "ISNULL(@Minimum,0)<>1 OR ISNULL(@Maximum,0)<>120") >= 3);
        Assert.Contains("@ProposedInteger NOT BETWEEN @Minimum AND @Maximum", procedures,
            StringComparison.Ordinal);
        Assert.Contains("IsEditable=1 AND IsSensitive=0", procedures, StringComparison.Ordinal);
        Assert.Contains("VersionNumber=VersionNumber+1", procedures, StringComparison.Ordinal);
        Assert.DoesNotContain("UPDATE cfg.SystemConfigurations", schema, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LifecycleUsesIndependentApprovalApplyConcurrencyAndTransactionalAudit()
    {
        var schema = ReadMigration("v1.12/001_configuration_schema_APPROVAL_TEMPLATE.sql");
        var procedures = ReadMigration("v1.12/002_configuration_procedures_APPROVAL_TEMPLATE.sql");

        Assert.Contains("RequestId UNIQUEIDENTIFIER", schema, StringComparison.Ordinal);
        Assert.Contains("UNIQUE(RequestId)", schema, StringComparison.Ordinal);
        Assert.Contains("trg_ConfigurationChangeRequests_Immutable", schema, StringComparison.Ordinal);
        Assert.Contains("trg_ConfigurationAppliedHistory_AppendOnly", schema, StringComparison.Ordinal);
        Assert.Contains("@Requester=@ActorUserId", procedures, StringComparison.Ordinal);
        Assert.Contains("@Requester IS NULL OR @Approver IS NULL", procedures,
            StringComparison.Ordinal);
        Assert.Contains("WITH(UPDLOCK,HOLDLOCK)", procedures, StringComparison.Ordinal);
        Assert.Contains("INSERT cfg.ConfigurationAppliedHistory", procedures, StringComparison.Ordinal);
        Assert.Contains("INSERT aud.AuditEvents", procedures, StringComparison.Ordinal);
        Assert.Contains("IF XACT_STATE()<>0 ROLLBACK TRANSACTION", procedures, StringComparison.Ordinal);
        Assert.Contains("ORDER BY OccurredAtUtc DESC,HistoryId DESC", procedures,
            StringComparison.Ordinal);
        Assert.Contains("CONSTRAINT FK_ConfigurationChangeRequests_Requester", schema, StringComparison.Ordinal);
        Assert.Contains("CONSTRAINT FK_ConfigurationChangeRequests_Approver", schema, StringComparison.Ordinal);
        Assert.Contains("CONSTRAINT FK_ConfigurationChangeRequests_Applier", schema, StringComparison.Ordinal);
        Assert.Contains("i.ApproverUserId),'''')", schema, StringComparison.Ordinal);
        Assert.Contains("i.AppliedByUserId),'''')", schema, StringComparison.Ordinal);
        Assert.Contains("decision.ActorUserId=@Approver", procedures, StringComparison.Ordinal);
        Assert.Contains("@Requester=@ActorUserId OR @Approver=@ActorUserId", procedures, StringComparison.Ordinal);
        Assert.Contains("@Status NOT IN('DRAFT','SUBMITTED','APPROVED')", procedures, StringComparison.Ordinal);
        Assert.Contains("The approved request cannot be canceled without valid decision evidence.", procedures,
            StringComparison.Ordinal);
        Assert.Contains("request.StatusCode IN('APPROVED','APPLIED')", procedures, StringComparison.Ordinal);
        Assert.Contains("i.StatusCode IN(''APPLIED'',''CANCELED'')", schema, StringComparison.Ordinal);
        Assert.Contains("DecisionCode COLLATE Latin1_General_100_BIN2='APPROVE'", procedures,
            StringComparison.Ordinal);
    }

    [Fact]
    public void ReadProjectionUsesAnExplicitSafeAllowlistAndNeverReturnsRawConfigurationValues()
    {
        var procedures = ReadMigration("v1.12/002_configuration_procedures_APPROVAL_TEMPLATE.sql");
        var catalogProcedure = procedures[..procedures.IndexOf("CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_ListRequests",
            StringComparison.Ordinal)];
        var schema = ReadMigration("v1.12/001_configuration_schema_APPROVAL_TEMPLATE.sql");

        Assert.Contains("@ApprovedCatalog", catalogProcedure, StringComparison.Ordinal);
        Assert.Contains("UnclassifiedCount", catalogProcedure, StringComparison.Ordinal);
        Assert.DoesNotContain("SELECT config.ConfigurationValue", catalogProcedure, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("@ManualRuntimeExpected", catalogProcedure, StringComparison.Ordinal);
        Assert.Contains("ManualSettingsOptionalAbsentCount", catalogProcedure, StringComparison.Ordinal);
        Assert.DoesNotContain("SELECT config.ConfigurationValue", catalogProcedure, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ConfigurationValue=CONVERT(NVARCHAR(20),@ProposedInteger)", procedures,
            StringComparison.Ordinal);
        Assert.DoesNotContain("GRANT SELECT", schema, StringComparison.OrdinalIgnoreCase);

        var historyProcedure = procedures[
            procedures.IndexOf("CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_ListHistory",
                StringComparison.Ordinal)..
            procedures.IndexOf("CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_CreateDraft",
                StringComparison.Ordinal)];
        Assert.Contains("INSERT @SafeHistory", historyProcedure, StringComparison.Ordinal);
        Assert.Contains("SELECT COUNT_BIG(*) AS TotalCount FROM @SafeHistory", historyProcedure, StringComparison.Ordinal);
        Assert.Contains("FROM @SafeHistory", historyProcedure, StringComparison.Ordinal);
        Assert.Contains("request.ProposedInteger=history.AppliedInteger", historyProcedure, StringComparison.Ordinal);
        Assert.Contains("request.ExpectedVersionNumber+1=history.VersionNumber", historyProcedure,
            StringComparison.Ordinal);
        Assert.DoesNotContain("SELECT history.ConfigurationKey", historyProcedure, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RequestEligibilityMatchesCurrentPolicyTargetAndDecisionState()
    {
        var procedures = ReadMigration("v1.12/002_configuration_procedures_APPROVAL_TEMPLATE.sql");
        var requestsProcedure = procedures[
            procedures.IndexOf("CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_ListRequests",
                StringComparison.Ordinal)..
            procedures.IndexOf("CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_ListHistory",
                StringComparison.Ordinal)];

        Assert.True(CountOccurrences(requestsProcedure,
            "currentPolicy.RowVersion=request.ExpectedPolicyRowVersion") >= 4);
        Assert.True(CountOccurrences(requestsProcedure,
            "TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))) BETWEEN 1 AND 120") >= 4);
        Assert.Contains("target.AllowedValuesJson IS NULL AND target.ValidationPattern IS NULL",
            requestsProcedure, StringComparison.Ordinal);
        Assert.Contains("target.VersionNumber=request.ExpectedVersionNumber", requestsProcedure,
            StringComparison.Ordinal);
        Assert.Contains("target.RowVersion=request.ExpectedTargetRowVersion", requestsProcedure,
            StringComparison.Ordinal);
        Assert.Contains("AND NOT EXISTS(SELECT 1 FROM cfg.ConfigurationChangeDecisions decision",
            requestsProcedure, StringComparison.Ordinal);
        Assert.Contains("AND NOT EXISTS(SELECT 1 FROM cfg.ConfigurationAppliedHistory applied",
            requestsProcedure, StringComparison.Ordinal);
    }

    [Fact]
    public void PermissionSeedIsHoldOnlyAndRuntimeGrantProposalIsExecuteOnly()
    {
        var seed = ReadMigration("v1.12/003_configuration_permissions_APPROVAL_TEMPLATE.sql");
        var grants = ReadSecurityTemplate("v1.12_configuration_runtime_grants_APPROVAL_TEMPLATE.sql");
        var postdeploy = ReadMigration("v1.12/005_configuration_postdeploy_READONLY.sql");

        Assert.Contains("WHERE matrix.ReadinessCode<>'HOLD'", seed, StringComparison.Ordinal);
        Assert.DoesNotContain("INSERT mst.RolePermissions", seed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GRANT EXECUTE ON OBJECT::", grants, StringComparison.Ordinal);
        Assert.DoesNotContain("GRANT SELECT", grants, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GRANT INSERT", grants, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("UNASSIGNED", postdeploy, StringComparison.Ordinal);
        Assert.Contains("policy.ManagementStatus,policy.IsManageable", postdeploy, StringComparison.Ordinal);
    }

    private static string ReadMigration(string relativePath) => ReadDatabaseFile("migrations/" + relativePath);

    private static string ReadSecurityTemplate(string fileName) => ReadDatabaseFile("security/" + fileName);

    private static string ReadDatabaseFile(string relativePath)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "klop-next-platform-api", "database", relativePath);
            if (File.Exists(candidate))
                return File.ReadAllText(candidate);
        }

        throw new FileNotFoundException($"Could not locate SQL contract {relativePath}.");
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
