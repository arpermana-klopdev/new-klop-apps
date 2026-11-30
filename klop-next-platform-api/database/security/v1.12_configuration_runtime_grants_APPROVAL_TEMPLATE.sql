:on error exit
:setvar KLOP_ENVIRONMENT "Development"
:setvar KLOP_EXPECTED_DATABASE "KlopPlatformDB"
:setvar KLOP_RUNTIME_IDENTITY "UNSET"
:setvar KLOP_APPROVAL_TICKET "UNSET"
:setvar KLOP_APPLY_CHANGES "NO"

-- Exact EXECUTE-only grant proposal to the existing klop_app_runtime role.
-- The single existing role member must be independently owner-confirmed; this script never maps users.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ApplyChanges NVARCHAR(20)=N'$(KLOP_APPLY_CHANGES)';
DECLARE @ApprovalTicket NVARCHAR(200)=N'$(KLOP_APPROVAL_TICKET)';
DECLARE @RuntimeIdentity SYSNAME=N'$(KLOP_RUNTIME_IDENTITY)';
DECLARE @RuntimeRoleId INT=DATABASE_PRINCIPAL_ID(N'klop_app_runtime');
IF @ApplyChanges<>N'APPROVED' OR @ApprovalTicket IN(N'',N'UNSET') OR @RuntimeIdentity IN(N'',N'UNSET')
    THROW 53560, 'DRY RUN - owner approval, mapped runtime identity, and change ticket are required.', 1;
IF LEN(@ApprovalTicket)>100
    THROW 53561, 'Approval ticket must be at most 100 characters.', 1;
IF N'$(KLOP_ENVIRONMENT)'<>N'Development' OR @@SERVERNAME<>N'DEV-PC\SQLEXPRESS'
    THROW 53562, 'Refused: this template is restricted to the reviewed Development environment.', 1;
IF N'$(KLOP_EXPECTED_DATABASE)'<>N'KlopPlatformDB' OR DB_NAME()<>N'$(KLOP_EXPECTED_DATABASE)'
    THROW 53563, 'Refused: target database does not match the reviewed Development database.', 1;
IF @RuntimeRoleId IS NULL
   OR NOT EXISTS(SELECT 1 FROM sys.database_principals
                 WHERE principal_id=@RuntimeRoleId AND type='R')
    THROW 53564, 'The reviewed klop_app_runtime role is unavailable or has the wrong principal type.', 1;
IF NOT EXISTS(SELECT 1 FROM sys.database_principals
              WHERE name=@RuntimeIdentity AND type IN('S','U','G','E','X'))
   OR (SELECT COUNT_BIG(*) FROM sys.database_role_members
       WHERE role_principal_id=@RuntimeRoleId)<>1
   OR NOT EXISTS
      (SELECT 1 FROM sys.database_role_members membership
       JOIN sys.database_principals member ON member.principal_id=membership.member_principal_id
       WHERE membership.role_principal_id=@RuntimeRoleId
         AND member.name=@RuntimeIdentity AND member.type IN('S','U','G','E','X'))
   OR EXISTS(SELECT 1 FROM sys.database_role_members
             WHERE member_principal_id=@RuntimeRoleId)
    THROW 53564, 'The role must have exactly the owner-confirmed existing user and no nested role membership.', 1;

DECLARE @Procedures TABLE(SchemaName SYSNAME,ProcedureName SYSNAME,PRIMARY KEY(SchemaName,ProcedureName));
INSERT @Procedures VALUES
    (N'cfg',N'usp_ConfigurationManagement_ListCatalog'),
    (N'cfg',N'usp_ConfigurationManagement_ListRequests'),
    (N'cfg',N'usp_ConfigurationManagement_ListHistory'),
    (N'cfg',N'usp_ConfigurationManagement_CreateDraft'),
    (N'cfg',N'usp_ConfigurationManagement_UpdateDraft'),
    (N'cfg',N'usp_ConfigurationManagement_Transition'),
    (N'cfg',N'usp_ConfigurationManagement_Apply');
IF EXISTS(SELECT 1 FROM @Procedures p
          WHERE OBJECT_ID(QUOTENAME(p.SchemaName)+N'.'+QUOTENAME(p.ProcedureName),N'P') IS NULL)
    THROW 53565, 'A required v1.12 stored procedure is missing; no grant was applied.', 1;
IF @ApplyChanges<>N'APPROVED'
BEGIN
    SELECT N'DRY RUN - NO GRANTS' AS Status,N'klop_app_runtime' AS ProposedRole,
           @RuntimeIdentity AS OwnerConfirmedExistingMember,
           QUOTENAME(SchemaName)+N'.'+QUOTENAME(ProcedureName) AS ProposedExecuteObject
    FROM @Procedures ORDER BY SchemaName,ProcedureName;
    RETURN;
END;

BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @Grant NVARCHAR(MAX);
    DECLARE procedureCursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT SchemaName,ProcedureName FROM @Procedures ORDER BY SchemaName,ProcedureName;
    DECLARE @Schema SYSNAME,@Procedure SYSNAME;
    OPEN procedureCursor;
    FETCH NEXT FROM procedureCursor INTO @Schema,@Procedure;
    WHILE @@FETCH_STATUS=0
    BEGIN
        SET @Grant=N'GRANT EXECUTE ON OBJECT::'+QUOTENAME(@Schema)+N'.'+QUOTENAME(@Procedure)
                   +N' TO [klop_app_runtime];';
        EXEC sys.sp_executesql @Grant;
        FETCH NEXT FROM procedureCursor INTO @Schema,@Procedure;
    END;
    CLOSE procedureCursor;
    DEALLOCATE procedureCursor;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF CURSOR_STATUS('local','procedureCursor')>=0 CLOSE procedureCursor;
    IF CURSOR_STATUS('local','procedureCursor')>-3 DEALLOCATE procedureCursor;
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
