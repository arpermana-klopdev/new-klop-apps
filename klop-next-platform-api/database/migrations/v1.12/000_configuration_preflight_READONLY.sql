-- Read-only prerequisite and collision check for the proposed v1.12 configuration workflow.
-- Does not inspect configuration values, configuration keys, users, roles, or secret references.
SET NOCOUNT ON;

SELECT @@SERVERNAME AS ServerName, DB_NAME() AS DatabaseName,
       N'READ ONLY - no schema, seed, authorization, value, grant, or SMTP change' AS Scope;

SELECT prerequisite.Name,
       CASE WHEN prerequisite.ObjectId IS NULL THEN N'MISSING' ELSE N'PRESENT' END AS Status
FROM
(
    VALUES
        (N'cfg.SystemConfigurations', OBJECT_ID(N'cfg.SystemConfigurations', N'U')),
        (N'aud.AuditEvents', OBJECT_ID(N'aud.AuditEvents', N'U')),
        (N'mst.AuditActionTypes', OBJECT_ID(N'mst.AuditActionTypes', N'U')),
        (N'mst.AuditResultTypes', OBJECT_ID(N'mst.AuditResultTypes', N'U')),
        (N'mst.Permissions', OBJECT_ID(N'mst.Permissions', N'U')),
        (N'mst.RoleScopes', OBJECT_ID(N'mst.RoleScopes', N'U')),
        (N'mst.PermissionMatrixMetadata', OBJECT_ID(N'mst.PermissionMatrixMetadata', N'U')),
        (N'mst.PermissionReadinessStatuses', OBJECT_ID(N'mst.PermissionReadinessStatuses', N'U')),
        (N'mst.RolePermissions', OBJECT_ID(N'mst.RolePermissions', N'U')),
        (N'iam.PlatformRoleAssignments', OBJECT_ID(N'iam.PlatformRoleAssignments', N'U')),
        (N'iam.usp_ValidateSessionAccess', OBJECT_ID(N'iam.usp_ValidateSessionAccess', N'P')),
        (N'iam.usp_ValidatePlatformPermission', OBJECT_ID(N'iam.usp_ValidatePlatformPermission', N'P')),
        (N'iam.usp_GetPlatformPermissions', OBJECT_ID(N'iam.usp_GetPlatformPermissions', N'P')),
        (N'cfg.usp_Configuration_GetByKey', OBJECT_ID(N'cfg.usp_Configuration_GetByKey', N'P'))
) prerequisite(Name, ObjectId)
ORDER BY prerequisite.Name;

SELECT Proposed.Name,
       CASE WHEN Proposed.ObjectId IS NULL THEN N'AVAILABLE'
            ELSE N'EXISTS - STOP AND RECONCILE; DO NOT OVERWRITE' END AS Status
FROM
(
    VALUES
        (N'cfg.ConfigurationManagementPolicies', OBJECT_ID(N'cfg.ConfigurationManagementPolicies', N'U')),
        (N'cfg.ConfigurationChangeRequests', OBJECT_ID(N'cfg.ConfigurationChangeRequests', N'U')),
        (N'cfg.ConfigurationChangeDecisions', OBJECT_ID(N'cfg.ConfigurationChangeDecisions', N'U')),
        (N'cfg.ConfigurationAppliedHistory', OBJECT_ID(N'cfg.ConfigurationAppliedHistory', N'U')),
        (N'cfg.usp_ConfigurationManagement_ListCatalog', OBJECT_ID(N'cfg.usp_ConfigurationManagement_ListCatalog', N'P')),
        (N'cfg.usp_ConfigurationManagement_ListRequests', OBJECT_ID(N'cfg.usp_ConfigurationManagement_ListRequests', N'P')),
        (N'cfg.usp_ConfigurationManagement_ListHistory', OBJECT_ID(N'cfg.usp_ConfigurationManagement_ListHistory', N'P')),
        (N'cfg.usp_ConfigurationManagement_CreateDraft', OBJECT_ID(N'cfg.usp_ConfigurationManagement_CreateDraft', N'P')),
        (N'cfg.usp_ConfigurationManagement_UpdateDraft', OBJECT_ID(N'cfg.usp_ConfigurationManagement_UpdateDraft', N'P')),
        (N'cfg.usp_ConfigurationManagement_Transition', OBJECT_ID(N'cfg.usp_ConfigurationManagement_Transition', N'P')),
        (N'cfg.usp_ConfigurationManagement_Apply', OBJECT_ID(N'cfg.usp_ConfigurationManagement_Apply', N'P'))
) Proposed(Name,ObjectId)
ORDER BY Proposed.Name;

