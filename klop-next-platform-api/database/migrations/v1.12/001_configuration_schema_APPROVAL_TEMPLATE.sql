:on error exit
:setvar KLOP_ENVIRONMENT "Development"
:setvar KLOP_EXPECTED_DATABASE "KlopPlatformDB"
:setvar KLOP_APPROVAL_TICKET "UNSET"
:setvar KLOP_APPLY_CHANGES "NO"

-- Proposed additive policy and immutable configuration change lifecycle schema.
-- No configuration values, existing defaults, roles, users, or role mappings are seeded or changed.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @ApplyChanges NVARCHAR(20)=N'$(KLOP_APPLY_CHANGES)';
DECLARE @ApprovalTicket NVARCHAR(200)=N'$(KLOP_APPROVAL_TICKET)';
IF @ApplyChanges<>N'APPROVED' OR @ApprovalTicket IN(N'',N'UNSET')
    THROW 53500, 'DRY RUN - explicit owner approval and a change ticket are required.', 1;
IF LEN(@ApprovalTicket)>100
    THROW 53500, 'Approval ticket must be at most 100 characters.', 1;
IF N'$(KLOP_ENVIRONMENT)'<>N'Development' OR @@SERVERNAME<>N'DEV-PC\SQLEXPRESS'
    THROW 53501, 'Refused: this template is restricted to the reviewed Development environment.', 1;
IF N'$(KLOP_EXPECTED_DATABASE)'<>N'KlopPlatformDB' OR DB_NAME()<>N'$(KLOP_EXPECTED_DATABASE)'
    THROW 53502, 'Refused: target database does not match the reviewed Development database.', 1;
IF OBJECT_ID(N'cfg.SystemConfigurations',N'U') IS NULL
   OR OBJECT_ID(N'aud.AuditEvents',N'U') IS NULL
   OR OBJECT_ID(N'iam.Users',N'U') IS NULL
   OR OBJECT_ID(N'mst.AuditActionTypes',N'U') IS NULL
   OR OBJECT_ID(N'mst.AuditResultTypes',N'U') IS NULL
   OR OBJECT_ID(N'iam.usp_ValidateSessionAccess',N'P') IS NULL
   OR OBJECT_ID(N'iam.usp_ValidatePlatformPermission',N'P') IS NULL
   OR OBJECT_ID(N'iam.usp_GetPlatformPermissions',N'P') IS NULL
    THROW 53503, 'The existing configuration, audit, and v1.10/v1.11 authorization prerequisites are required.', 1;
IF NOT EXISTS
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
)
   OR EXISTS
      (SELECT 1 FROM cfg.SystemConfigurations
       GROUP BY ConfigurationKey HAVING COUNT_BIG(*)>1)
    THROW 53503, 'The existing configuration key must be unique before v1.12 can be proposed.', 1;
IF COL_LENGTH(N'cfg.SystemConfigurations',N'ConfigurationKey') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'ConfigurationValue') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'ValueType') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'StorageType') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'MinNumericValue') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'MaxNumericValue') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'RequiresApproval') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'VersionNumber') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'IsActive') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'IsEditable') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'IsSensitive') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'RequiresRestart') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'UpdatedByUserId') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'UpdatedAtUtc') IS NULL
   OR COL_LENGTH(N'cfg.SystemConfigurations',N'RowVersion') IS NULL
    THROW 53503, 'The existing configuration table does not match the reviewed v1.1 source schema.', 1;
