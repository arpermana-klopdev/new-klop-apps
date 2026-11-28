-- Read-only postdeploy checks. Never selects ConfigurationValue or any unclassified key name.
SET NOCOUNT ON;

SELECT Proposed.Name,
       CASE WHEN Proposed.ObjectId IS NULL THEN N'MISSING' ELSE N'PRESENT' END AS Status
FROM
(
    VALUES
        (N'cfg.ConfigurationManagementPolicies',OBJECT_ID(N'cfg.ConfigurationManagementPolicies',N'U')),
        (N'cfg.ConfigurationChangeRequests',OBJECT_ID(N'cfg.ConfigurationChangeRequests',N'U')),
        (N'cfg.ConfigurationChangeDecisions',OBJECT_ID(N'cfg.ConfigurationChangeDecisions',N'U')),
        (N'cfg.ConfigurationAppliedHistory',OBJECT_ID(N'cfg.ConfigurationAppliedHistory',N'U')),
        (N'cfg.usp_ConfigurationManagement_ListCatalog',OBJECT_ID(N'cfg.usp_ConfigurationManagement_ListCatalog',N'P')),
        (N'cfg.usp_ConfigurationManagement_ListRequests',OBJECT_ID(N'cfg.usp_ConfigurationManagement_ListRequests',N'P')),
        (N'cfg.usp_ConfigurationManagement_ListHistory',OBJECT_ID(N'cfg.usp_ConfigurationManagement_ListHistory',N'P')),
        (N'cfg.usp_ConfigurationManagement_CreateDraft',OBJECT_ID(N'cfg.usp_ConfigurationManagement_CreateDraft',N'P')),
        (N'cfg.usp_ConfigurationManagement_UpdateDraft',OBJECT_ID(N'cfg.usp_ConfigurationManagement_UpdateDraft',N'P')),
        (N'cfg.usp_ConfigurationManagement_Transition',OBJECT_ID(N'cfg.usp_ConfigurationManagement_Transition',N'P')),
        (N'cfg.usp_ConfigurationManagement_Apply',OBJECT_ID(N'cfg.usp_ConfigurationManagement_Apply',N'P')),
        (N'iam.usp_ValidatePlatformPermission',OBJECT_ID(N'iam.usp_ValidatePlatformPermission',N'P')),
        (N'iam.usp_GetPlatformPermissions',OBJECT_ID(N'iam.usp_GetPlatformPermissions',N'P'))
) Proposed(Name,ObjectId)
ORDER BY Proposed.Name;

SELECT expected.Name,
       CASE WHEN constraintInfo.object_id IS NOT NULL AND constraintInfo.is_disabled=0
                  AND constraintInfo.is_not_trusted=0
            THEN N'PRESENT AND TRUSTED' ELSE N'MISSING, DISABLED, OR UNTRUSTED' END AS Status
FROM (VALUES
    (N'CK_ConfigurationManagementPolicies_Status'),
    (N'CK_ConfigurationManagementPolicies_Managed'),
    (N'CK_ConfigurationManagementPolicies_IntegerBounds'),
    (N'CK_ConfigurationChangeRequests_Status'),
    (N'CK_ConfigurationChangeRequests_Reason'),
    (N'CK_ConfigurationChangeRequests_Version'),
    (N'CK_ConfigurationChangeRequests_Actors'),
    (N'CK_ConfigurationChangeRequests_StateActors'),
    (N'CK_ConfigurationChangeDecisions_Code'),
    (N'CK_ConfigurationAppliedHistory_Version')
) expected(Name)
LEFT JOIN sys.check_constraints constraintInfo
  ON constraintInfo.name=expected.Name
 AND constraintInfo.parent_object_id IN
     (OBJECT_ID(N'cfg.ConfigurationManagementPolicies'),
      OBJECT_ID(N'cfg.ConfigurationChangeRequests'),
      OBJECT_ID(N'cfg.ConfigurationChangeDecisions'),
      OBJECT_ID(N'cfg.ConfigurationAppliedHistory'))