IF OBJECT_ID(N'cfg.SystemConfigurations', N'U') IS NOT NULL
BEGIN
    SELECT expected.Name,
           CASE WHEN actual.column_id IS NULL THEN N'MISSING OR TYPE MISMATCH'
                ELSE N'PRESENT; TYPE AND NULLABILITY MATCH' END AS Status
    FROM (VALUES
       (N'ConfigurationId',TYPE_ID(N'bigint'),CONVERT(SMALLINT,8),CONVERT(BIT,0),CONVERT(TINYINT,19),CONVERT(TINYINT,0)),
       (N'ConfigurationKey',TYPE_ID(N'varchar'),CONVERT(SMALLINT,150),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'ConfigurationValue',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,-1),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'ValueType',TYPE_ID(N'varchar'),CONVERT(SMALLINT,20),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'Category',TYPE_ID(N'varchar'),CONVERT(SMALLINT,80),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'StorageType',TYPE_ID(N'varchar'),CONVERT(SMALLINT,30),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'Description',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,1000),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'DefaultValue',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,-1),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'MinNumericValue',TYPE_ID(N'decimal'),CONVERT(SMALLINT,9),CONVERT(BIT,1),CONVERT(TINYINT,18),CONVERT(TINYINT,4)),
       (N'MaxNumericValue',TYPE_ID(N'decimal'),CONVERT(SMALLINT,9),CONVERT(BIT,1),CONVERT(TINYINT,18),CONVERT(TINYINT,4)),
       (N'AllowedValuesJson',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,-1),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'ValidationPattern',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,600),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'RequiresApproval',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,1),CONVERT(TINYINT,0)),
       (N'VersionNumber',TYPE_ID(N'int'),CONVERT(SMALLINT,4),CONVERT(BIT,0),CONVERT(TINYINT,10),CONVERT(TINYINT,0)),
       (N'IsActive',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,1),CONVERT(TINYINT,0)),
       (N'IsSystem',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,1),CONVERT(TINYINT,0)),
       (N'IsEditable',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,1),CONVERT(TINYINT,0)),
       (N'IsSensitive',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,1),CONVERT(TINYINT,0)),
       (N'RequiresRestart',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,1),CONVERT(TINYINT,0)),
       (N'CreatedByUserId',TYPE_ID(N'bigint'),CONVERT(SMALLINT,8),CONVERT(BIT,1),CONVERT(TINYINT,19),CONVERT(TINYINT,0)),
       (N'CreatedAtUtc',TYPE_ID(N'datetime2'),CONVERT(SMALLINT,7),CONVERT(BIT,0),CONVERT(TINYINT,NULL),CONVERT(TINYINT,3)),
       (N'UpdatedAtUtc',TYPE_ID(N'datetime2'),CONVERT(SMALLINT,7),CONVERT(BIT,1),CONVERT(TINYINT,NULL),CONVERT(TINYINT,3)),
       (N'UpdatedByUserId',TYPE_ID(N'bigint'),CONVERT(SMALLINT,8),CONVERT(BIT,1),CONVERT(TINYINT,19),CONVERT(TINYINT,0)),
       (N'RowVersion',TYPE_ID(N'rowversion'),CONVERT(SMALLINT,8),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0))
    ) expected(Name,TypeId,MaxLength,IsNullable,PrecisionValue,ScaleValue)
    LEFT JOIN sys.columns actual ON actual.object_id=OBJECT_ID(N'cfg.SystemConfigurations')
       AND actual.name=expected.Name
    WHERE actual.column_id IS NULL OR actual.user_type_id<>expected.TypeId
       OR actual.max_length<>expected.MaxLength OR actual.is_nullable<>expected.IsNullable
       OR (expected.PrecisionValue IS NOT NULL AND actual.precision<>expected.PrecisionValue)
       OR actual.scale<>expected.ScaleValue
    ORDER BY expected.Name;

    SELECT N'ConfigurationKey unique index' AS Prerequisite,
           CASE WHEN EXISTS
           (
               SELECT 1 FROM sys.indexes indexInfo
               JOIN sys.index_columns indexed ON indexed.object_id=indexInfo.object_id
                                                AND indexed.index_id=indexInfo.index_id
               JOIN sys.columns columnInfo ON columnInfo.object_id=indexed.object_id
                                            AND columnInfo.column_id=indexed.column_id
               WHERE indexInfo.object_id=OBJECT_ID(N'cfg.SystemConfigurations')
                 AND indexInfo.name=N'UX_SystemConfigurations_ConfigurationKey'
                 AND indexInfo.is_unique=1 AND indexInfo.is_disabled=0
                 AND indexed.key_ordinal=1 AND columnInfo.name=N'ConfigurationKey'
                 AND NOT EXISTS
                     (SELECT 1 FROM sys.index_columns additionalKey
                      WHERE additionalKey.object_id=indexInfo.object_id
                        AND additionalKey.index_id=indexInfo.index_id
                        AND additionalKey.key_ordinal>1)
           ) THEN N'PRESENT' ELSE N'MISSING OR MISMATCH' END AS Status;
    SELECT N'ConfigurationId identity primary key' AS Prerequisite,
           CASE WHEN EXISTS
           (
               SELECT 1 FROM sys.columns columnInfo
               WHERE columnInfo.object_id=OBJECT_ID(N'cfg.SystemConfigurations')
                 AND columnInfo.name=N'ConfigurationId' AND columnInfo.is_identity=1
                 AND EXISTS
                 (
                     SELECT 1 FROM sys.index_columns indexed
                     JOIN sys.indexes indexInfo ON indexInfo.object_id=indexed.object_id
                                                 AND indexInfo.index_id=indexed.index_id
                     WHERE indexed.object_id=columnInfo.object_id
                       AND indexed.column_id=columnInfo.column_id
                       AND indexed.key_ordinal=1 AND indexInfo.is_primary_key=1
                 )
           ) THEN N'PRESENT' ELSE N'MISSING OR MISMATCH' END AS Status;
END;

SELECT N'iam.Users.UserId bigint key' AS Prerequisite,
       CASE WHEN EXISTS
       (
           SELECT 1 FROM sys.columns columnInfo
           WHERE columnInfo.object_id=OBJECT_ID(N'iam.Users',N'U')
             AND columnInfo.name=N'UserId' AND columnInfo.user_type_id=TYPE_ID(N'bigint')
             AND EXISTS
             (
                 SELECT 1 FROM sys.index_columns indexed
                 JOIN sys.indexes indexInfo ON indexInfo.object_id=indexed.object_id
                                             AND indexInfo.index_id=indexed.index_id
                 WHERE indexed.object_id=columnInfo.object_id
                   AND indexed.column_id=columnInfo.column_id
                   AND indexInfo.is_primary_key=1 AND indexed.key_ordinal=1
             )
       ) THEN N'PRESENT' ELSE N'MISSING OR MISMATCH' END AS Status;

SELECT N'Execution remains HOLD: owner-reviewed Development target and separate approval are required.' AS NextStep;
GO