IF EXISTS
(
    SELECT expected.Name
    FROM (VALUES
       (N'ConfigurationKey',TYPE_ID(N'varchar'),CONVERT(SMALLINT,150),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'ConfigurationValue',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,-1),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'ValueType',TYPE_ID(N'varchar'),CONVERT(SMALLINT,20),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'Category',TYPE_ID(N'varchar'),CONVERT(SMALLINT,80),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'StorageType',TYPE_ID(N'varchar'),CONVERT(SMALLINT,30),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'Description',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,1000),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'DefaultValue',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,-1),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'MinNumericValue',TYPE_ID(N'decimal'),CONVERT(SMALLINT,9),CONVERT(BIT,1),CONVERT(TINYINT,18),CONVERT(TINYINT,4)),
       (N'MaxNumericValue',TYPE_ID(N'decimal'),CONVERT(SMALLINT,9),CONVERT(BIT,1),CONVERT(TINYINT,18),CONVERT(TINYINT,4)),
       (N'RequiresApproval',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'VersionNumber',TYPE_ID(N'int'),CONVERT(SMALLINT,4),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'IsActive',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'IsSystem',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'IsEditable',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'IsSensitive',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'RequiresRestart',TYPE_ID(N'bit'),CONVERT(SMALLINT,1),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'AllowedValuesJson',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,-1),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'ValidationPattern',TYPE_ID(N'nvarchar'),CONVERT(SMALLINT,600),CONVERT(BIT,1),CONVERT(TINYINT,0),CONVERT(TINYINT,0)),
       (N'CreatedByUserId',TYPE_ID(N'bigint'),CONVERT(SMALLINT,8),CONVERT(BIT,1),CONVERT(TINYINT,19),CONVERT(TINYINT,0)),
       (N'CreatedAtUtc',TYPE_ID(N'datetime2'),CONVERT(SMALLINT,7),CONVERT(BIT,0),CONVERT(TINYINT,NULL),CONVERT(TINYINT,3)),
       (N'UpdatedAtUtc',TYPE_ID(N'datetime2'),CONVERT(SMALLINT,7),CONVERT(BIT,1),CONVERT(TINYINT,NULL),CONVERT(TINYINT,3)),
       (N'RowVersion',TYPE_ID(N'rowversion'),CONVERT(SMALLINT,8),CONVERT(BIT,0),CONVERT(TINYINT,0),CONVERT(TINYINT,0))
    ) expected(Name,TypeId,MaxLength,IsNullable,PrecisionValue,ScaleValue)
    LEFT JOIN sys.columns actual ON actual.object_id=OBJECT_ID(N'cfg.SystemConfigurations')
       AND actual.name=expected.Name
    WHERE actual.column_id IS NULL OR actual.user_type_id<>expected.TypeId
       OR actual.max_length<>expected.MaxLength OR actual.is_nullable<>expected.IsNullable
       OR (expected.PrecisionValue IS NOT NULL AND actual.precision<>expected.PrecisionValue)
       OR actual.scale<>expected.ScaleValue
)
    THROW 53503, 'The existing configuration column types or nullability do not match the reviewed v1.1 schema.', 1;