UNION ALL
SELECT expected.Name,
       CASE WHEN foreignKey.object_id IS NOT NULL AND foreignKey.is_disabled=0
                  AND foreignKey.is_not_trusted=0
            THEN N'PRESENT AND TRUSTED' ELSE N'MISSING, DISABLED, OR UNTRUSTED' END
FROM (VALUES
    (N'FK_ConfigurationChangeRequests_Policy'),
    (N'FK_ConfigurationChangeRequests_Requester'),
    (N'FK_ConfigurationChangeRequests_Approver'),
    (N'FK_ConfigurationChangeRequests_Applier'),
    (N'FK_ConfigurationChangeDecisions_Request'),
    (N'FK_ConfigurationChangeDecisions_Actor'),
    (N'FK_ConfigurationAppliedHistory_Request'),
    (N'FK_ConfigurationAppliedHistory_Actor')
) expected(Name)
LEFT JOIN sys.foreign_keys foreignKey
  ON foreignKey.name=expected.Name
 AND foreignKey.parent_object_id IN
     (OBJECT_ID(N'cfg.ConfigurationManagementPolicies'),
      OBJECT_ID(N'cfg.ConfigurationChangeRequests'),
      OBJECT_ID(N'cfg.ConfigurationChangeDecisions'),
      OBJECT_ID(N'cfg.ConfigurationAppliedHistory'))
UNION ALL
SELECT expected.Name,
       CASE WHEN triggerInfo.object_id IS NOT NULL AND triggerInfo.is_disabled=0
            THEN N'PRESENT AND ENABLED' ELSE N'MISSING OR DISABLED' END
FROM (VALUES
    (N'cfg.trg_ConfigurationChangeRequests_Immutable'),
    (N'cfg.trg_ConfigurationChangeDecisions_AppendOnly'),
    (N'cfg.trg_ConfigurationAppliedHistory_AppendOnly')
) expected(Name)
LEFT JOIN sys.triggers triggerInfo ON triggerInfo.name=expected.Name
ORDER BY Name;

SELECT expected.Name,
       CASE WHEN foreignKey.object_id IS NOT NULL AND foreignKey.is_disabled=0
                  AND foreignKey.is_not_trusted=0
                  AND parentColumn.name=expected.ParentColumn
                  AND parentTable.name=expected.ParentTable
                  AND parentSchema.name=expected.ParentSchema
                  AND referencedSchema.name=expected.ReferencedSchema
                  AND referencedTable.name=expected.ReferencedTable
                  AND referencedColumn.name=expected.ReferencedColumn
                  AND (SELECT COUNT(*) FROM sys.foreign_key_columns allColumns
                       WHERE allColumns.constraint_object_id=foreignKey.object_id)=1
            THEN N'PRESENT WITH EXPECTED COLUMN LINKAGE'
            ELSE N'MISSING, DISABLED, UNTRUSTED, OR MISMATCHED' END AS ForeignKeyStatus
FROM (VALUES
    (N'FK_ConfigurationChangeRequests_Policy',N'cfg',N'ConfigurationChangeRequests',N'ConfigurationKey',N'cfg',N'ConfigurationManagementPolicies',N'ConfigurationKey'),
    (N'FK_ConfigurationChangeRequests_Requester',N'cfg',N'ConfigurationChangeRequests',N'RequesterUserId',N'iam',N'Users',N'UserId'),
    (N'FK_ConfigurationChangeRequests_Approver',N'cfg',N'ConfigurationChangeRequests',N'ApproverUserId',N'iam',N'Users',N'UserId'),
    (N'FK_ConfigurationChangeRequests_Applier',N'cfg',N'ConfigurationChangeRequests',N'AppliedByUserId',N'iam',N'Users',N'UserId'),
    (N'FK_ConfigurationChangeDecisions_Request',N'cfg',N'ConfigurationChangeDecisions',N'RequestId',N'cfg',N'ConfigurationChangeRequests',N'RequestId'),
    (N'FK_ConfigurationChangeDecisions_Actor',N'cfg',N'ConfigurationChangeDecisions',N'ActorUserId',N'iam',N'Users',N'UserId'),
    (N'FK_ConfigurationAppliedHistory_Request',N'cfg',N'ConfigurationAppliedHistory',N'RequestId',N'cfg',N'ConfigurationChangeRequests',N'RequestId'),
    (N'FK_ConfigurationAppliedHistory_Actor',N'cfg',N'ConfigurationAppliedHistory',N'ActorUserId',N'iam',N'Users',N'UserId')
) expected(Name,ParentSchema,ParentTable,ParentColumn,ReferencedSchema,ReferencedTable,ReferencedColumn)
LEFT JOIN sys.foreign_keys foreignKey
  ON foreignKey.name=expected.Name
 AND foreignKey.parent_object_id=OBJECT_ID(QUOTENAME(expected.ParentSchema)+N'.'+QUOTENAME(expected.ParentTable))
