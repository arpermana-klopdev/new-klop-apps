-- Read-only validation of direct v1.12 grants to the reviewed runtime role.
-- Does not reveal member identities or change permissions.
SET NOCOUNT ON;

DECLARE @RuntimeRoleId INT=DATABASE_PRINCIPAL_ID(N'klop_app_runtime');
SELECT N'klop_app_runtime' AS RuntimeRole,
       CASE WHEN @RuntimeRoleId IS NULL THEN N'MISSING'
            WHEN EXISTS(SELECT 1 FROM sys.database_principals
                        WHERE principal_id=@RuntimeRoleId AND type='R') THEN N'PRESENT'
            ELSE N'INVALID PRINCIPAL TYPE' END AS RoleStatus,
       (SELECT COUNT_BIG(*) FROM sys.database_role_members
        WHERE role_principal_id=@RuntimeRoleId) AS DirectMemberCount,
       (SELECT COUNT_BIG(*) FROM sys.database_role_members
        WHERE member_principal_id=@RuntimeRoleId) AS NestedRoleMembershipCount,
       (SELECT COUNT_BIG(*) FROM sys.database_permissions
        WHERE grantee_principal_id=@RuntimeRoleId AND major_id=0
          AND state IN('G','W')) AS DirectDatabaseGrantCount,
       (SELECT COUNT_BIG(*) FROM sys.database_permissions
        WHERE grantee_principal_id=@RuntimeRoleId AND major_id=SCHEMA_ID(N'cfg')
          AND state IN('G','W')) AS DirectConfigurationSchemaGrantCount,
       (SELECT COUNT_BIG(*) FROM sys.database_permissions permission
        JOIN sys.objects objectInfo ON objectInfo.object_id=permission.major_id
        WHERE permission.grantee_principal_id=@RuntimeRoleId
          AND objectInfo.schema_id=SCHEMA_ID(N'cfg')
          AND objectInfo.type IN('U','V')
          AND permission.state IN('G','W')) AS DirectConfigurationTableOrViewGrantCount,
       (SELECT COUNT_BIG(*) FROM sys.database_permissions permission
        JOIN sys.objects objectInfo ON objectInfo.object_id=permission.major_id
        WHERE permission.grantee_principal_id=@RuntimeRoleId
          AND objectInfo.schema_id=SCHEMA_ID(N'cfg')
          AND objectInfo.type='P'
          AND permission.permission_name='EXECUTE'
          AND permission.state IN('G','W')) AS DirectConfigurationProcedureExecuteGrantCount,
       (SELECT COUNT_BIG(*) FROM sys.database_permissions permission
        JOIN sys.objects objectInfo ON objectInfo.object_id=permission.major_id
        WHERE permission.grantee_principal_id=@RuntimeRoleId
          AND objectInfo.schema_id=SCHEMA_ID(N'cfg')
          AND objectInfo.type='P'
          AND permission.permission_name='EXECUTE'
          AND permission.state IN('G','W')
          AND NOT EXISTS
          (
              SELECT 1 FROM (VALUES
                  (N'usp_ConfigurationManagement_ListCatalog'),
                  (N'usp_ConfigurationManagement_ListRequests'),
                  (N'usp_ConfigurationManagement_ListHistory'),
                  (N'usp_ConfigurationManagement_CreateDraft'),
                  (N'usp_ConfigurationManagement_UpdateDraft'),
                  (N'usp_ConfigurationManagement_Transition'),
                  (N'usp_ConfigurationManagement_Apply')
              ) expected(ProcedureName)
              WHERE expected.ProcedureName=objectInfo.name
          )) AS UnexpectedConfigurationProcedureExecuteGrantCount,
       N'Inherited database roles, ownership, server roles, Windows group nesting, and effective permissions require separate DBA review.' AS EffectiveAccessCaveat;

DECLARE @Expected TABLE(SchemaName SYSNAME,ProcedureName SYSNAME,PRIMARY KEY(SchemaName,ProcedureName));
INSERT @Expected VALUES
    (N'cfg',N'usp_ConfigurationManagement_ListCatalog'),
    (N'cfg',N'usp_ConfigurationManagement_ListRequests'),
    (N'cfg',N'usp_ConfigurationManagement_ListHistory'),
    (N'cfg',N'usp_ConfigurationManagement_CreateDraft'),
    (N'cfg',N'usp_ConfigurationManagement_UpdateDraft'),
    (N'cfg',N'usp_ConfigurationManagement_Transition'),
    (N'cfg',N'usp_ConfigurationManagement_Apply');

SELECT expected.SchemaName,expected.ProcedureName,
       CASE WHEN @RuntimeRoleId IS NULL THEN N'ROLE MISSING'
            WHEN objectInfo.object_id IS NULL THEN N'PROCEDURE MISSING'
            WHEN EXISTS
            (
                SELECT 1 FROM sys.database_permissions permission
                WHERE permission.grantee_principal_id=@RuntimeRoleId
                  AND permission.major_id=objectInfo.object_id
                  AND permission.permission_name='EXECUTE'
                  AND permission.state='G'
            ) THEN N'GRANTED'
            ELSE N'MISSING OR NON-EXACT GRANT' END AS ExecuteGrantStatus,
       (SELECT COUNT_BIG(*) FROM sys.database_permissions permission
        WHERE permission.grantee_principal_id=@RuntimeRoleId
          AND permission.major_id=objectInfo.object_id
          AND permission.state IN('G','W')
          AND NOT(permission.permission_name='EXECUTE' AND permission.state='G')) AS UnexpectedDirectPermissionCount
FROM @Expected expected
LEFT JOIN sys.schemas schemaInfo ON schemaInfo.name=expected.SchemaName
LEFT JOIN sys.objects objectInfo ON objectInfo.schema_id=schemaInfo.schema_id
    AND objectInfo.name=expected.ProcedureName AND objectInfo.type='P'
ORDER BY expected.SchemaName,expected.ProcedureName;
GO
