namespace KLOP.Core.Api.Authorization;

public static class CorePermissions
{
    public const string SystemInfoRead = "system.info.read";
    public const string ConfigurationRead = "configuration.read";
    public const string ConfigurationManage = "configuration.manage";
    public const string MasterDataRead = "master-data.read";
    public const string MasterDataManage = "master-data.manage";
    public const string ServiceAccountRead = "service-account.read";
    public const string ApiKeyManage = "api-key.manage";
    public const string TenantReferenceRead = "tenant-reference.read";
    public const string TenantReferenceManage = "tenant-reference.manage";
    public const string MonitoringRead = "monitoring.read";
    public const string ApplicationLogRead = "application-log.read";
    public const string SecurityEventRead = "security-event.read";
    public const string AuditHistoryRead = "audit-history.read";

    public static IReadOnlyCollection<string> All { get; } =
    [
        SystemInfoRead,
        ConfigurationRead,
        ConfigurationManage,
        MasterDataRead,
        MasterDataManage,
        ServiceAccountRead,
        ApiKeyManage,
        TenantReferenceRead,
        TenantReferenceManage,
        MonitoringRead,
        ApplicationLogRead,
        SecurityEventRead,
        AuditHistoryRead
    ];
}