LEFT JOIN sys.foreign_key_columns foreignKeyColumn
  ON foreignKeyColumn.constraint_object_id=foreignKey.object_id
LEFT JOIN sys.columns parentColumn
  ON parentColumn.object_id=foreignKey.parent_object_id
 AND parentColumn.column_id=foreignKeyColumn.parent_column_id
LEFT JOIN sys.tables parentTable
  ON parentTable.object_id=foreignKey.parent_object_id
LEFT JOIN sys.schemas parentSchema
  ON parentSchema.schema_id=parentTable.schema_id
LEFT JOIN sys.tables referencedTable
  ON referencedTable.object_id=foreignKey.referenced_object_id
LEFT JOIN sys.schemas referencedSchema
  ON referencedSchema.schema_id=referencedTable.schema_id
LEFT JOIN sys.columns referencedColumn
  ON referencedColumn.object_id=foreignKey.referenced_object_id
 AND referencedColumn.column_id=foreignKeyColumn.referenced_column_id
ORDER BY expected.Name;

SELECT expected.Name,
       CASE WHEN keyConstraint.object_id IS NOT NULL AND indexInfo.is_unique=1
                  AND indexInfo.is_disabled=0
                  AND keyColumn.name=expected.ColumnName
                  AND NOT EXISTS
                      (SELECT 1 FROM sys.index_columns additionalKey
                       WHERE additionalKey.object_id=indexInfo.object_id
                         AND additionalKey.index_id=indexInfo.index_id
                         AND additionalKey.key_ordinal>1)
            THEN N'PRESENT AND UNIQUE' ELSE N'MISSING OR MISMATCH' END AS Status
FROM (VALUES
    (N'UQ_ConfigurationChangeDecisions_Request',N'ConfigurationChangeDecisions',N'RequestId'),
    (N'UQ_ConfigurationAppliedHistory_Request',N'ConfigurationAppliedHistory',N'RequestId')
) expected(Name,TableName,ColumnName)
LEFT JOIN sys.key_constraints keyConstraint
  ON keyConstraint.name=expected.Name AND keyConstraint.type='UQ'
 AND keyConstraint.parent_object_id=OBJECT_ID(N'cfg.'+QUOTENAME(expected.TableName))
LEFT JOIN sys.indexes indexInfo
  ON indexInfo.object_id=keyConstraint.parent_object_id
 AND indexInfo.index_id=keyConstraint.unique_index_id
LEFT JOIN sys.index_columns indexed
  ON indexed.object_id=indexInfo.object_id AND indexed.index_id=indexInfo.index_id
 AND indexed.key_ordinal=1
LEFT JOIN sys.columns keyColumn
  ON keyColumn.object_id=indexed.object_id AND keyColumn.column_id=indexed.column_id
ORDER BY expected.Name;