IF OBJECT_ID(N'cfg.ConfigurationManagementPolicies',N'U') IS NOT NULL
   OR OBJECT_ID(N'cfg.ConfigurationChangeRequests',N'U') IS NOT NULL
   OR OBJECT_ID(N'cfg.ConfigurationChangeDecisions',N'U') IS NOT NULL
   OR OBJECT_ID(N'cfg.ConfigurationAppliedHistory',N'U') IS NOT NULL
    THROW 53504, 'A v1.12 object already exists; stop for explicit reconciliation.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    CREATE TABLE cfg.ConfigurationManagementPolicies
    (
        ConfigurationKey VARCHAR(150) NOT NULL
            CONSTRAINT PK_ConfigurationManagementPolicies PRIMARY KEY,
        Category VARCHAR(80) NOT NULL,
        ValueType VARCHAR(20) NOT NULL,
        StorageType VARCHAR(30) NOT NULL,
        RequiresApproval BIT NOT NULL,
        RequiresRestart BIT NOT NULL,
        MinimumInteger INT NULL,
        MaximumInteger INT NULL,
        IsManageable BIT NOT NULL CONSTRAINT DF_ConfigurationManagementPolicies_IsManageable DEFAULT(0),
        ManagementStatus VARCHAR(20) NOT NULL CONSTRAINT DF_ConfigurationManagementPolicies_Status DEFAULT('HOLD'),
        CreatedAtUtc DATETIME2(3) NOT NULL CONSTRAINT DF_ConfigurationManagementPolicies_Created DEFAULT(SYSUTCDATETIME()),
        UpdatedAtUtc DATETIME2(3) NULL,
        RowVersion ROWVERSION NOT NULL,
        CONSTRAINT CK_ConfigurationManagementPolicies_Status CHECK
            ((ManagementStatus COLLATE Latin1_General_100_BIN2='HOLD' AND DATALENGTH(ManagementStatus)=4)
             OR (ManagementStatus COLLATE Latin1_General_100_BIN2='ACTIVE' AND DATALENGTH(ManagementStatus)=6)),
        CONSTRAINT CK_ConfigurationManagementPolicies_Managed CHECK(IsManageable=0 OR ManagementStatus='ACTIVE'),
        CONSTRAINT CK_ConfigurationManagementPolicies_IntegerBounds CHECK
            ((MinimumInteger IS NULL AND MaximumInteger IS NULL)
             OR (ValueType='INTEGER' AND MinimumInteger IS NOT NULL
                 AND MaximumInteger IS NOT NULL AND MinimumInteger<=MaximumInteger))
    );

    CREATE TABLE cfg.ConfigurationChangeRequests
    (
        RequestId UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ConfigurationChangeRequests PRIMARY KEY
            DEFAULT(NEWSEQUENTIALID()),
        ConfigurationKey VARCHAR(150) NOT NULL,
        ProposedInteger INT NOT NULL,
        ExpectedVersionNumber INT NOT NULL,
        ExpectedTargetRowVersion BINARY(8) NOT NULL,
        ExpectedPolicyRowVersion BINARY(8) NOT NULL,
        ReasonCode VARCHAR(40) NOT NULL,
        StatusCode VARCHAR(20) NOT NULL CONSTRAINT DF_ConfigurationChangeRequests_Status DEFAULT('DRAFT'),
        RequesterUserId BIGINT NOT NULL,
        ApproverUserId BIGINT NULL,
        AppliedByUserId BIGINT NULL,
        CreatedAtUtc DATETIME2(3) NOT NULL CONSTRAINT DF_ConfigurationChangeRequests_Created DEFAULT(SYSUTCDATETIME()),
        UpdatedAtUtc DATETIME2(3) NULL,
        SubmittedAtUtc DATETIME2(3) NULL,
        DecidedAtUtc DATETIME2(3) NULL,
        AppliedAtUtc DATETIME2(3) NULL,
        RowVersion ROWVERSION NOT NULL,
        CONSTRAINT FK_ConfigurationChangeRequests_Policy FOREIGN KEY(ConfigurationKey)
            REFERENCES cfg.ConfigurationManagementPolicies(ConfigurationKey),
        CONSTRAINT CK_ConfigurationChangeRequests_Status CHECK
            ((StatusCode COLLATE Latin1_General_100_BIN2='DRAFT' AND DATALENGTH(StatusCode)=5)
             OR (StatusCode COLLATE Latin1_General_100_BIN2='SUBMITTED' AND DATALENGTH(StatusCode)=9)
             OR (StatusCode COLLATE Latin1_General_100_BIN2='APPROVED' AND DATALENGTH(StatusCode)=8)
             OR (StatusCode COLLATE Latin1_General_100_BIN2='REJECTED' AND DATALENGTH(StatusCode)=8)
             OR (StatusCode COLLATE Latin1_General_100_BIN2='CANCELED' AND DATALENGTH(StatusCode)=8)
             OR (StatusCode COLLATE Latin1_General_100_BIN2='APPLIED' AND DATALENGTH(StatusCode)=7)),
        CONSTRAINT CK_ConfigurationChangeRequests_Reason CHECK
            ((ReasonCode COLLATE Latin1_General_100_BIN2='ROUTINE_MAINTENANCE' AND DATALENGTH(ReasonCode)=19)
             OR (ReasonCode COLLATE Latin1_General_100_BIN2='CAPACITY_ADJUSTMENT' AND DATALENGTH(ReasonCode)=19)
             OR (ReasonCode COLLATE Latin1_General_100_BIN2='INCIDENT_FOLLOWUP' AND DATALENGTH(ReasonCode)=17)),
        CONSTRAINT CK_ConfigurationChangeRequests_Version CHECK(ExpectedVersionNumber>0)
        ,CONSTRAINT CK_ConfigurationChangeRequests_Actors CHECK
        (
            RequesterUserId>0
            AND (ApproverUserId IS NULL OR ApproverUserId<>RequesterUserId)
            AND (AppliedByUserId IS NULL OR AppliedByUserId<>RequesterUserId)
            AND (ApproverUserId IS NULL OR AppliedByUserId IS NULL OR ApproverUserId<>AppliedByUserId)
        )
        ,CONSTRAINT CK_ConfigurationChangeRequests_StateActors CHECK
        (
            (StatusCode='DRAFT' AND SubmittedAtUtc IS NULL AND DecidedAtUtc IS NULL
                AND AppliedAtUtc IS NULL AND ApproverUserId IS NULL AND AppliedByUserId IS NULL)
            OR (StatusCode='SUBMITTED' AND SubmittedAtUtc IS NOT NULL AND DecidedAtUtc IS NULL
                AND AppliedAtUtc IS NULL AND ApproverUserId IS NULL AND AppliedByUserId IS NULL)
            OR (StatusCode='APPROVED' AND SubmittedAtUtc IS NOT NULL AND DecidedAtUtc IS NOT NULL
                AND AppliedAtUtc IS NULL AND ApproverUserId IS NOT NULL AND AppliedByUserId IS NULL)
            OR (StatusCode='REJECTED' AND SubmittedAtUtc IS NOT NULL AND DecidedAtUtc IS NOT NULL
                AND AppliedAtUtc IS NULL AND ApproverUserId IS NOT NULL AND AppliedByUserId IS NULL)
            OR (StatusCode='CANCELED' AND AppliedAtUtc IS NULL AND AppliedByUserId IS NULL
                AND
                (
                    (DecidedAtUtc IS NULL AND ApproverUserId IS NULL)
                    OR (SubmittedAtUtc IS NOT NULL AND DecidedAtUtc IS NOT NULL
                        AND ApproverUserId IS NOT NULL AND ApproverUserId<>RequesterUserId)
                ))
            OR (StatusCode='APPLIED' AND SubmittedAtUtc IS NOT NULL AND DecidedAtUtc IS NOT NULL
                AND AppliedAtUtc IS NOT NULL AND ApproverUserId IS NOT NULL AND AppliedByUserId IS NOT NULL)
        )
        ,CONSTRAINT FK_ConfigurationChangeRequests_Requester FOREIGN KEY(RequesterUserId)
            REFERENCES iam.Users(UserId)
        ,CONSTRAINT FK_ConfigurationChangeRequests_Approver FOREIGN KEY(ApproverUserId)
            REFERENCES iam.Users(UserId)
        ,CONSTRAINT FK_ConfigurationChangeRequests_Applier FOREIGN KEY(AppliedByUserId)
            REFERENCES iam.Users(UserId)
    );

    CREATE TABLE cfg.ConfigurationChangeDecisions
    (
        DecisionId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ConfigurationChangeDecisions PRIMARY KEY,
        RequestId UNIQUEIDENTIFIER NOT NULL,
        DecisionCode VARCHAR(10) NOT NULL,
        ActorUserId BIGINT NOT NULL,
        OccurredAtUtc DATETIME2(3) NOT NULL CONSTRAINT DF_ConfigurationChangeDecisions_Occurred DEFAULT(SYSUTCDATETIME()),
        CONSTRAINT FK_ConfigurationChangeDecisions_Request FOREIGN KEY(RequestId)
            REFERENCES cfg.ConfigurationChangeRequests(RequestId),
        CONSTRAINT CK_ConfigurationChangeDecisions_Code CHECK
            ((DecisionCode COLLATE Latin1_General_100_BIN2='APPROVE' AND DATALENGTH(DecisionCode)=7)
             OR (DecisionCode COLLATE Latin1_General_100_BIN2='REJECT' AND DATALENGTH(DecisionCode)=6)),
        CONSTRAINT UQ_ConfigurationChangeDecisions_Request UNIQUE(RequestId)
        ,CONSTRAINT FK_ConfigurationChangeDecisions_Actor FOREIGN KEY(ActorUserId)
            REFERENCES iam.Users(UserId)
    );

    CREATE TABLE cfg.ConfigurationAppliedHistory
    (
        HistoryId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ConfigurationAppliedHistory PRIMARY KEY,
        RequestId UNIQUEIDENTIFIER NOT NULL,
        ConfigurationKey VARCHAR(150) NOT NULL,
        VersionNumber INT NOT NULL,
        AppliedInteger INT NOT NULL,
        ReasonCode VARCHAR(40) NOT NULL,
        ActorUserId BIGINT NOT NULL,
        OccurredAtUtc DATETIME2(3) NOT NULL CONSTRAINT DF_ConfigurationAppliedHistory_Occurred DEFAULT(SYSUTCDATETIME()),
        CONSTRAINT FK_ConfigurationAppliedHistory_Request FOREIGN KEY(RequestId)
            REFERENCES cfg.ConfigurationChangeRequests(RequestId),
        CONSTRAINT UQ_ConfigurationAppliedHistory_Request UNIQUE(RequestId),
        CONSTRAINT CK_ConfigurationAppliedHistory_Version CHECK(VersionNumber>0)
        ,CONSTRAINT FK_ConfigurationAppliedHistory_Actor FOREIGN KEY(ActorUserId)
            REFERENCES iam.Users(UserId)
    );

    CREATE INDEX IX_ConfigurationChangeRequests_StatusCreated
        ON cfg.ConfigurationChangeRequests(StatusCode,CreatedAtUtc DESC,RequestId DESC);
    CREATE INDEX IX_ConfigurationAppliedHistory_Occurred
        ON cfg.ConfigurationAppliedHistory(OccurredAtUtc DESC,HistoryId DESC);

    EXEC(N'CREATE TRIGGER cfg.trg_ConfigurationChangeRequests_Immutable
    ON cfg.ConfigurationChangeRequests AFTER UPDATE,DELETE
    AS
    BEGIN
        SET NOCOUNT ON;
        IF EXISTS(SELECT 1 FROM deleted d LEFT JOIN inserted i ON i.RequestId=d.RequestId
                  WHERE i.RequestId IS NULL)
            THROW 53506, ''Configuration requests cannot be deleted.'', 1;
        IF EXISTS
        (
            SELECT 1 FROM deleted d JOIN inserted i ON i.RequestId=d.RequestId
            WHERE i.ConfigurationKey COLLATE Latin1_General_100_BIN2<>d.ConfigurationKey COLLATE Latin1_General_100_BIN2
               OR DATALENGTH(i.ConfigurationKey)<>DATALENGTH(d.ConfigurationKey)
               OR i.ExpectedVersionNumber<>d.ExpectedVersionNumber
               OR i.ExpectedTargetRowVersion<>d.ExpectedTargetRowVersion
               OR i.ExpectedPolicyRowVersion<>d.ExpectedPolicyRowVersion
               OR i.RequesterUserId<>d.RequesterUserId
               OR i.CreatedAtUtc<>d.CreatedAtUtc
               OR ISNULL(CONVERT(VARCHAR(20),i.ApproverUserId),'''')<>
                  ISNULL(CONVERT(VARCHAR(20),d.ApproverUserId),'''')
                  AND NOT(d.StatusCode=''SUBMITTED'' AND i.StatusCode IN(''APPROVED'',''REJECTED''))
               OR ISNULL(CONVERT(VARCHAR(20),i.AppliedByUserId),'''')<>
                  ISNULL(CONVERT(VARCHAR(20),d.AppliedByUserId),'''')
                  AND NOT(d.StatusCode=''APPROVED'' AND i.StatusCode=''APPLIED'')
               OR ISNULL(i.UpdatedAtUtc,CONVERT(DATETIME2(3),''19000101''))<>
                  ISNULL(d.UpdatedAtUtc,CONVERT(DATETIME2(3),''19000101''))
                  AND NOT
                  (
                    (d.StatusCode=''DRAFT'' AND i.StatusCode=''DRAFT'')
                    OR (d.StatusCode=''DRAFT'' AND i.StatusCode IN(''SUBMITTED'',''CANCELED''))
                    OR (d.StatusCode=''SUBMITTED'' AND i.StatusCode IN(''APPROVED'',''REJECTED'',''CANCELED''))
                    OR (d.StatusCode=''APPROVED'' AND i.StatusCode IN(''APPLIED'',''CANCELED''))
                  )
               OR (ISNULL(i.SubmittedAtUtc,CONVERT(DATETIME2(3),''19000101''))<>
                   ISNULL(d.SubmittedAtUtc,CONVERT(DATETIME2(3),''19000101''))
                   AND NOT(d.StatusCode=''DRAFT'' AND i.StatusCode=''SUBMITTED''))
               OR (ISNULL(i.DecidedAtUtc,CONVERT(DATETIME2(3),''19000101''))<>
                   ISNULL(d.DecidedAtUtc,CONVERT(DATETIME2(3),''19000101''))
                   AND NOT(d.StatusCode=''SUBMITTED'' AND i.StatusCode IN(''APPROVED'',''REJECTED'')))
               OR (ISNULL(i.AppliedAtUtc,CONVERT(DATETIME2(3),''19000101''))<>
                   ISNULL(d.AppliedAtUtc,CONVERT(DATETIME2(3),''19000101''))
                   AND NOT(d.StatusCode=''APPROVED'' AND i.StatusCode=''APPLIED''))
               OR ((d.StatusCode<>''DRAFT'' OR i.StatusCode<>''DRAFT'')
                  AND (i.ProposedInteger<>d.ProposedInteger OR i.ReasonCode<>d.ReasonCode))
               OR (i.RequesterUserId<>d.RequesterUserId OR i.RequestId<>d.RequestId)
               OR NOT
                  ((d.StatusCode=''DRAFT'' AND i.StatusCode IN(''DRAFT'',''SUBMITTED'',''CANCELED''))
                   OR (d.StatusCode=''SUBMITTED'' AND i.StatusCode IN(''SUBMITTED'',''APPROVED'',''REJECTED'',''CANCELED''))
                   OR (d.StatusCode=''APPROVED'' AND i.StatusCode IN(''APPROVED'',''APPLIED'',''CANCELED''))
                   OR (d.StatusCode=i.StatusCode AND d.StatusCode IN(''REJECTED'',''CANCELED'',''APPLIED'')))
        )
            THROW 53507, ''Configuration request content is immutable after submission or the state transition is invalid.'', 1;
    END;');

    EXEC(N'CREATE TRIGGER cfg.trg_ConfigurationChangeDecisions_AppendOnly
    ON cfg.ConfigurationChangeDecisions INSTEAD OF UPDATE,DELETE
    AS
    BEGIN
        SET NOCOUNT ON;
        THROW 53508, ''Configuration approval decisions are append-only.'', 1;
    END;');

    EXEC(N'CREATE TRIGGER cfg.trg_ConfigurationAppliedHistory_AppendOnly
    ON cfg.ConfigurationAppliedHistory INSTEAD OF UPDATE,DELETE
    AS
    BEGIN
        SET NOCOUNT ON;
        THROW 53509, ''Applied configuration history is append-only.'', 1;
    END;');

    DECLARE @Policy TABLE
    (
        ConfigurationKey VARCHAR(150) PRIMARY KEY,
        Category VARCHAR(80),
        ValueType VARCHAR(20),
        StorageType VARCHAR(30),
        RequiresApproval BIT,
        MinimumInteger INT NULL,
        MaximumInteger INT NULL
    );
    INSERT @Policy VALUES
      ('auth.access_token_minutes','Authentication','INTEGER','PLAIN',1,5,60),
      ('auth.refresh_token_days','Authentication','INTEGER','PLAIN',1,1,30),
      ('auth.email_verification_hours','Authentication','INTEGER','PLAIN',1,1,24),
      ('security.max_login_attempts','Security','INTEGER','PLAIN',1,3,10),
      ('security.password.min_length','Security','INTEGER','PLAIN',1,12,128),
      ('security.auth_requests_per_minute','Security','INTEGER','PLAIN',1,1,120),
      ('registration.personal.enabled','Registration','BOOLEAN','PLAIN',1,NULL,NULL),
      ('registration.organization.enabled','Registration','BOOLEAN','PLAIN',1,NULL,NULL),
      ('registration.legal_consent_enforcement','Registration','BOOLEAN','PLAIN',1,NULL,NULL),
      ('notification.email_verification_templates.enabled','Notifications','BOOLEAN','PLAIN',1,NULL,NULL),
      ('notification.email_verification_delivery_audit.enabled','Notifications','BOOLEAN','PLAIN',1,NULL,NULL),
      ('database.command_timeout_seconds','Database','INTEGER','PLAIN',1,1,120);

    INSERT cfg.ConfigurationManagementPolicies
        (ConfigurationKey,Category,ValueType,StorageType,RequiresApproval,RequiresRestart,
         MinimumInteger,MaximumInteger,IsManageable,ManagementStatus)
    SELECT ConfigurationKey,Category,ValueType,StorageType,RequiresApproval,1,
           MinimumInteger,MaximumInteger,0,'HOLD'
    FROM @Policy;

    INSERT aud.AuditEvents
        (ActorService,AuditActionTypeId,AuditResultTypeId,TargetType,TargetId,
         ChangeSummaryJson,RequestId,CorrelationId)
    SELECT CONCAT(N'KLOP.CONFIG.V1.12 DBA: ',SUSER_SNAME()),actionType.AuditActionTypeId,
           resultType.AuditResultTypeId,N'CONFIGURATION_POLICY_CATALOG',N'v1.12',
           (SELECT COUNT(*) AS ExplicitSafeCatalogRows,N'HOLD' AS ManagementStatus,
                   N'NO_ROLE_MAPPINGS' AS RoleMappings FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),
           CONVERT(VARCHAR(100),@ApprovalTicket),NEWID()
    FROM mst.AuditActionTypes actionType CROSS JOIN mst.AuditResultTypes resultType
    WHERE actionType.Code='CREATE' AND actionType.IsActive=1
      AND resultType.Code='SUCCESS' AND resultType.IsActive=1;
    IF @@ROWCOUNT<>1 THROW 53505, 'Configuration catalog seed audit metadata is unavailable.', 1;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO
