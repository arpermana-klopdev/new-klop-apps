:on error exit
:setvar KLOP_ENVIRONMENT "Development"
:setvar KLOP_EXPECTED_DATABASE "KlopPlatformDB"
:setvar KLOP_APPROVAL_TICKET "UNSET"
:setvar KLOP_APPLY_CHANGES "NO"

-- v1.13 PROPOSAL ONLY: tenant document permission catalog, not a deployment instruction.
-- The version identifies this additive proposal; it is not an applied migration.
-- document.read: read document-related resources.
-- document.upload: upload documents.
-- document.group.manage: create or change document groups.
-- document.preview: preview document content.
-- document.review: review documents.
--
-- The v1.10 iam.usp_ValidateSessionAccess and iam.usp_GetTenantPermissions require
-- an active TENANT permission, a tenant-type-specific role mapping and active
-- readiness allowing effective use. These proposed definitions are unassigned
-- and HOLD (neither effective nor matrix-editable); IsActive=1 only makes each
-- catalog entry available for future review. Separate policy approval, readiness
-- changes and tenant-type-specific mappings would be needed to enable access.
-- The v1.10 session procedure also accepts PENDING tenants; this catalog does not
-- enforce an ACTIVE-only tenant policy or address status-check race conditions.
-- This template creates no role/user assignments, grants, databases or procedures.
-- No existing definitions, metadata or mappings are changed; conflicting existing
-- rows cause a rollback and require manual reconciliation. DBA review and explicit
-- approval are required before any later execution in the reviewed development DB.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @ApplyChanges NVARCHAR(20)=N'$(KLOP_APPLY_CHANGES)';
DECLARE @ApprovalTicket NVARCHAR(200)=LTRIM(RTRIM(N'$(KLOP_APPROVAL_TICKET)'));
IF @ApplyChanges<>N'APPROVED' OR @ApprovalTicket IN(N'',N'UNSET')
    THROW 53600, 'Proposal only: explicit approval and a change ticket are required.', 1;
IF LEN(@ApprovalTicket)>100
    THROW 53601, 'Approval ticket must fit the audit RequestId field.', 1;
IF N'$(KLOP_ENVIRONMENT)'<>N'Development' OR @@SERVERNAME<>N'DEV-PC\SQLEXPRESS'
    THROW 53602, 'Refused: this template is restricted to the reviewed Development environment.', 1;
IF N'$(KLOP_EXPECTED_DATABASE)'<>N'KlopPlatformDB' OR DB_NAME()<>N'$(KLOP_EXPECTED_DATABASE)'
    THROW 53603, 'Refused: target database does not match the reviewed Development database.', 1;
IF @@TRANCOUNT<>0
    THROW 53604, 'Refused: this proposal must not run inside an existing transaction.', 1;
IF OBJECT_ID(N'mst.RoleScopes',N'U') IS NULL OR OBJECT_ID(N'mst.Permissions',N'U') IS NULL
   OR OBJECT_ID(N'mst.RolePermissions',N'U') IS NULL
   OR OBJECT_ID(N'mst.PermissionMatrixMetadata',N'U') IS NULL
   OR OBJECT_ID(N'mst.PermissionReadinessStatuses',N'U') IS NULL
   OR OBJECT_ID(N'mst.AuditActionTypes',N'U') IS NULL
   OR OBJECT_ID(N'mst.AuditResultTypes',N'U') IS NULL
   OR OBJECT_ID(N'aud.AuditEvents',N'U') IS NULL
    THROW 53605, 'Required v1.10 RBAC and audit tables are missing.', 1;