IF OBJECT_ID(N'cfg.ConfigurationManagementPolicies',N'U') IS NOT NULL
BEGIN
    DECLARE @ApprovedCatalog TABLE(ConfigurationKey VARCHAR(150) PRIMARY KEY);
    INSERT @ApprovedCatalog VALUES
      ('auth.access_token_minutes'),
      ('auth.refresh_token_days'),
      ('auth.email_verification_hours'),
      ('security.max_login_attempts'),
      ('security.password.min_length'),
      ('security.auth_requests_per_minute'),
      ('registration.personal.enabled'),
      ('registration.organization.enabled'),
      ('registration.legal_consent_enforcement'),
      ('notification.email_verification_templates.enabled'),
      ('notification.email_verification_delivery_audit.enabled'),
      ('database.command_timeout_seconds');

    SELECT approved.ConfigurationKey,
           CASE WHEN policy.ConfigurationKey IS NULL THEN N'POLICY MISSING'
                WHEN config.ConfigurationId IS NULL THEN N'CONFIGURATION MISSING'
                WHEN config.IsActive=0 THEN N'INACTIVE'
                WHEN config.ValueType<>policy.ValueType OR config.StorageType<>policy.StorageType
                    THEN N'INVALID'
                ELSE N'PRESENCE ONLY - value not selected' END AS MetadataStatus,
           policy.ManagementStatus,policy.IsManageable,policy.RequiresApproval,policy.RequiresRestart,
           policy.MinimumInteger,policy.MaximumInteger,
           config.VersionNumber,config.CreatedAtUtc,config.UpdatedAtUtc
    FROM @ApprovedCatalog approved
    LEFT JOIN cfg.ConfigurationManagementPolicies policy
      ON policy.ConfigurationKey=approved.ConfigurationKey
    LEFT JOIN cfg.SystemConfigurations config
      ON config.ConfigurationKey=approved.ConfigurationKey
    ORDER BY approved.ConfigurationKey;

    SELECT (SELECT COUNT_BIG(*) FROM cfg.ConfigurationManagementPolicies) AS PolicyRowCount,
           (SELECT COUNT_BIG(*) FROM cfg.ConfigurationManagementPolicies policy
             WHERE NOT EXISTS(SELECT 1 FROM @ApprovedCatalog approved
                              WHERE approved.ConfigurationKey=policy.ConfigurationKey)) AS UnapprovedPolicyRowCount,
           (SELECT COUNT_BIG(*) FROM cfg.SystemConfigurations config
             WHERE NOT EXISTS(SELECT 1 FROM @ApprovedCatalog approved
                              WHERE approved.ConfigurationKey=config.ConfigurationKey)) AS UnclassifiedConfigurationCount;
END;

IF OBJECT_ID(N'cfg.ConfigurationChangeRequests',N'U') IS NOT NULL
    SELECT StatusCode,COUNT_BIG(*) AS RequestCount
    FROM cfg.ConfigurationChangeRequests
    GROUP BY StatusCode ORDER BY StatusCode;

IF OBJECT_ID(N'mst.Permissions',N'U') IS NOT NULL
   AND OBJECT_ID(N'mst.PermissionMatrixMetadata',N'U') IS NOT NULL
   AND OBJECT_ID(N'mst.RolePermissions',N'U') IS NOT NULL
BEGIN
    SELECT expected.Code,matrix.ReadinessCode,
           CASE WHEN permission.PermissionId IS NULL THEN N'MISSING DEFINITION'
                WHEN matrix.PermissionId IS NULL OR matrix.ReadinessCode IS NULL THEN N'MISSING MATRIX METADATA'
                WHEN matrix.ReadinessCode<>'HOLD' THEN N'OWNER REVIEW REQUIRED'
                ELSE N'HOLD' END AS AuthorizationReadiness,
           CASE WHEN mapping.PermissionId IS NULL THEN N'UNASSIGNED'
                ELSE N'ASSIGNED - OWNER REVIEW REQUIRED' END AS RoleMapping
    FROM (VALUES
      ('platform.configurations.read'),
      ('platform.configurations.request.create'),
      ('platform.configurations.request.edit'),
      ('platform.configurations.request.submit'),
      ('platform.configurations.request.cancel'),
      ('platform.configurations.approve'),
      ('platform.configurations.apply'),
      ('platform.configurations.history')
    ) expected(Code)
    LEFT JOIN mst.Permissions permission ON permission.Code=expected.Code
    LEFT JOIN mst.PermissionMatrixMetadata matrix ON matrix.PermissionId=permission.PermissionId
    LEFT JOIN mst.RolePermissions mapping ON mapping.PermissionId=permission.PermissionId
    ORDER BY expected.Code;
END;

SELECT N'Metadata-only evidence; no SQL Server execution, live UAT, effective grant, readiness activation, or production-ready claim.' AS Scope;
GO