DECLARE @Seeds TABLE
(
    Code VARCHAR(150) NOT NULL PRIMARY KEY,
    Name NVARCHAR(200) NOT NULL,
    Description NVARCHAR(1000) NOT NULL,
    ResourceCode VARCHAR(100) NOT NULL,
    ActionCode VARCHAR(120) NOT NULL,
    SortOrder INT NOT NULL
);
INSERT @Seeds(Code,Name,Description,ResourceCode,ActionCode,SortOrder) VALUES
('document.read',N'Read documents',N'Read document-related resources.', 'document','read',850),
('document.upload',N'Upload documents',N'Upload documents.', 'document','upload',851),
('document.group.manage',N'Manage document groups',N'Create or change document groups.', 'group','manage',852),
('document.preview',N'Preview documents',N'Preview document content.', 'document','preview',853),
('document.review',N'Review documents',N'Review documents.', 'document','review',854);

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @TenantScopeId BIGINT;
    SELECT @TenantScopeId=RoleScopeId
    FROM mst.RoleScopes WITH(UPDLOCK,HOLDLOCK)
    WHERE Code='TENANT' AND IsActive=1;
    IF @TenantScopeId IS NULL
        THROW 53606, 'An active TENANT scope is required.', 1;
    IF NOT EXISTS
    (
        SELECT 1 FROM mst.PermissionReadinessStatuses WITH(UPDLOCK,HOLDLOCK)
        WHERE Code='HOLD' AND IsActive=1 AND AllowsEffective=0 AND AllowsMatrixEdit=0
    )
        THROW 53607, 'Fail-closed HOLD readiness is required.', 1;

    IF EXISTS
    (
        SELECT 1 FROM @Seeds seed
        JOIN mst.Permissions permission WITH(UPDLOCK,HOLDLOCK) ON permission.Code=seed.Code
        WHERE permission.RoleScopeId<>@TenantScopeId OR permission.IsActive<>1 OR permission.IsSystem<>1
    )
        THROW 53608, 'A proposed code has incompatible scope or security metadata.', 1;
    IF EXISTS
    (
        SELECT 1 FROM @Seeds seed
        JOIN mst.Permissions permission WITH(UPDLOCK,HOLDLOCK) ON permission.Code=seed.Code
        JOIN mst.RolePermissions mapping WITH(UPDLOCK,HOLDLOCK) ON mapping.PermissionId=permission.PermissionId
    )
        THROW 53609, 'A proposed permission is already mapped; reconcile it manually.', 1;
    IF EXISTS
    (
        SELECT 1 FROM @Seeds seed
        JOIN mst.Permissions permission WITH(UPDLOCK,HOLDLOCK) ON permission.Code=seed.Code
        JOIN mst.PermissionMatrixMetadata matrix WITH(UPDLOCK,HOLDLOCK) ON matrix.PermissionId=permission.PermissionId
        WHERE matrix.ReadinessCode<>'HOLD' OR matrix.ModuleCode<>'document'
           OR matrix.ResourceCode<>seed.ResourceCode OR matrix.ActionCode<>seed.ActionCode
    )
        THROW 53610, 'Existing matrix metadata is incompatible with the proposed HOLD definitions.', 1;

    DECLARE @CreatedPermissions TABLE(PermissionId BIGINT PRIMARY KEY,Code VARCHAR(150) NOT NULL);
    DECLARE @CreatedMetadata TABLE(PermissionId BIGINT PRIMARY KEY);
    INSERT mst.Permissions(RoleScopeId,Code,Name,Description,SortOrder,IsActive,IsSystem,CreatedAtUtc)
    OUTPUT inserted.PermissionId,inserted.Code INTO @CreatedPermissions(PermissionId,Code)
    SELECT @TenantScopeId,seed.Code,seed.Name,seed.Description,seed.SortOrder,1,1,SYSUTCDATETIME()
    FROM @Seeds seed
    WHERE NOT EXISTS
    (
        SELECT 1 FROM mst.Permissions existing WITH(UPDLOCK,HOLDLOCK)
        WHERE existing.Code=seed.Code
    );

    INSERT mst.PermissionMatrixMetadata
        (PermissionId,ModuleCode,ResourceCode,ActionCode,PermissionDescription,ReadinessCode,RestrictionReason)
    OUTPUT inserted.PermissionId INTO @CreatedMetadata(PermissionId)
    SELECT permission.PermissionId,'document',seed.ResourceCode,seed.ActionCode,seed.Description,'HOLD',
           N'Unassigned and held pending separate authorization policy approval.'
    FROM @Seeds seed
    JOIN mst.Permissions permission ON permission.Code=seed.Code
    WHERE NOT EXISTS
    (
        SELECT 1 FROM mst.PermissionMatrixMetadata matrix WITH(UPDLOCK,HOLDLOCK)
        WHERE matrix.PermissionId=permission.PermissionId
    );

    IF EXISTS
    (
        SELECT 1 FROM @Seeds seed
        JOIN mst.Permissions permission ON permission.Code=seed.Code
        LEFT JOIN mst.PermissionMatrixMetadata matrix ON matrix.PermissionId=permission.PermissionId
        WHERE permission.RoleScopeId<>@TenantScopeId OR permission.IsActive<>1 OR permission.IsSystem<>1
           OR matrix.PermissionId IS NULL OR matrix.ReadinessCode<>'HOLD'
           OR matrix.ModuleCode<>'document' OR matrix.ResourceCode<>seed.ResourceCode
           OR matrix.ActionCode<>seed.ActionCode
           OR EXISTS(SELECT 1 FROM mst.RolePermissions mapping WITH(UPDLOCK,HOLDLOCK)
                     WHERE mapping.PermissionId=permission.PermissionId)
    )
        THROW 53611, 'Document catalog must remain unassigned and on HOLD.', 1;

    IF EXISTS(SELECT 1 FROM @CreatedPermissions) OR EXISTS(SELECT 1 FROM @CreatedMetadata)
    BEGIN
        DECLARE @AuditActionId BIGINT=(SELECT AuditActionTypeId FROM mst.AuditActionTypes WHERE Code='CREATE' AND IsActive=1);
        DECLARE @AuditResultId BIGINT=(SELECT AuditResultTypeId FROM mst.AuditResultTypes WHERE Code='SUCCESS' AND IsActive=1);
        IF @AuditActionId IS NULL OR @AuditResultId IS NULL
            THROW 53612, 'Required CREATE/SUCCESS audit definitions are missing.', 1;
        INSERT aud.AuditEvents
            (ActorService,AuditActionTypeId,AuditResultTypeId,TargetType,TargetId,
             ChangeSummaryJson,RequestId,CorrelationId)
        SELECT CONCAT(N'KLOP.DOCUMENT PROPOSAL DBA: ',SUSER_SNAME()),@AuditActionId,@AuditResultId,
               N'TENANT_PERMISSION_MATRIX',permission.Code,
               (SELECT permission.Code AS PermissionCode,N'TENANT' AS Scope,N'HOLD' AS Readiness,
                       N'UNASSIGNED' AS RoleMapping FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),
               CONVERT(VARCHAR(100),@ApprovalTicket),NEWID()
        FROM mst.Permissions permission
        WHERE EXISTS(SELECT 1 FROM @CreatedPermissions created WHERE created.PermissionId=permission.PermissionId)
           OR EXISTS(SELECT 1 FROM @CreatedMetadata created WHERE created.PermissionId=permission.PermissionId);
    END;
    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
