:on error exit
:setvar KLOP_ENVIRONMENT "Development"
:setvar KLOP_EXPECTED_DATABASE "KlopPlatformDB"
:setvar KLOP_APPROVAL_TICKET "UNSET"
:setvar KLOP_APPLY_CHANGES "NO"

-- Stored-procedure-only boundary for the proposed v1.12 safe catalog and change lifecycle.
-- Default execution refuses. No direct table grants or configuration values are exposed.
SET NOCOUNT ON;
SET XACT_ABORT ON;
DECLARE @ApplyChanges NVARCHAR(20)=N'$(KLOP_APPLY_CHANGES)';
DECLARE @ApprovalTicket NVARCHAR(200)=N'$(KLOP_APPROVAL_TICKET)';
IF @ApplyChanges<>N'APPROVED' OR @ApprovalTicket IN(N'',N'UNSET')
    THROW 53510, 'DRY RUN - explicit owner approval and a change ticket are required.', 1;
IF N'$(KLOP_ENVIRONMENT)'<>N'Development' OR @@SERVERNAME<>N'DEV-PC\SQLEXPRESS'
    THROW 53511, 'Refused: this template is restricted to the reviewed Development environment.', 1;
IF N'$(KLOP_EXPECTED_DATABASE)'<>N'KlopPlatformDB' OR DB_NAME()<>N'$(KLOP_EXPECTED_DATABASE)'
    THROW 53512, 'Refused: target database does not match the reviewed Development database.', 1;
IF OBJECT_ID(N'cfg.ConfigurationManagementPolicies',N'U') IS NULL
   OR OBJECT_ID(N'cfg.ConfigurationChangeRequests',N'U') IS NULL
   OR OBJECT_ID(N'cfg.ConfigurationChangeDecisions',N'U') IS NULL
   OR OBJECT_ID(N'cfg.ConfigurationAppliedHistory',N'U') IS NULL
   OR OBJECT_ID(N'cfg.SystemConfigurations',N'U') IS NULL
   OR OBJECT_ID(N'aud.AuditEvents',N'U') IS NULL
   OR OBJECT_ID(N'iam.usp_ValidateSessionAccess',N'P') IS NULL
   OR OBJECT_ID(N'iam.usp_ValidatePlatformPermission',N'P') IS NULL
    THROW 53513, 'Apply the reviewed v1.12 schema and v1.10/v1.11 authorization prerequisites first.', 1;
GO

CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_ListCatalog
    @ActorUserId BIGINT,@PublicSessionId UNIQUEIDENTIFIER,
    @Category VARCHAR(80)=NULL,@PageNumber INT=1,@PageSize INT=25
AS
BEGIN
    SET NOCOUNT ON;
    EXEC iam.usp_ValidatePlatformPermission @ActorUserId,@PublicSessionId,'platform.configurations.read';
    IF @PageNumber NOT BETWEEN 1 AND 100000 OR @PageSize NOT BETWEEN 1 AND 100
        THROW 53593, 'The configuration catalog page is invalid.', 1;
    IF LEN(ISNULL(@Category,''))>80
        THROW 53593, 'The configuration catalog filter is invalid.', 1;

    DECLARE @ApprovedCatalog TABLE
    (
        ConfigurationKey VARCHAR(150) NOT NULL,
        Category VARCHAR(80) NOT NULL,
        ValueType VARCHAR(20) NOT NULL,
        StorageType VARCHAR(30) NOT NULL,
        MinimumInteger INT NULL,
        MaximumInteger INT NULL
    );
    INSERT @ApprovedCatalog VALUES
      ('auth.access_token_minutes','Authentication','INTEGER','PLAIN',5,60),
      ('auth.refresh_token_days','Authentication','INTEGER','PLAIN',1,30),
      ('auth.email_verification_hours','Authentication','INTEGER','PLAIN',1,24),
      ('security.max_login_attempts','Security','INTEGER','PLAIN',3,10),
      ('security.password.min_length','Security','INTEGER','PLAIN',12,128),
      ('security.auth_requests_per_minute','Security','INTEGER','PLAIN',1,120),
      ('registration.personal.enabled','Registration','BOOLEAN','PLAIN',NULL,NULL),
      ('registration.organization.enabled','Registration','BOOLEAN','PLAIN',NULL,NULL),
      ('registration.legal_consent_enforcement','Registration','BOOLEAN','PLAIN',NULL,NULL),
      ('notification.email_verification_templates.enabled','Notifications','BOOLEAN','PLAIN',NULL,NULL),
      ('notification.email_verification_delivery_audit.enabled','Notifications','BOOLEAN','PLAIN',NULL,NULL),
      ('database.command_timeout_seconds','Database','INTEGER','PLAIN',1,120);

    DECLARE @Catalog TABLE
    (
        ConfigurationKey VARCHAR(150) NOT NULL,
        Category VARCHAR(80) NOT NULL,
        ValueType VARCHAR(20) NOT NULL,
        StorageType VARCHAR(30) NOT NULL,
        Readiness VARCHAR(20) NOT NULL,
        ManagementStatus VARCHAR(20) NOT NULL,
        IsEditable BIT NOT NULL,
        RequiresApproval BIT NOT NULL,
        RequiresRestart BIT NOT NULL,
        VersionNumber INT NULL,
        ConcurrencyVersion BINARY(8) NULL,
        CreatedAtUtc DATETIME2(3) NULL,
        UpdatedAtUtc DATETIME2(3) NULL,
        Minimum DECIMAL(18,4) NULL,
        Maximum DECIMAL(18,4) NULL
    );

    INSERT @Catalog
    SELECT approved.ConfigurationKey,approved.Category,approved.ValueType,approved.StorageType,
        CASE
          WHEN policy.ConfigurationKey IS NULL THEN 'INVALID'
          WHEN policy.Category IS NULL OR policy.ValueType IS NULL OR policy.StorageType IS NULL
            OR policy.RequiresApproval IS NULL OR policy.RequiresRestart IS NULL
            OR policy.IsManageable IS NULL OR policy.ManagementStatus IS NULL
            OR policy.Category COLLATE Latin1_General_100_BIN2<>approved.Category COLLATE Latin1_General_100_BIN2
            OR DATALENGTH(policy.Category)<>DATALENGTH(approved.Category)
            OR policy.ValueType COLLATE Latin1_General_100_BIN2<>approved.ValueType COLLATE Latin1_General_100_BIN2
            OR DATALENGTH(policy.ValueType)<>DATALENGTH(approved.ValueType)
            OR policy.StorageType COLLATE Latin1_General_100_BIN2<>approved.StorageType COLLATE Latin1_General_100_BIN2
            OR DATALENGTH(policy.StorageType)<>DATALENGTH(approved.StorageType)
            OR ISNULL(policy.MinimumInteger,-2147483648)<>ISNULL(approved.MinimumInteger,-2147483648)
            OR ISNULL(policy.MaximumInteger,-2147483648)<>ISNULL(approved.MaximumInteger,-2147483648)
            OR (policy.ManagementStatus COLLATE Latin1_General_100_BIN2 NOT IN('HOLD','ACTIVE')
                OR DATALENGTH(policy.ManagementStatus) NOT IN(4,6))
            OR policy.IsManageable NOT IN(0,1)
            THEN 'INVALID'
          WHEN config.ConfigurationId IS NULL THEN 'MISSING'
          WHEN config.IsActive=0 THEN 'INACTIVE'
          WHEN config.Category IS NULL OR config.ValueType IS NULL OR config.StorageType IS NULL
            OR config.IsActive IS NULL OR config.IsEditable IS NULL OR config.IsSensitive IS NULL
            OR config.RequiresApproval IS NULL OR config.RequiresRestart IS NULL
            OR config.Category COLLATE Latin1_General_100_BIN2<>approved.Category COLLATE Latin1_General_100_BIN2
            OR DATALENGTH(config.Category)<>DATALENGTH(approved.Category)
            OR config.ValueType COLLATE Latin1_General_100_BIN2<>approved.ValueType COLLATE Latin1_General_100_BIN2
            OR DATALENGTH(config.ValueType)<>DATALENGTH(approved.ValueType)
            OR config.StorageType COLLATE Latin1_General_100_BIN2<>approved.StorageType COLLATE Latin1_General_100_BIN2
            OR DATALENGTH(config.StorageType)<>DATALENGTH(approved.StorageType)
            OR config.IsSensitive<>0 THEN 'INVALID'
          WHEN NULLIF(LTRIM(RTRIM(config.ConfigurationValue)),N'') IS NULL THEN 'INVALID'
          WHEN approved.ValueType='INTEGER'
               AND (LTRIM(RTRIM(config.ConfigurationValue)) COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9]%'
                    OR TRY_CONVERT(INT,LTRIM(RTRIM(config.ConfigurationValue))) IS NULL
                    OR TRY_CONVERT(INT,LTRIM(RTRIM(config.ConfigurationValue)))<
                       CASE WHEN config.MinNumericValue IS NULL THEN approved.MinimumInteger
                            WHEN config.MinNumericValue>approved.MinimumInteger THEN config.MinNumericValue
                            ELSE approved.MinimumInteger END
                    OR TRY_CONVERT(INT,LTRIM(RTRIM(config.ConfigurationValue)))>
                       CASE WHEN config.MaxNumericValue IS NULL THEN approved.MaximumInteger
                            WHEN config.MaxNumericValue<approved.MaximumInteger THEN config.MaxNumericValue
                            ELSE approved.MaximumInteger END
                    OR config.MinNumericValue>config.MaxNumericValue
                    OR (config.MinNumericValue IS NOT NULL AND config.MaxNumericValue IS NOT NULL
                        AND config.MinNumericValue>config.MaxNumericValue)) THEN 'INVALID'
          WHEN approved.ValueType='BOOLEAN'
               AND (LOWER(LTRIM(RTRIM(config.ConfigurationValue))) NOT IN('true','false')
                    OR config.MinNumericValue IS NOT NULL OR config.MaxNumericValue IS NOT NULL) THEN 'INVALID'
          WHEN approved.ConfigurationKey='database.command_timeout_seconds'
               AND (config.AllowedValuesJson IS NOT NULL OR config.ValidationPattern IS NOT NULL) THEN 'INVALID'
          ELSE 'PRESENT'
        END,
        CASE WHEN policy.ConfigurationKey IS NULL THEN 'MISSING'
             WHEN policy.Category IS NULL OR policy.ValueType IS NULL OR policy.StorageType IS NULL
               OR policy.RequiresApproval IS NULL OR policy.RequiresRestart IS NULL
               OR policy.IsManageable IS NULL OR policy.ManagementStatus IS NULL
               OR policy.Category COLLATE Latin1_General_100_BIN2<>approved.Category COLLATE Latin1_General_100_BIN2
               OR DATALENGTH(policy.Category)<>DATALENGTH(approved.Category)
               OR policy.ValueType COLLATE Latin1_General_100_BIN2<>approved.ValueType COLLATE Latin1_General_100_BIN2
               OR DATALENGTH(policy.ValueType)<>DATALENGTH(approved.ValueType)
               OR policy.StorageType COLLATE Latin1_General_100_BIN2<>approved.StorageType COLLATE Latin1_General_100_BIN2
               OR DATALENGTH(policy.StorageType)<>DATALENGTH(approved.StorageType)
               OR ISNULL(policy.MinimumInteger,-2147483648)<>ISNULL(approved.MinimumInteger,-2147483648)
               OR ISNULL(policy.MaximumInteger,-2147483648)<>ISNULL(approved.MaximumInteger,-2147483648)
               OR policy.ManagementStatus COLLATE Latin1_General_100_BIN2 NOT IN('HOLD','ACTIVE')
               OR DATALENGTH(policy.ManagementStatus) NOT IN(4,6)
               OR policy.IsManageable NOT IN(0,1)
             THEN 'INVALID' ELSE policy.ManagementStatus END,
        CONVERT(BIT,CASE WHEN policy.IsManageable=1 AND policy.ManagementStatus='ACTIVE'
                          AND policy.Category COLLATE Latin1_General_100_BIN2=approved.Category COLLATE Latin1_General_100_BIN2
                          AND DATALENGTH(policy.Category)=DATALENGTH(approved.Category)
                          AND policy.ValueType COLLATE Latin1_General_100_BIN2=approved.ValueType COLLATE Latin1_General_100_BIN2
                          AND DATALENGTH(policy.ValueType)=DATALENGTH(approved.ValueType)
                          AND policy.StorageType COLLATE Latin1_General_100_BIN2=approved.StorageType COLLATE Latin1_General_100_BIN2
                          AND DATALENGTH(policy.StorageType)=DATALENGTH(approved.StorageType)
                          AND policy.MinimumInteger=approved.MinimumInteger
                          AND policy.MaximumInteger=approved.MaximumInteger
                          AND config.IsActive=1 AND config.IsEditable=1 AND config.IsSensitive=0
                          AND config.StorageType COLLATE Latin1_General_100_BIN2='PLAIN'
                          AND DATALENGTH(config.StorageType)=5
                          AND config.Category COLLATE Latin1_General_100_BIN2='Database'
                          AND DATALENGTH(config.Category)=8
                          AND config.ValueType COLLATE Latin1_General_100_BIN2='INTEGER'
                          AND DATALENGTH(config.ValueType)=7 AND config.RequiresApproval=1
                          AND config.RequiresRestart=1
                          AND policy.ValueType COLLATE Latin1_General_100_BIN2='INTEGER'
                          AND DATALENGTH(policy.ValueType)=7
                          AND config.AllowedValuesJson IS NULL AND config.ValidationPattern IS NULL
                          AND NULLIF(LTRIM(RTRIM(config.ConfigurationValue)),N'') IS NOT NULL
                          AND policy.ConfigurationKey='database.command_timeout_seconds'
                         THEN 1 ELSE 0 END),
        CASE WHEN config.ConfigurationId IS NULL THEN CONVERT(BIT,1) ELSE config.RequiresApproval END,
        CASE WHEN config.ConfigurationId IS NULL THEN CONVERT(BIT,1) ELSE config.RequiresRestart END,
        config.VersionNumber,config.RowVersion,config.CreatedAtUtc,config.UpdatedAtUtc,
        CASE WHEN approved.MinimumInteger IS NULL THEN config.MinNumericValue
             WHEN config.MinNumericValue IS NULL THEN approved.MinimumInteger
             WHEN config.MinNumericValue>approved.MinimumInteger THEN config.MinNumericValue
             ELSE approved.MinimumInteger END,
        CASE WHEN approved.MaximumInteger IS NULL THEN config.MaxNumericValue
             WHEN config.MaxNumericValue IS NULL THEN approved.MaximumInteger
             WHEN config.MaxNumericValue<approved.MaximumInteger THEN config.MaxNumericValue
             ELSE approved.MaximumInteger END
    FROM @ApprovedCatalog approved
    LEFT JOIN cfg.ConfigurationManagementPolicies policy
      ON policy.ConfigurationKey COLLATE Latin1_General_100_BIN2=approved.ConfigurationKey COLLATE Latin1_General_100_BIN2
     AND DATALENGTH(policy.ConfigurationKey)=DATALENGTH(approved.ConfigurationKey)
    LEFT JOIN cfg.SystemConfigurations config
      ON config.ConfigurationKey COLLATE Latin1_General_100_BIN2=approved.ConfigurationKey COLLATE Latin1_General_100_BIN2
     AND DATALENGTH(config.ConfigurationKey)=DATALENGTH(approved.ConfigurationKey)
    WHERE (@Category IS NULL OR approved.Category=@Category);
    UPDATE @Catalog SET IsEditable=0
    WHERE Readiness<>'PRESENT' OR ManagementStatus<>'ACTIVE';

    DECLARE @ManualRuntimeExpected TABLE
    (
        ConfigurationKey VARCHAR(150) NOT NULL PRIMARY KEY,
        ValueType VARCHAR(20) NOT NULL,
        StorageType VARCHAR(30) NOT NULL,
        IsRequired BIT NOT NULL,
        RequiredWhenSmtpUsernamePresent BIT NOT NULL
    );
    INSERT @ManualRuntimeExpected VALUES
      ('auth.jwt.issuer','STRING','PLAIN',1,0),
      ('auth.jwt.audience','STRING','PLAIN',1,0),
      ('web.allowed_origin','STRING','PLAIN',1,0),
      ('smtp.host','STRING','PLAIN',1,0),
      ('smtp.port','INTEGER','PLAIN',1,0),
      ('smtp.from','STRING','PLAIN',1,0),
      ('smtp.require_tls','BOOLEAN','PLAIN',1,0),
      ('smtp.username','STRING','PLAIN',0,0),
      ('smtp.password_ref','STRING','KEYVAULT_REFERENCE',0,1),
      ('auth.signing_key_ref','STRING','KEYVAULT_REFERENCE',0,0);
    DECLARE @ManualRuntimeReadiness TABLE(StatusCode VARCHAR(20) NOT NULL);
    INSERT @ManualRuntimeReadiness
    SELECT CASE
        WHEN config.ConfigurationId IS NULL
             AND (expected.IsRequired=1 OR expected.RequiredWhenSmtpUsernamePresent=1
                  AND EXISTS
                     (SELECT 1 FROM cfg.SystemConfigurations username
                      WHERE username.ConfigurationKey COLLATE Latin1_General_100_BIN2='smtp.username'
                        AND DATALENGTH(username.ConfigurationKey)=DATALENGTH('smtp.username')
                        AND username.IsActive=1
                        AND NULLIF(LTRIM(RTRIM(username.ConfigurationValue)),N'') IS NOT NULL))
            THEN 'MISSING'
        WHEN config.ConfigurationId IS NULL THEN 'OPTIONAL_ABSENT'
        WHEN config.IsActive=0 THEN 'INACTIVE'
        WHEN NULLIF(LTRIM(RTRIM(config.ConfigurationValue)),N'') IS NULL
             AND expected.IsRequired=0
             AND NOT(expected.RequiredWhenSmtpUsernamePresent=1 AND EXISTS
                 (SELECT 1 FROM cfg.SystemConfigurations username
                  WHERE username.ConfigurationKey COLLATE Latin1_General_100_BIN2='smtp.username'
                    AND DATALENGTH(username.ConfigurationKey)=DATALENGTH('smtp.username')
                    AND username.IsActive=1
                    AND NULLIF(LTRIM(RTRIM(username.ConfigurationValue)),N'') IS NOT NULL))
            THEN 'OPTIONAL_ABSENT'
        WHEN config.ValueType COLLATE Latin1_General_100_BIN2<>expected.ValueType COLLATE Latin1_General_100_BIN2
          OR DATALENGTH(config.ValueType)<>DATALENGTH(expected.ValueType)
          OR config.StorageType COLLATE Latin1_General_100_BIN2<>expected.StorageType COLLATE Latin1_General_100_BIN2
          OR DATALENGTH(config.StorageType)<>DATALENGTH(expected.StorageType)
          OR NULLIF(LTRIM(RTRIM(config.ConfigurationValue)),N'') IS NULL
          OR expected.ValueType='INTEGER'
             AND (LTRIM(RTRIM(config.ConfigurationValue)) COLLATE Latin1_General_100_BIN2 LIKE '%[^0-9]%'
                  OR TRY_CONVERT(INT,LTRIM(RTRIM(config.ConfigurationValue))) IS NULL
                  OR TRY_CONVERT(INT,LTRIM(RTRIM(config.ConfigurationValue))) NOT BETWEEN 1 AND 65535)
          OR expected.ValueType='BOOLEAN'
             AND LOWER(LTRIM(RTRIM(config.ConfigurationValue))) NOT IN('true','false')
            THEN 'INVALID'
        ELSE 'PRESENT'
    END
    FROM @ManualRuntimeExpected expected
    LEFT JOIN cfg.SystemConfigurations config
      ON config.ConfigurationKey COLLATE Latin1_General_100_BIN2=expected.ConfigurationKey COLLATE Latin1_General_100_BIN2
     AND DATALENGTH(config.ConfigurationKey)=DATALENGTH(expected.ConfigurationKey);

    SELECT (SELECT COUNT_BIG(*) FROM @Catalog) AS TotalCount,
           (SELECT COUNT_BIG(*) FROM cfg.SystemConfigurations config
             WHERE NOT EXISTS
                 (SELECT 1 FROM @ApprovedCatalog approved
                  WHERE approved.ConfigurationKey COLLATE Latin1_General_100_BIN2=config.ConfigurationKey COLLATE Latin1_General_100_BIN2
                    AND DATALENGTH(approved.ConfigurationKey)=DATALENGTH(config.ConfigurationKey))) AS UnclassifiedCount,
           (SELECT COUNT_BIG(*) FROM @ManualRuntimeReadiness WHERE StatusCode='PRESENT') AS ManualSettingsMetadataPresentCount,
           (SELECT COUNT_BIG(*) FROM @ManualRuntimeReadiness WHERE StatusCode='MISSING') AS ManualSettingsMissingCount,
           (SELECT COUNT_BIG(*) FROM @ManualRuntimeReadiness WHERE StatusCode='INACTIVE') AS ManualSettingsInactiveCount,
           (SELECT COUNT_BIG(*) FROM @ManualRuntimeReadiness WHERE StatusCode='INVALID') AS ManualSettingsInvalidCount,
           (SELECT COUNT_BIG(*) FROM @ManualRuntimeReadiness WHERE StatusCode='OPTIONAL_ABSENT') AS ManualSettingsOptionalAbsentCount;
    SELECT ConfigurationKey,Category,ValueType,StorageType,Readiness,ManagementStatus,IsEditable,
           RequiresApproval,RequiresRestart,VersionNumber,ConcurrencyVersion,CreatedAtUtc,UpdatedAtUtc,Minimum,Maximum
    FROM @Catalog
    ORDER BY Category,ConfigurationKey
    OFFSET (@PageNumber-1)*@PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_ListRequests
    @ActorUserId BIGINT,@PublicSessionId UNIQUEIDENTIFIER,
    @Status VARCHAR(20)='ALL',@PageNumber INT=1,@PageSize INT=25
AS
BEGIN
    SET NOCOUNT ON;
    EXEC iam.usp_ValidatePlatformPermission @ActorUserId,@PublicSessionId,'platform.configurations.read';
    IF @Status='SUBMITTED'
        EXEC iam.usp_ValidatePlatformPermission @ActorUserId,@PublicSessionId,'platform.configurations.approve';
    IF @PageNumber NOT BETWEEN 1 AND 100000 OR @PageSize NOT BETWEEN 1 AND 100
       OR @Status NOT IN('ALL','DRAFT','SUBMITTED','APPROVED','REJECTED','CANCELED','APPLIED')
        THROW 53593, 'The configuration request page is invalid.', 1;
    DECLARE @SafeRequests TABLE
    (
        RequestId UNIQUEIDENTIFIER NOT NULL,
        ConfigurationKey VARCHAR(150) NOT NULL,
        Status VARCHAR(20) NOT NULL,
        ProposedInteger INT NOT NULL,
        ExpectedVersionNumber INT NOT NULL,
        ReasonCode VARCHAR(40) NOT NULL,
        CreatedAtUtc DATETIME2(3) NOT NULL,
        UpdatedAtUtc DATETIME2(3) NULL,
        RequestConcurrencyVersion BINARY(8) NOT NULL,
        CanEdit BIT NOT NULL,
        CanSubmit BIT NOT NULL,
        CanCancel BIT NOT NULL,
        CanApprove BIT NOT NULL,
        CanReject BIT NOT NULL,
        CanApply BIT NOT NULL
    );
    INSERT @SafeRequests
    SELECT request.RequestId,'database.command_timeout_seconds',request.StatusCode,
           request.ProposedInteger,request.ExpectedVersionNumber,request.ReasonCode,
           request.CreatedAtUtc,request.UpdatedAtUtc,request.RowVersion,
           CONVERT(BIT,CASE WHEN request.StatusCode='DRAFT' AND request.RequesterUserId=@ActorUserId
                 AND currentPolicy.IsManageable=1 AND currentPolicy.ManagementStatus='ACTIVE'
                 AND currentPolicy.RowVersion=request.ExpectedPolicyRowVersion
                 AND target.ConfigurationId IS NOT NULL AND target.IsActive=1 AND target.IsEditable=1
                 AND target.IsSensitive=0
                 AND target.Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(target.Category)=8
                 AND target.ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(target.ValueType)=7
                 AND target.StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(target.StorageType)=5
                 AND target.RequiresApproval=1 AND target.RequiresRestart=1
                 AND target.AllowedValuesJson IS NULL AND target.ValidationPattern IS NULL
                 AND target.VersionNumber=request.ExpectedVersionNumber
                 AND target.RowVersion=request.ExpectedTargetRowVersion
                 AND NULLIF(LTRIM(RTRIM(target.ConfigurationValue)),N'') IS NOT NULL
                 AND LTRIM(RTRIM(target.ConfigurationValue)) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
                 AND TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))) BETWEEN 1 AND 120
                 AND (target.MinNumericValue IS NULL OR target.MinNumericValue<=TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))))
                 AND (target.MaxNumericValue IS NULL OR target.MaxNumericValue>=TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))))
                 AND (target.MinNumericValue IS NULL OR target.MaxNumericValue IS NULL
                      OR target.MinNumericValue<=target.MaxNumericValue)
                 AND request.ProposedInteger BETWEEN ISNULL(target.MinNumericValue,1)
                     AND ISNULL(target.MaxNumericValue,120) THEN 1 ELSE 0 END),
           CONVERT(BIT,CASE WHEN request.StatusCode='DRAFT' AND request.RequesterUserId=@ActorUserId
                 AND currentPolicy.IsManageable=1 AND currentPolicy.ManagementStatus='ACTIVE'
                 AND currentPolicy.RowVersion=request.ExpectedPolicyRowVersion
                 AND target.ConfigurationId IS NOT NULL AND target.IsActive=1 AND target.IsEditable=1
                 AND target.IsSensitive=0
                 AND target.Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(target.Category)=8
                 AND target.ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(target.ValueType)=7
                 AND target.StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(target.StorageType)=5
                 AND target.RequiresApproval=1 AND target.RequiresRestart=1
                 AND target.AllowedValuesJson IS NULL AND target.ValidationPattern IS NULL
                 AND target.VersionNumber=request.ExpectedVersionNumber
                 AND target.RowVersion=request.ExpectedTargetRowVersion
                 AND NULLIF(LTRIM(RTRIM(target.ConfigurationValue)),N'') IS NOT NULL
                 AND LTRIM(RTRIM(target.ConfigurationValue)) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
                 AND TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))) BETWEEN 1 AND 120
                 AND (target.MinNumericValue IS NULL OR target.MinNumericValue<=TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))))
                 AND (target.MaxNumericValue IS NULL OR target.MaxNumericValue>=TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))))
                 AND (target.MinNumericValue IS NULL OR target.MaxNumericValue IS NULL
                      OR target.MinNumericValue<=target.MaxNumericValue)
                 AND request.ProposedInteger BETWEEN ISNULL(target.MinNumericValue,1)
                     AND ISNULL(target.MaxNumericValue,120) THEN 1 ELSE 0 END),
           CONVERT(BIT,CASE WHEN request.StatusCode IN('DRAFT','SUBMITTED','APPROVED')
                 AND request.RequesterUserId=@ActorUserId
                 AND (request.StatusCode<>'APPROVED'
                      OR EXISTS(SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
                                WHERE decision.RequestId=request.RequestId
                                  AND decision.DecisionCode COLLATE Latin1_General_100_BIN2='APPROVE'
                                  AND DATALENGTH(decision.DecisionCode)=7
                                  AND decision.ActorUserId=request.ApproverUserId)
                          AND NOT EXISTS(SELECT 1 FROM cfg.ConfigurationAppliedHistory applied
                                         WHERE applied.RequestId=request.RequestId))
                 THEN 1 ELSE 0 END),
           CONVERT(BIT,CASE WHEN request.StatusCode='SUBMITTED'
                 AND request.RequesterUserId<>@ActorUserId
                 AND currentPolicy.IsManageable=1 AND currentPolicy.ManagementStatus='ACTIVE'
                 AND currentPolicy.RowVersion=request.ExpectedPolicyRowVersion
                 AND target.ConfigurationId IS NOT NULL AND target.IsActive=1 AND target.IsEditable=1
                 AND target.IsSensitive=0
                 AND target.Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(target.Category)=8
                 AND target.ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(target.ValueType)=7
                 AND target.StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(target.StorageType)=5
                 AND target.RequiresApproval=1 AND target.RequiresRestart=1
                 AND target.AllowedValuesJson IS NULL AND target.ValidationPattern IS NULL
                 AND target.VersionNumber=request.ExpectedVersionNumber
                 AND target.RowVersion=request.ExpectedTargetRowVersion
                 AND NULLIF(LTRIM(RTRIM(target.ConfigurationValue)),N'') IS NOT NULL
                 AND LTRIM(RTRIM(target.ConfigurationValue)) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
                 AND TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))) BETWEEN 1 AND 120
                 AND (target.MinNumericValue IS NULL OR target.MinNumericValue<=TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))))
                 AND (target.MaxNumericValue IS NULL OR target.MaxNumericValue>=TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))))
                 AND (target.MinNumericValue IS NULL OR target.MaxNumericValue IS NULL
                      OR target.MinNumericValue<=target.MaxNumericValue)
                 AND request.ProposedInteger BETWEEN ISNULL(target.MinNumericValue,1)
                     AND ISNULL(target.MaxNumericValue,120) THEN 1 ELSE 0 END),
           CONVERT(BIT,CASE WHEN request.StatusCode='SUBMITTED'
                 AND request.RequesterUserId<>@ActorUserId
                 AND NOT EXISTS(SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
                                WHERE decision.RequestId=request.RequestId)
                 AND NOT EXISTS(SELECT 1 FROM cfg.ConfigurationAppliedHistory applied
                                WHERE applied.RequestId=request.RequestId)
                 THEN 1 ELSE 0 END),
           CONVERT(BIT,CASE WHEN request.StatusCode='APPROVED'
                 AND request.RequesterUserId<>@ActorUserId
                 AND request.ApproverUserId IS NOT NULL AND request.ApproverUserId<>@ActorUserId
                 AND EXISTS
                 (
                    SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
                    WHERE decision.RequestId=request.RequestId
                      AND decision.DecisionCode='APPROVE'
                      AND decision.ActorUserId=request.ApproverUserId
                 )
                 AND currentPolicy.IsManageable=1 AND currentPolicy.ManagementStatus='ACTIVE'
                 AND currentPolicy.RowVersion=request.ExpectedPolicyRowVersion
                 AND target.ConfigurationId IS NOT NULL AND target.IsActive=1 AND target.IsEditable=1
                 AND target.IsSensitive=0
                 AND target.Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(target.Category)=8
                 AND target.ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(target.ValueType)=7
                 AND target.StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(target.StorageType)=5
                 AND target.RequiresApproval=1 AND target.RequiresRestart=1
                 AND target.AllowedValuesJson IS NULL AND target.ValidationPattern IS NULL
                 AND target.VersionNumber=request.ExpectedVersionNumber
                 AND target.RowVersion=request.ExpectedTargetRowVersion
                 AND NULLIF(LTRIM(RTRIM(target.ConfigurationValue)),N'') IS NOT NULL
                 AND LTRIM(RTRIM(target.ConfigurationValue)) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
                 AND TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))) BETWEEN 1 AND 120
                 AND (target.MinNumericValue IS NULL OR target.MinNumericValue<=TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))))
                 AND (target.MaxNumericValue IS NULL OR target.MaxNumericValue>=TRY_CONVERT(INT,LTRIM(RTRIM(target.ConfigurationValue))))
                 AND (target.MinNumericValue IS NULL OR target.MaxNumericValue IS NULL
                      OR target.MinNumericValue<=target.MaxNumericValue)
                 AND request.ProposedInteger BETWEEN ISNULL(target.MinNumericValue,1)
                     AND ISNULL(target.MaxNumericValue,120)
                 AND NOT EXISTS(SELECT 1 FROM cfg.ConfigurationAppliedHistory applied
                                WHERE applied.RequestId=request.RequestId) THEN 1 ELSE 0 END)
    FROM cfg.ConfigurationChangeRequests request
    JOIN cfg.ConfigurationManagementPolicies currentPolicy
      ON currentPolicy.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
     AND DATALENGTH(currentPolicy.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
    LEFT JOIN cfg.SystemConfigurations target
      ON target.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
     AND DATALENGTH(target.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
    WHERE request.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
      AND DATALENGTH(request.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
      AND request.ProposedInteger BETWEEN 1 AND 120 AND request.ExpectedVersionNumber>0
      AND request.RequesterUserId>0
      AND request.ExpectedTargetRowVersion IS NOT NULL
      AND request.ExpectedPolicyRowVersion IS NOT NULL
      AND request.RowVersion IS NOT NULL
      AND EXISTS(SELECT 1 FROM iam.Users requester WHERE requester.UserId=request.RequesterUserId)
      AND ((request.ReasonCode COLLATE Latin1_General_100_BIN2='ROUTINE_MAINTENANCE' AND DATALENGTH(request.ReasonCode)=19)
           OR (request.ReasonCode COLLATE Latin1_General_100_BIN2='CAPACITY_ADJUSTMENT' AND DATALENGTH(request.ReasonCode)=19)
           OR (request.ReasonCode COLLATE Latin1_General_100_BIN2='INCIDENT_FOLLOWUP' AND DATALENGTH(request.ReasonCode)=17))
      AND request.StatusCode IN('DRAFT','SUBMITTED','APPROVED','REJECTED','CANCELED','APPLIED')
      AND
      (
          (request.StatusCode COLLATE Latin1_General_100_BIN2='DRAFT'
           AND request.SubmittedAtUtc IS NULL AND request.DecidedAtUtc IS NULL
           AND request.AppliedAtUtc IS NULL AND request.ApproverUserId IS NULL
           AND request.AppliedByUserId IS NULL)
          OR (request.StatusCode COLLATE Latin1_General_100_BIN2='SUBMITTED'
              AND request.SubmittedAtUtc IS NOT NULL AND request.DecidedAtUtc IS NULL
              AND request.AppliedAtUtc IS NULL AND request.ApproverUserId IS NULL
              AND request.AppliedByUserId IS NULL)
          OR (request.StatusCode COLLATE Latin1_General_100_BIN2='APPROVED'
              AND request.SubmittedAtUtc IS NOT NULL AND request.DecidedAtUtc IS NOT NULL
              AND request.AppliedAtUtc IS NULL AND request.ApproverUserId IS NOT NULL
              AND request.ApproverUserId<>request.RequesterUserId AND request.AppliedByUserId IS NULL
              AND EXISTS(SELECT 1 FROM iam.Users approver WHERE approver.UserId=request.ApproverUserId)
              AND EXISTS(SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
                         WHERE decision.RequestId=request.RequestId
                           AND decision.DecisionCode COLLATE Latin1_General_100_BIN2='APPROVE'
                           AND DATALENGTH(decision.DecisionCode)=7
                           AND decision.ActorUserId=request.ApproverUserId))
          OR (request.StatusCode COLLATE Latin1_General_100_BIN2='REJECTED'
              AND request.SubmittedAtUtc IS NOT NULL AND request.DecidedAtUtc IS NOT NULL
              AND request.AppliedAtUtc IS NULL AND request.ApproverUserId IS NOT NULL
              AND request.ApproverUserId<>request.RequesterUserId AND request.AppliedByUserId IS NULL
              AND EXISTS(SELECT 1 FROM iam.Users approver WHERE approver.UserId=request.ApproverUserId)
              AND EXISTS(SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
                         WHERE decision.RequestId=request.RequestId
                           AND decision.DecisionCode COLLATE Latin1_General_100_BIN2='REJECT'
                           AND DATALENGTH(decision.DecisionCode)=6
                           AND decision.ActorUserId=request.ApproverUserId))
          OR (request.StatusCode COLLATE Latin1_General_100_BIN2='CANCELED'
              AND request.AppliedAtUtc IS NULL AND request.AppliedByUserId IS NULL
              AND
              (
                  (request.DecidedAtUtc IS NULL AND request.ApproverUserId IS NULL
                   AND NOT EXISTS(SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
                                  WHERE decision.RequestId=request.RequestId))
                  OR (request.SubmittedAtUtc IS NOT NULL AND request.DecidedAtUtc IS NOT NULL
                      AND request.ApproverUserId IS NOT NULL
                      AND request.ApproverUserId<>request.RequesterUserId
                      AND EXISTS(SELECT 1 FROM iam.Users approver WHERE approver.UserId=request.ApproverUserId)
                      AND EXISTS(SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
                                 WHERE decision.RequestId=request.RequestId
                                   AND decision.DecisionCode COLLATE Latin1_General_100_BIN2='APPROVE'
                                   AND DATALENGTH(decision.DecisionCode)=7
                                   AND decision.ActorUserId=request.ApproverUserId)
                      AND NOT EXISTS(SELECT 1 FROM cfg.ConfigurationAppliedHistory applied
                                     WHERE applied.RequestId=request.RequestId))
              ))
          OR (request.StatusCode COLLATE Latin1_General_100_BIN2='APPLIED'
              AND request.SubmittedAtUtc IS NOT NULL AND request.DecidedAtUtc IS NOT NULL
              AND request.AppliedAtUtc IS NOT NULL AND request.ApproverUserId IS NOT NULL
              AND request.AppliedByUserId IS NOT NULL
              AND request.RequesterUserId<>request.ApproverUserId
              AND request.RequesterUserId<>request.AppliedByUserId
              AND request.ApproverUserId<>request.AppliedByUserId
              AND EXISTS(SELECT 1 FROM iam.Users approver WHERE approver.UserId=request.ApproverUserId)
              AND EXISTS(SELECT 1 FROM iam.Users applier WHERE applier.UserId=request.AppliedByUserId)
              AND EXISTS(SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
                         WHERE decision.RequestId=request.RequestId
                           AND decision.DecisionCode COLLATE Latin1_General_100_BIN2='APPROVE'
                           AND DATALENGTH(decision.DecisionCode)=7
                           AND decision.ActorUserId=request.ApproverUserId)
              AND EXISTS(SELECT 1 FROM cfg.ConfigurationAppliedHistory applied
                         WHERE applied.RequestId=request.RequestId
                           AND applied.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
                           AND DATALENGTH(applied.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
                           AND applied.VersionNumber=request.ExpectedVersionNumber+1
                           AND applied.AppliedInteger=request.ProposedInteger
                           AND applied.ReasonCode COLLATE Latin1_General_100_BIN2=request.ReasonCode COLLATE Latin1_General_100_BIN2
                           AND DATALENGTH(applied.ReasonCode)=DATALENGTH(request.ReasonCode)
                           AND applied.ActorUserId=request.AppliedByUserId))
      )
      AND currentPolicy.Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(currentPolicy.Category)=8
      AND currentPolicy.ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(currentPolicy.ValueType)=7
      AND currentPolicy.StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(currentPolicy.StorageType)=5
      AND currentPolicy.RequiresApproval=1
      AND currentPolicy.RequiresRestart=1 AND currentPolicy.MinimumInteger=1
      AND currentPolicy.MaximumInteger=120
      AND ((currentPolicy.ManagementStatus COLLATE Latin1_General_100_BIN2='HOLD'
            AND DATALENGTH(currentPolicy.ManagementStatus)=4)
           OR (currentPolicy.ManagementStatus COLLATE Latin1_General_100_BIN2='ACTIVE'
               AND DATALENGTH(currentPolicy.ManagementStatus)=6))
      AND (currentPolicy.IsManageable=0 OR currentPolicy.ManagementStatus='ACTIVE')
      AND (@Status='ALL' OR request.StatusCode=@Status)
      AND NOT EXISTS
      (
          SELECT 1 FROM cfg.SystemConfigurations unsafeTarget
          WHERE unsafeTarget.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
            AND DATALENGTH(unsafeTarget.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
            AND (unsafeTarget.IsSensitive IS NULL OR unsafeTarget.IsSensitive<>0
                 OR unsafeTarget.Category IS NULL
                 OR unsafeTarget.Category COLLATE Latin1_General_100_BIN2<>'Database'
                 OR DATALENGTH(unsafeTarget.Category)<>8
                 OR unsafeTarget.ValueType IS NULL
                 OR unsafeTarget.ValueType COLLATE Latin1_General_100_BIN2<>'INTEGER'
                 OR DATALENGTH(unsafeTarget.ValueType)<>7
                 OR unsafeTarget.StorageType IS NULL
                 OR unsafeTarget.StorageType COLLATE Latin1_General_100_BIN2<>'PLAIN'
                 OR DATALENGTH(unsafeTarget.StorageType)<>5
                 OR unsafeTarget.RequiresApproval IS NULL OR unsafeTarget.RequiresApproval<>1
                 OR unsafeTarget.RequiresRestart IS NULL OR unsafeTarget.RequiresRestart<>1)
      );
    SELECT COUNT_BIG(*) AS TotalCount FROM @SafeRequests;
    SELECT RequestId,ConfigurationKey,Status,ProposedInteger,ExpectedVersionNumber,ReasonCode,
           CreatedAtUtc,UpdatedAtUtc,RequestConcurrencyVersion,CanEdit,CanSubmit,CanCancel,CanApprove,CanReject,CanApply
    FROM @SafeRequests
    ORDER BY CreatedAtUtc DESC,RequestId DESC
    OFFSET (@PageNumber-1)*@PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_ListHistory
    @ActorUserId BIGINT,@PublicSessionId UNIQUEIDENTIFIER,@PageNumber INT=1,@PageSize INT=25
AS
BEGIN
    SET NOCOUNT ON;
    EXEC iam.usp_ValidatePlatformPermission @ActorUserId,@PublicSessionId,'platform.configurations.history';
    IF @PageNumber NOT BETWEEN 1 AND 100000 OR @PageSize NOT BETWEEN 1 AND 100
        THROW 53593, 'The configuration history page is invalid.', 1;
    DECLARE @SafeHistory TABLE
    (
        HistoryId BIGINT NOT NULL,
        ConfigurationKey VARCHAR(150) NOT NULL,
        VersionNumber INT NOT NULL,
        ChangeType VARCHAR(20) NOT NULL,
        AppliedInteger INT NULL,
        ReasonCode VARCHAR(40) NOT NULL,
        OccurredAtUtc DATETIME2(3) NOT NULL,
        ActorUserId BIGINT NOT NULL
    );
    INSERT @SafeHistory
    SELECT history.HistoryId,'database.command_timeout_seconds',history.VersionNumber,'APPLIED',
           history.AppliedInteger,history.ReasonCode,history.OccurredAtUtc,history.ActorUserId
    FROM cfg.ConfigurationAppliedHistory history
    JOIN cfg.ConfigurationChangeRequests request ON request.RequestId=history.RequestId
    JOIN cfg.ConfigurationManagementPolicies policy
      ON policy.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
     AND DATALENGTH(policy.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
    WHERE history.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
      AND DATALENGTH(history.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
      AND request.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
      AND DATALENGTH(request.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
      AND request.StatusCode COLLATE Latin1_General_100_BIN2='APPLIED'
      AND DATALENGTH(request.StatusCode)=7 AND request.ProposedInteger=history.AppliedInteger
      AND request.ExpectedVersionNumber+1=history.VersionNumber
      AND request.ReasonCode COLLATE Latin1_General_100_BIN2=history.ReasonCode COLLATE Latin1_General_100_BIN2
      AND DATALENGTH(request.ReasonCode)=DATALENGTH(history.ReasonCode)
      AND request.AppliedByUserId=history.ActorUserId
      AND history.AppliedInteger BETWEEN 1 AND 120 AND history.VersionNumber>1
      AND ((history.ReasonCode COLLATE Latin1_General_100_BIN2='ROUTINE_MAINTENANCE' AND DATALENGTH(history.ReasonCode)=19)
           OR (history.ReasonCode COLLATE Latin1_General_100_BIN2='CAPACITY_ADJUSTMENT' AND DATALENGTH(history.ReasonCode)=19)
           OR (history.ReasonCode COLLATE Latin1_General_100_BIN2='INCIDENT_FOLLOWUP' AND DATALENGTH(history.ReasonCode)=17))
      AND policy.Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(policy.Category)=8
      AND policy.ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(policy.ValueType)=7
      AND policy.StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(policy.StorageType)=5
      AND policy.RequiresApproval=1 AND policy.RequiresRestart=1
      AND policy.MinimumInteger=1 AND policy.MaximumInteger=120
      AND NOT EXISTS
      (
          SELECT 1 FROM cfg.SystemConfigurations unsafeTarget
          WHERE unsafeTarget.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
            AND DATALENGTH(unsafeTarget.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
            AND (unsafeTarget.IsSensitive IS NULL OR unsafeTarget.IsSensitive<>0
                 OR unsafeTarget.Category IS NULL
                 OR unsafeTarget.Category COLLATE Latin1_General_100_BIN2<>'Database'
                 OR DATALENGTH(unsafeTarget.Category)<>8
                 OR unsafeTarget.ValueType IS NULL
                 OR unsafeTarget.ValueType COLLATE Latin1_General_100_BIN2<>'INTEGER'
                 OR DATALENGTH(unsafeTarget.ValueType)<>7
                 OR unsafeTarget.StorageType IS NULL
                 OR unsafeTarget.StorageType COLLATE Latin1_General_100_BIN2<>'PLAIN'
                 OR DATALENGTH(unsafeTarget.StorageType)<>5
                 OR unsafeTarget.RequiresApproval IS NULL OR unsafeTarget.RequiresApproval<>1
                 OR unsafeTarget.RequiresRestart IS NULL OR unsafeTarget.RequiresRestart<>1)
      )
    UNION ALL
    SELECT -decision.DecisionId,'database.command_timeout_seconds',request.ExpectedVersionNumber,
           decision.DecisionCode,NULL,request.ReasonCode,decision.OccurredAtUtc,decision.ActorUserId
    FROM cfg.ConfigurationChangeDecisions decision
    JOIN cfg.ConfigurationChangeRequests request ON request.RequestId=decision.RequestId
    JOIN cfg.ConfigurationManagementPolicies policy
      ON policy.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
     AND DATALENGTH(policy.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
    WHERE request.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
      AND DATALENGTH(request.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
      AND request.ProposedInteger BETWEEN 1 AND 120 AND request.ExpectedVersionNumber>0
      AND ((request.ReasonCode COLLATE Latin1_General_100_BIN2='ROUTINE_MAINTENANCE' AND DATALENGTH(request.ReasonCode)=19)
           OR (request.ReasonCode COLLATE Latin1_General_100_BIN2='CAPACITY_ADJUSTMENT' AND DATALENGTH(request.ReasonCode)=19)
           OR (request.ReasonCode COLLATE Latin1_General_100_BIN2='INCIDENT_FOLLOWUP' AND DATALENGTH(request.ReasonCode)=17))
      AND decision.ActorUserId=request.ApproverUserId
      AND ((decision.DecisionCode COLLATE Latin1_General_100_BIN2='APPROVE'
            AND DATALENGTH(decision.DecisionCode)=7
            AND (request.StatusCode IN('APPROVED','APPLIED')
                 OR request.StatusCode='CANCELED' AND request.ApproverUserId IS NOT NULL))
           OR (decision.DecisionCode='REJECT' AND request.StatusCode='REJECTED'))
      AND policy.Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(policy.Category)=8
      AND policy.ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(policy.ValueType)=7
      AND policy.StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(policy.StorageType)=5
      AND policy.RequiresApproval=1 AND policy.RequiresRestart=1
      AND policy.MinimumInteger=1 AND policy.MaximumInteger=120
      AND NOT EXISTS
      (
          SELECT 1 FROM cfg.SystemConfigurations unsafeTarget
          WHERE unsafeTarget.ConfigurationKey COLLATE Latin1_General_100_BIN2='database.command_timeout_seconds'
            AND DATALENGTH(unsafeTarget.ConfigurationKey)=DATALENGTH('database.command_timeout_seconds')
            AND (unsafeTarget.IsSensitive IS NULL OR unsafeTarget.IsSensitive<>0
                 OR unsafeTarget.Category IS NULL
                 OR unsafeTarget.Category COLLATE Latin1_General_100_BIN2<>'Database'
                 OR DATALENGTH(unsafeTarget.Category)<>8
                 OR unsafeTarget.ValueType IS NULL
                 OR unsafeTarget.ValueType COLLATE Latin1_General_100_BIN2<>'INTEGER'
                 OR DATALENGTH(unsafeTarget.ValueType)<>7
                 OR unsafeTarget.StorageType IS NULL
                 OR unsafeTarget.StorageType COLLATE Latin1_General_100_BIN2<>'PLAIN'
                 OR DATALENGTH(unsafeTarget.StorageType)<>5
                 OR unsafeTarget.RequiresApproval IS NULL OR unsafeTarget.RequiresApproval<>1
                 OR unsafeTarget.RequiresRestart IS NULL OR unsafeTarget.RequiresRestart<>1)
      );
    SELECT COUNT_BIG(*) AS TotalCount FROM @SafeHistory;
    SELECT HistoryId,ConfigurationKey,VersionNumber,ChangeType,AppliedInteger,ReasonCode,OccurredAtUtc,ActorUserId
    FROM @SafeHistory
    ORDER BY OccurredAtUtc DESC,HistoryId DESC
    OFFSET (@PageNumber-1)*@PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
GO

CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_CreateDraft
    @ActorUserId BIGINT,@PublicSessionId UNIQUEIDENTIFIER,@ConfigurationKey VARCHAR(150),
    @ProposedInteger INT,@ExpectedVersionNumber INT,@ExpectedTargetRowVersion BINARY(8),
    @ReasonCode VARCHAR(40),@RequestIdHeader VARCHAR(100),@CorrelationId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    EXEC iam.usp_ValidatePlatformPermission @ActorUserId,@PublicSessionId,'platform.configurations.request.create';
    IF @ActorUserId IS NULL OR @ActorUserId<=0 OR @PublicSessionId IS NULL
       OR @ConfigurationKey IS NULL
       OR @ConfigurationKey COLLATE Latin1_General_100_BIN2<>'database.command_timeout_seconds'
       OR DATALENGTH(@ConfigurationKey)<>DATALENGTH('database.command_timeout_seconds')
       OR @ExpectedVersionNumber IS NULL OR @ExpectedVersionNumber<=0
       OR @ExpectedTargetRowVersion IS NULL OR @ReasonCode IS NULL
       OR NOT ((@ReasonCode COLLATE Latin1_General_100_BIN2='ROUTINE_MAINTENANCE' AND DATALENGTH(@ReasonCode)=19)
           OR (@ReasonCode COLLATE Latin1_General_100_BIN2='CAPACITY_ADJUSTMENT' AND DATALENGTH(@ReasonCode)=19)
           OR (@ReasonCode COLLATE Latin1_General_100_BIN2='INCIDENT_FOLLOWUP' AND DATALENGTH(@ReasonCode)=17))
       OR @ProposedInteger IS NULL OR @RequestIdHeader IS NULL
       OR NULLIF(LTRIM(RTRIM(@RequestIdHeader)),'') IS NULL OR DATALENGTH(@RequestIdHeader)>100
       OR @CorrelationId IS NULL
        THROW 53593, 'The configuration request is invalid.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @PolicyRowVersion BINARY(8),@Minimum INT,@Maximum INT,@Manageable BIT,@PolicyStatus VARCHAR(20);
        DECLARE @TargetVersion INT,@TargetRowVersion BINARY(8),@Editable BIT,@Sensitive BIT,
                @StorageType VARCHAR(30),@ValueType VARCHAR(20),@TargetCategory VARCHAR(80),
                @TargetRequiresApproval BIT,@TargetRequiresRestart BIT,@TargetMinimum DECIMAL(18,4),
                @TargetMaximum DECIMAL(18,4),@HasUnsupportedValidation BIT;
        SELECT @PolicyRowVersion=RowVersion,@Minimum=MinimumInteger,@Maximum=MaximumInteger,
               @Manageable=IsManageable,@PolicyStatus=ManagementStatus
        FROM cfg.ConfigurationManagementPolicies WITH(UPDLOCK,HOLDLOCK)
        WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@ConfigurationKey COLLATE Latin1_General_100_BIN2
          AND DATALENGTH(ConfigurationKey)=DATALENGTH(@ConfigurationKey)
          AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
          AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
          AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
          AND RequiresApproval=1 AND RequiresRestart=1;
        SELECT @TargetVersion=VersionNumber,@TargetRowVersion=RowVersion,@Editable=IsEditable,
               @Sensitive=IsSensitive,@StorageType=StorageType,@ValueType=ValueType,@TargetCategory=Category,
               @TargetRequiresApproval=RequiresApproval,@TargetRequiresRestart=RequiresRestart,
               @TargetMinimum=MinNumericValue,@TargetMaximum=MaxNumericValue,
               @HasUnsupportedValidation=CONVERT(BIT,CASE WHEN AllowedValuesJson IS NOT NULL
                                                         OR ValidationPattern IS NOT NULL THEN 1 ELSE 0 END)
        FROM cfg.SystemConfigurations WITH(UPDLOCK,HOLDLOCK)
        WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@ConfigurationKey COLLATE Latin1_General_100_BIN2
          AND DATALENGTH(ConfigurationKey)=DATALENGTH(@ConfigurationKey) AND IsActive=1;
        IF @PolicyRowVersion IS NULL OR @Manageable IS NULL OR @Manageable<>1
           OR @PolicyStatus IS NULL OR @PolicyStatus COLLATE Latin1_General_100_BIN2<>'ACTIVE'
           OR DATALENGTH(@PolicyStatus)<>6
           OR ISNULL(@Minimum,0)<>1 OR ISNULL(@Maximum,0)<>120
           OR @TargetVersion IS NULL OR @Editable<>1 OR @Sensitive<>0
           OR @StorageType<>'PLAIN' OR @ValueType<>'INTEGER'
           OR @TargetCategory COLLATE Latin1_General_100_BIN2<>'Database'
           OR DATALENGTH(@TargetCategory)<>8 OR @HasUnsupportedValidation<>0
           OR @TargetRequiresApproval<>1 OR @TargetRequiresRestart<>1
           OR EXISTS
              (SELECT 1 FROM cfg.ConfigurationManagementPolicies
               WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@ConfigurationKey COLLATE Latin1_General_100_BIN2
                 AND DATALENGTH(ConfigurationKey)=DATALENGTH(@ConfigurationKey)
                 AND (Category COLLATE Latin1_General_100_BIN2<>'Database' OR DATALENGTH(Category)<>8
                      OR ValueType COLLATE Latin1_General_100_BIN2<>'INTEGER' OR DATALENGTH(ValueType)<>7
                      OR StorageType COLLATE Latin1_General_100_BIN2<>'PLAIN' OR DATALENGTH(StorageType)<>5
                      OR RequiresApproval<>1 OR RequiresRestart<>1))
            OR EXISTS
              (SELECT 1 FROM cfg.SystemConfigurations
               WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@ConfigurationKey COLLATE Latin1_General_100_BIN2
                 AND DATALENGTH(ConfigurationKey)=DATALENGTH(@ConfigurationKey)
                 AND (Category COLLATE Latin1_General_100_BIN2<>'Database' OR DATALENGTH(Category)<>8
                      OR ValueType COLLATE Latin1_General_100_BIN2<>'INTEGER' OR DATALENGTH(ValueType)<>7
                      OR StorageType COLLATE Latin1_General_100_BIN2<>'PLAIN' OR DATALENGTH(StorageType)<>5
                      OR IsSensitive<>0))
            THROW 53592, 'This configuration key is held or unavailable for management.', 1;
        IF EXISTS(SELECT 1 FROM cfg.SystemConfigurations
                  WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@ConfigurationKey COLLATE Latin1_General_100_BIN2
                    AND DATALENGTH(ConfigurationKey)=DATALENGTH(@ConfigurationKey)
                    AND (AllowedValuesJson IS NOT NULL OR ValidationPattern IS NOT NULL))
            THROW 53592, 'This configuration key has unsupported validation metadata.', 1;
        IF NOT EXISTS
        (
            SELECT 1 FROM cfg.SystemConfigurations
            WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@ConfigurationKey COLLATE Latin1_General_100_BIN2
              AND DATALENGTH(ConfigurationKey)=DATALENGTH(@ConfigurationKey)
              AND IsActive=1
              AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
              AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
              AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
              AND IsEditable=1 AND IsSensitive=0 AND RequiresApproval=1 AND RequiresRestart=1
              AND AllowedValuesJson IS NULL AND ValidationPattern IS NULL
              AND NULLIF(LTRIM(RTRIM(ConfigurationValue)),N'') IS NOT NULL
              AND LTRIM(RTRIM(ConfigurationValue)) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
              AND TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))) BETWEEN 1 AND 120
              AND (MinNumericValue IS NULL OR MinNumericValue<=TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))))
              AND (MaxNumericValue IS NULL OR MaxNumericValue>=TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))))
              AND (MinNumericValue IS NULL OR MaxNumericValue IS NULL OR MinNumericValue<=MaxNumericValue)
        )
            THROW 53592, 'The persisted candidate value is invalid; request owner-reviewed repair separately.', 1;
        IF @ProposedInteger NOT BETWEEN 1 AND 120
           OR @ProposedInteger NOT BETWEEN @Minimum AND @Maximum
           OR (@TargetMinimum IS NOT NULL AND @ProposedInteger<@TargetMinimum)
           OR (@TargetMaximum IS NOT NULL AND @ProposedInteger>@TargetMaximum)
           OR (@TargetMinimum IS NOT NULL AND @TargetMaximum IS NOT NULL
               AND @TargetMinimum>@TargetMaximum)
           OR @ExpectedVersionNumber<>@TargetVersion
           OR @ExpectedTargetRowVersion<>@TargetRowVersion
            THROW 53591, 'The requested configuration value or target version is stale or outside policy.', 1;
        DECLARE @RequestId UNIQUEIDENTIFIER=NEWID();
        INSERT cfg.ConfigurationChangeRequests
            (RequestId,ConfigurationKey,ProposedInteger,ExpectedVersionNumber,
             ExpectedTargetRowVersion,ExpectedPolicyRowVersion,ReasonCode,RequesterUserId)
        VALUES(@RequestId,@ConfigurationKey,@ProposedInteger,@ExpectedVersionNumber,
               @ExpectedTargetRowVersion,@PolicyRowVersion,@ReasonCode,@ActorUserId);
        INSERT aud.AuditEvents(ActorUserId,AuditActionTypeId,AuditResultTypeId,TargetType,TargetId,
                               ChangeSummaryJson,RequestId,CorrelationId)
        SELECT @ActorUserId,act.AuditActionTypeId,res.AuditResultTypeId,N'CONFIGURATION_CHANGE_REQUEST',
               CONVERT(NVARCHAR(150),@RequestId),
               (SELECT @ConfigurationKey AS ConfigurationKey,N'DRAFT_CREATED' AS Action,
                       @ProposedInteger AS ProposedInteger,@ReasonCode AS ReasonCode
                FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@RequestIdHeader,@CorrelationId
        FROM mst.AuditActionTypes act CROSS JOIN mst.AuditResultTypes res
        WHERE act.Code='CREATE' AND act.IsActive=1 AND res.Code='SUCCESS' AND res.IsActive=1;
        IF @@ROWCOUNT<>1 THROW 53596, 'Configuration audit metadata is unavailable.', 1;
        COMMIT TRANSACTION;
        SELECT RequestId,RowVersion AS RequestConcurrencyVersion
        FROM cfg.ConfigurationChangeRequests WHERE RequestId=@RequestId;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_UpdateDraft
    @ActorUserId BIGINT,@PublicSessionId UNIQUEIDENTIFIER,@RequestId UNIQUEIDENTIFIER,
    @ProposedInteger INT,@ReasonCode VARCHAR(40),@ExpectedRequestRowVersion BINARY(8),
    @RequestIdHeader VARCHAR(100),@CorrelationId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    EXEC iam.usp_ValidatePlatformPermission @ActorUserId,@PublicSessionId,'platform.configurations.request.edit';
    IF @ActorUserId IS NULL OR @ActorUserId<=0 OR @PublicSessionId IS NULL
       OR @RequestId IS NULL OR @RequestId=CONVERT(UNIQUEIDENTIFIER,'00000000-0000-0000-0000-000000000000')
       OR @ExpectedRequestRowVersion IS NULL OR @ReasonCode IS NULL
       OR NOT ((@ReasonCode COLLATE Latin1_General_100_BIN2='ROUTINE_MAINTENANCE' AND DATALENGTH(@ReasonCode)=19)
           OR (@ReasonCode COLLATE Latin1_General_100_BIN2='CAPACITY_ADJUSTMENT' AND DATALENGTH(@ReasonCode)=19)
           OR (@ReasonCode COLLATE Latin1_General_100_BIN2='INCIDENT_FOLLOWUP' AND DATALENGTH(@ReasonCode)=17))
       OR @ProposedInteger IS NULL OR @RequestIdHeader IS NULL
       OR NULLIF(LTRIM(RTRIM(@RequestIdHeader)),'') IS NULL OR DATALENGTH(@RequestIdHeader)>100
       OR @CorrelationId IS NULL
        THROW 53593, 'The configuration request is invalid.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Key VARCHAR(150),@ExpectedVersion INT,@TargetRowVersion BINARY(8),
                @ExpectedPolicyRowVersion BINARY(8),@Requester BIGINT,@CurrentRowVersion BINARY(8);
        SELECT @Key=ConfigurationKey,@ExpectedVersion=ExpectedVersionNumber,
               @TargetRowVersion=ExpectedTargetRowVersion,@ExpectedPolicyRowVersion=ExpectedPolicyRowVersion,
               @Requester=RequesterUserId,@CurrentRowVersion=RowVersion
        FROM cfg.ConfigurationChangeRequests WITH(UPDLOCK,HOLDLOCK)
        WHERE RequestId=@RequestId
          AND StatusCode COLLATE Latin1_General_100_BIN2='DRAFT' AND DATALENGTH(StatusCode)=5;
        IF @Key IS NULL OR @Requester<>@ActorUserId OR @CurrentRowVersion<>@ExpectedRequestRowVersion
            THROW 53591, 'The configuration request changed or is not editable.', 1;
        DECLARE @PolicyRowVersion BINARY(8),@Minimum INT,@Maximum INT,@Manageable BIT,@PolicyStatus VARCHAR(20);
        SELECT @PolicyRowVersion=RowVersion,@Minimum=MinimumInteger,@Maximum=MaximumInteger,
               @Manageable=IsManageable,@PolicyStatus=ManagementStatus
        FROM cfg.ConfigurationManagementPolicies WITH(UPDLOCK,HOLDLOCK)
        WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
          AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
          AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
          AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
          AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
          AND RequiresApproval=1 AND RequiresRestart=1;
        IF @Key COLLATE Latin1_General_100_BIN2<>'database.command_timeout_seconds'
           OR DATALENGTH(@Key)<>DATALENGTH('database.command_timeout_seconds')
           OR @Manageable IS NULL OR @Manageable<>1 OR @PolicyStatus IS NULL
           OR @PolicyStatus COLLATE Latin1_General_100_BIN2<>'ACTIVE' OR DATALENGTH(@PolicyStatus)<>6
           OR ISNULL(@Minimum,0)<>1 OR ISNULL(@Maximum,0)<>120
           OR @PolicyRowVersion<>@ExpectedPolicyRowVersion
            THROW 53592, 'The configuration management policy changed or is held.', 1;
        IF @ProposedInteger NOT BETWEEN 1 AND 120
           OR @ProposedInteger NOT BETWEEN @Minimum AND @Maximum
            THROW 53593, 'The proposed integer is outside the approved numeric policy.', 1;
        DECLARE @TargetMinimum DECIMAL(18,4),@TargetMaximum DECIMAL(18,4);
        SELECT @TargetMinimum=MinNumericValue,@TargetMaximum=MaxNumericValue
        FROM cfg.SystemConfigurations WITH(UPDLOCK,HOLDLOCK)
        WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
          AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
          AND IsActive=1 AND IsEditable=1 AND IsSensitive=0
          AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
          AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
          AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
          AND RequiresApproval=1 AND RequiresRestart=1
          AND AllowedValuesJson IS NULL AND ValidationPattern IS NULL
          AND VersionNumber=@ExpectedVersion AND RowVersion=@TargetRowVersion;
        IF @@ROWCOUNT<>1 OR (@TargetMinimum IS NOT NULL AND @ProposedInteger<@TargetMinimum)
           OR (@TargetMaximum IS NOT NULL AND @ProposedInteger>@TargetMaximum)
           OR (@TargetMinimum IS NOT NULL AND @TargetMaximum IS NOT NULL
               AND @TargetMinimum>@TargetMaximum)
            THROW 53591, 'The target configuration changed or no longer satisfies numeric policy.', 1;
        IF NOT EXISTS
        (
            SELECT 1 FROM cfg.SystemConfigurations WITH(UPDLOCK,HOLDLOCK)
            WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
              AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
              AND IsActive=1 AND IsEditable=1 AND IsSensitive=0
              AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
              AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
              AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
              AND RequiresApproval=1 AND RequiresRestart=1
              AND AllowedValuesJson IS NULL AND ValidationPattern IS NULL
              AND VersionNumber=@ExpectedVersion AND RowVersion=@TargetRowVersion
              AND NULLIF(LTRIM(RTRIM(ConfigurationValue)),N'') IS NOT NULL
              AND LTRIM(RTRIM(ConfigurationValue)) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
              AND TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))) BETWEEN 1 AND 120
              AND (MinNumericValue IS NULL OR MinNumericValue<=TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))))
              AND (MaxNumericValue IS NULL OR MaxNumericValue>=TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))))
              AND (MinNumericValue IS NULL OR MaxNumericValue IS NULL OR MinNumericValue<=MaxNumericValue)
        )
            THROW 53591, 'The target configuration changed after the request was created.', 1;
        UPDATE cfg.ConfigurationChangeRequests
        SET ProposedInteger=@ProposedInteger,ReasonCode=@ReasonCode,UpdatedAtUtc=SYSUTCDATETIME()
        WHERE RequestId=@RequestId AND StatusCode COLLATE Latin1_General_100_BIN2='DRAFT'
          AND DATALENGTH(StatusCode)=5 AND RowVersion=@ExpectedRequestRowVersion;
        IF @@ROWCOUNT<>1 THROW 53591, 'The configuration request changed during update.', 1;
        INSERT aud.AuditEvents(ActorUserId,AuditActionTypeId,AuditResultTypeId,TargetType,TargetId,
                               ChangeSummaryJson,RequestId,CorrelationId)
        SELECT @ActorUserId,act.AuditActionTypeId,res.AuditResultTypeId,N'CONFIGURATION_CHANGE_REQUEST',
               CONVERT(NVARCHAR(150),@RequestId),
               (SELECT @Key AS ConfigurationKey,N'DRAFT_EDITED' AS Action,
                       @ProposedInteger AS ProposedInteger,@ReasonCode AS ReasonCode
                FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@RequestIdHeader,@CorrelationId
        FROM mst.AuditActionTypes act CROSS JOIN mst.AuditResultTypes res
        WHERE act.Code='UPDATE' AND act.IsActive=1 AND res.Code='SUCCESS' AND res.IsActive=1;
        IF @@ROWCOUNT<>1 THROW 53596, 'Configuration audit metadata is unavailable.', 1;
        COMMIT TRANSACTION;
        SELECT RequestId,RowVersion AS RequestConcurrencyVersion
        FROM cfg.ConfigurationChangeRequests WHERE RequestId=@RequestId;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_Transition
    @ActorUserId BIGINT,@PublicSessionId UNIQUEIDENTIFIER,@RequestId UNIQUEIDENTIFIER,
    @ActionCode VARCHAR(20),@DecisionCode VARCHAR(20)=NULL,@ExpectedRequestRowVersion BINARY(8),
    @RequestIdHeader VARCHAR(100),@CorrelationId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    DECLARE @PermissionCode VARCHAR(150)=CASE
        WHEN @ActionCode COLLATE Latin1_General_100_BIN2='SUBMIT' AND DATALENGTH(@ActionCode)=6
             AND @DecisionCode COLLATE Latin1_General_100_BIN2='SUBMIT' AND DATALENGTH(@DecisionCode)=6
            THEN 'platform.configurations.request.submit'
        WHEN @ActionCode COLLATE Latin1_General_100_BIN2='CANCEL' AND DATALENGTH(@ActionCode)=6
             AND @DecisionCode COLLATE Latin1_General_100_BIN2='CANCEL' AND DATALENGTH(@DecisionCode)=6
            THEN 'platform.configurations.request.cancel'
        WHEN @ActionCode COLLATE Latin1_General_100_BIN2='APPROVAL' AND DATALENGTH(@ActionCode)=8
             AND @DecisionCode COLLATE Latin1_General_100_BIN2 IN('APPROVE','REJECT')
             AND (@DecisionCode='APPROVE' AND DATALENGTH(@DecisionCode)=7
                  OR @DecisionCode='REJECT' AND DATALENGTH(@DecisionCode)=6)
            THEN 'platform.configurations.approve'
        ELSE NULL END;
    IF @PermissionCode IS NULL OR @ActorUserId IS NULL OR @ActorUserId<=0 OR @PublicSessionId IS NULL
       OR @RequestId IS NULL OR @RequestId=CONVERT(UNIQUEIDENTIFIER,'00000000-0000-0000-0000-000000000000')
       OR @ExpectedRequestRowVersion IS NULL OR @RequestIdHeader IS NULL
       OR NULLIF(LTRIM(RTRIM(@RequestIdHeader)),'') IS NULL OR DATALENGTH(@RequestIdHeader)>100
       OR @CorrelationId IS NULL
        THROW 53593, 'The configuration transition is invalid.', 1;
    EXEC iam.usp_ValidatePlatformPermission @ActorUserId,@PublicSessionId,@PermissionCode;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Key VARCHAR(150),@Status VARCHAR(20),@Requester BIGINT,@CurrentRowVersion BINARY(8),
                @ExpectedVersion INT,@TargetRowVersion BINARY(8),@ExpectedPolicyRowVersion BINARY(8),
                @Approver BIGINT,@ProposedInteger INT,@ReasonCode VARCHAR(40),
                @TargetMinimum DECIMAL(18,4),@TargetMaximum DECIMAL(18,4);
        SELECT @Key=ConfigurationKey,@Status=StatusCode,@Requester=RequesterUserId,
               @CurrentRowVersion=RowVersion,@ExpectedVersion=ExpectedVersionNumber,
               @TargetRowVersion=ExpectedTargetRowVersion,@ExpectedPolicyRowVersion=ExpectedPolicyRowVersion,
               @Approver=ApproverUserId,@ProposedInteger=ProposedInteger,@ReasonCode=ReasonCode
        FROM cfg.ConfigurationChangeRequests WITH(UPDLOCK,HOLDLOCK) WHERE RequestId=@RequestId;
        IF @Key IS NULL OR @Requester IS NULL OR @ProposedInteger IS NULL OR @ExpectedVersion IS NULL
           OR @TargetRowVersion IS NULL OR @ExpectedPolicyRowVersion IS NULL OR @ReasonCode IS NULL
           OR @CurrentRowVersion IS NULL OR @CurrentRowVersion<>@ExpectedRequestRowVersion
           OR @Status IS NULL OR @Status COLLATE Latin1_General_100_BIN2 NOT IN
              ('DRAFT','SUBMITTED','APPROVED','REJECTED','CANCELED','APPLIED')
           OR DATALENGTH(@Status) NOT IN(5,9,8,7)
           OR @Key COLLATE Latin1_General_100_BIN2<>'database.command_timeout_seconds'
           OR DATALENGTH(@Key)<>DATALENGTH('database.command_timeout_seconds')
           OR @ProposedInteger NOT BETWEEN 1 AND 120 OR @ExpectedVersion<=0
           OR NOT ((@ReasonCode COLLATE Latin1_General_100_BIN2='ROUTINE_MAINTENANCE' AND DATALENGTH(@ReasonCode)=19)
               OR (@ReasonCode COLLATE Latin1_General_100_BIN2='CAPACITY_ADJUSTMENT' AND DATALENGTH(@ReasonCode)=19)
               OR (@ReasonCode COLLATE Latin1_General_100_BIN2='INCIDENT_FOLLOWUP' AND DATALENGTH(@ReasonCode)=17))
            THROW 53591, 'The configuration request changed or does not exist.', 1;
        IF (@ActionCode='SUBMIT' AND (@Status<>'DRAFT' OR @Requester<>@ActorUserId))
           OR (@ActionCode='APPROVAL' AND (@Status<>'SUBMITTED' OR @Requester=@ActorUserId))
           OR (@ActionCode='CANCEL' AND (@Status NOT IN('DRAFT','SUBMITTED','APPROVED') OR @Requester<>@ActorUserId))
            THROW 53595, 'The configuration request is not in a valid state for this action.', 1;
        IF @ActionCode='CANCEL' AND @Status='APPROVED'
           AND (NOT EXISTS
               (SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
                WHERE decision.RequestId=@RequestId AND decision.DecisionCode='APPROVE'
                  AND decision.ActorUserId=@Approver)
                OR EXISTS(SELECT 1 FROM cfg.ConfigurationAppliedHistory WHERE RequestId=@RequestId))
            THROW 53595, 'The approved request cannot be canceled without valid decision evidence.', 1;
        IF NOT(@ActionCode='CANCEL' OR (@ActionCode='APPROVAL' AND @DecisionCode='REJECT'))
        BEGIN
            DECLARE @PolicyRowVersion BINARY(8),@Minimum INT,@Maximum INT,@Manageable BIT,@PolicyStatus VARCHAR(20);
            SELECT @PolicyRowVersion=RowVersion,@Minimum=MinimumInteger,@Maximum=MaximumInteger,
                   @Manageable=IsManageable,@PolicyStatus=ManagementStatus
            FROM cfg.ConfigurationManagementPolicies WITH(UPDLOCK,HOLDLOCK)
            WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
              AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
              AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
              AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
              AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
              AND RequiresApproval=1 AND RequiresRestart=1;
            IF @PolicyRowVersion IS NULL OR @Manageable IS NULL OR @Manageable<>1
               OR @PolicyStatus IS NULL OR @PolicyStatus COLLATE Latin1_General_100_BIN2<>'ACTIVE'
               OR DATALENGTH(@PolicyStatus)<>6 OR ISNULL(@Minimum,0)<>1
               OR ISNULL(@Maximum,0)<>120 OR @PolicyRowVersion<>@ExpectedPolicyRowVersion
                THROW 53592, 'The configuration management policy changed or is held.', 1;
            IF @ProposedInteger NOT BETWEEN 1 AND 120
               OR @ProposedInteger NOT BETWEEN @Minimum AND @Maximum
                THROW 53593, 'The proposed integer is outside the approved numeric policy.', 1;
            SELECT @TargetMinimum=MinNumericValue,@TargetMaximum=MaxNumericValue
            FROM cfg.SystemConfigurations WITH(UPDLOCK,HOLDLOCK)
            WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
              AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
              AND IsActive=1 AND IsEditable=1 AND IsSensitive=0
              AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
              AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
              AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
              AND RequiresApproval=1 AND RequiresRestart=1
              AND AllowedValuesJson IS NULL AND ValidationPattern IS NULL
              AND VersionNumber=@ExpectedVersion AND RowVersion=@TargetRowVersion;
            IF @@ROWCOUNT<>1 OR (@TargetMinimum IS NOT NULL AND @ProposedInteger<@TargetMinimum)
               OR (@TargetMaximum IS NOT NULL AND @ProposedInteger>@TargetMaximum)
               OR (@TargetMinimum IS NOT NULL AND @TargetMaximum IS NOT NULL
                   AND @TargetMinimum>@TargetMaximum)
                THROW 53591, 'The target configuration changed or no longer satisfies numeric policy.', 1;
            IF NOT EXISTS
            (
                SELECT 1 FROM cfg.SystemConfigurations WITH(UPDLOCK,HOLDLOCK)
                WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
                  AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
                  AND IsActive=1 AND IsEditable=1 AND IsSensitive=0
                  AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
                  AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
                  AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
                  AND RequiresApproval=1 AND RequiresRestart=1
                  AND AllowedValuesJson IS NULL AND ValidationPattern IS NULL
                  AND VersionNumber=@ExpectedVersion AND RowVersion=@TargetRowVersion
                  AND NULLIF(LTRIM(RTRIM(ConfigurationValue)),N'') IS NOT NULL
                  AND LTRIM(RTRIM(ConfigurationValue)) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
                  AND TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))) BETWEEN 1 AND 120
                  AND (MinNumericValue IS NULL OR MinNumericValue<=TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))))
                  AND (MaxNumericValue IS NULL OR MaxNumericValue>=TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))))
                  AND (MinNumericValue IS NULL OR MaxNumericValue IS NULL OR MinNumericValue<=MaxNumericValue)
            )
                THROW 53591, 'The target configuration changed after the request was created.', 1;
        END;

        IF @ActionCode='APPROVAL'
        BEGIN
            INSERT cfg.ConfigurationChangeDecisions(RequestId,DecisionCode,ActorUserId)
            VALUES(@RequestId,@DecisionCode,@ActorUserId);
            UPDATE cfg.ConfigurationChangeRequests
            SET StatusCode=CASE @DecisionCode WHEN 'APPROVE' THEN 'APPROVED' ELSE 'REJECTED' END,
                ApproverUserId=@ActorUserId,DecidedAtUtc=SYSUTCDATETIME(),UpdatedAtUtc=SYSUTCDATETIME()
            WHERE RequestId=@RequestId AND StatusCode='SUBMITTED'
              AND RowVersion=@ExpectedRequestRowVersion;
        END
        ELSE
            UPDATE cfg.ConfigurationChangeRequests
            SET StatusCode=CASE @ActionCode WHEN 'SUBMIT' THEN 'SUBMITTED' ELSE 'CANCELED' END,
                SubmittedAtUtc=CASE WHEN @ActionCode='SUBMIT' THEN SYSUTCDATETIME() ELSE SubmittedAtUtc END,
                UpdatedAtUtc=SYSUTCDATETIME()
            WHERE RequestId=@RequestId AND StatusCode=@Status
              AND RowVersion=@ExpectedRequestRowVersion;
        IF @@ROWCOUNT<>1 THROW 53591, 'The configuration request changed during transition.', 1;
        INSERT aud.AuditEvents(ActorUserId,AuditActionTypeId,AuditResultTypeId,TargetType,TargetId,
                               ChangeSummaryJson,RequestId,CorrelationId)
        SELECT @ActorUserId,act.AuditActionTypeId,res.AuditResultTypeId,N'CONFIGURATION_CHANGE_REQUEST',
               CONVERT(NVARCHAR(150),@RequestId),
               (SELECT @Key AS ConfigurationKey,@ActionCode AS Action,@DecisionCode AS Decision,
                       @ProposedInteger AS ProposedInteger,@ReasonCode AS ReasonCode
                FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@RequestIdHeader,@CorrelationId
        FROM mst.AuditActionTypes act CROSS JOIN mst.AuditResultTypes res
        WHERE act.Code=CASE WHEN @ActionCode='APPROVAL' THEN 'UPDATE' ELSE 'UPDATE' END
          AND act.IsActive=1 AND res.Code='SUCCESS' AND res.IsActive=1;
        IF @@ROWCOUNT<>1 THROW 53596, 'Configuration audit metadata is unavailable.', 1;
        COMMIT TRANSACTION;
        SELECT RequestId,RowVersion AS RequestConcurrencyVersion
        FROM cfg.ConfigurationChangeRequests WHERE RequestId=@RequestId;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO

CREATE OR ALTER PROCEDURE cfg.usp_ConfigurationManagement_Apply
    @ActorUserId BIGINT,@PublicSessionId UNIQUEIDENTIFIER,@RequestId UNIQUEIDENTIFIER,
    @ExpectedRequestRowVersion BINARY(8),@RequestIdHeader VARCHAR(100),@CorrelationId UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    EXEC iam.usp_ValidatePlatformPermission @ActorUserId,@PublicSessionId,'platform.configurations.apply';
    IF @ActorUserId IS NULL OR @ActorUserId<=0 OR @PublicSessionId IS NULL
       OR @RequestId IS NULL OR @RequestId=CONVERT(UNIQUEIDENTIFIER,'00000000-0000-0000-0000-000000000000')
       OR @ExpectedRequestRowVersion IS NULL        OR @RequestIdHeader IS NULL OR NULLIF(LTRIM(RTRIM(@RequestIdHeader)),'') IS NULL
       OR DATALENGTH(@RequestIdHeader)>100 OR @CorrelationId IS NULL
        THROW 53593, 'The configuration apply request is invalid.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        DECLARE @Key VARCHAR(150),@Status VARCHAR(20),@Requester BIGINT,@Approver BIGINT,
                @CurrentRequestRowVersion BINARY(8),@ExpectedVersion INT,@TargetRowVersion BINARY(8),
                @ExpectedPolicyRowVersion BINARY(8),@ProposedInteger INT,@ReasonCode VARCHAR(40),
                @Minimum INT,@Maximum INT,@Manageable BIT,@PolicyStatus VARCHAR(20),@PolicyRowVersion BINARY(8),
                @TargetMinimum DECIMAL(18,4),@TargetMaximum DECIMAL(18,4);
        SELECT @Key=ConfigurationKey,@Status=StatusCode,@Requester=RequesterUserId,@Approver=ApproverUserId,
               @CurrentRequestRowVersion=RowVersion,@ExpectedVersion=ExpectedVersionNumber,
               @TargetRowVersion=ExpectedTargetRowVersion,@ExpectedPolicyRowVersion=ExpectedPolicyRowVersion,
               @ProposedInteger=ProposedInteger,@ReasonCode=ReasonCode
        FROM cfg.ConfigurationChangeRequests WITH(UPDLOCK,HOLDLOCK) WHERE RequestId=@RequestId;
        IF @Key IS NULL OR @Requester IS NULL OR @Approver IS NULL OR @ProposedInteger IS NULL
           OR @ExpectedVersion IS NULL OR @TargetRowVersion IS NULL OR @ExpectedPolicyRowVersion IS NULL
           OR @ReasonCode IS NULL OR @CurrentRequestRowVersion IS NULL
           OR @CurrentRequestRowVersion<>@ExpectedRequestRowVersion
           OR @Key COLLATE Latin1_General_100_BIN2<>'database.command_timeout_seconds'
           OR DATALENGTH(@Key)<>DATALENGTH('database.command_timeout_seconds')
           OR @ProposedInteger NOT BETWEEN 1 AND 120 OR @ExpectedVersion<=0
           OR NOT ((@ReasonCode COLLATE Latin1_General_100_BIN2='ROUTINE_MAINTENANCE' AND DATALENGTH(@ReasonCode)=19)
               OR (@ReasonCode COLLATE Latin1_General_100_BIN2='CAPACITY_ADJUSTMENT' AND DATALENGTH(@ReasonCode)=19)
               OR (@ReasonCode COLLATE Latin1_General_100_BIN2='INCIDENT_FOLLOWUP' AND DATALENGTH(@ReasonCode)=17))
            THROW 53591, 'The configuration request changed or does not exist.', 1;
        IF @Status COLLATE Latin1_General_100_BIN2<>'APPROVED' OR DATALENGTH(@Status)<>8
           OR @Requester=@ActorUserId OR @Approver=@ActorUserId
           OR EXISTS(SELECT 1 FROM cfg.ConfigurationAppliedHistory WHERE RequestId=@RequestId)
           OR NOT EXISTS
              (SELECT 1 FROM cfg.ConfigurationChangeDecisions decision
               WHERE decision.RequestId=@RequestId AND decision.DecisionCode='APPROVE'
                 AND decision.ActorUserId=@Approver)
            THROW 53595, 'The approved request cannot be applied by this actor or state.', 1;
        SELECT @PolicyRowVersion=RowVersion,@Minimum=MinimumInteger,@Maximum=MaximumInteger,
               @Manageable=IsManageable,@PolicyStatus=ManagementStatus
        FROM cfg.ConfigurationManagementPolicies WITH(UPDLOCK,HOLDLOCK)
        WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
          AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
          AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
          AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
          AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
          AND RequiresApproval=1 AND RequiresRestart=1;
        IF @PolicyRowVersion IS NULL OR @Manageable IS NULL OR @Manageable<>1 OR @PolicyStatus IS NULL
           OR @PolicyStatus COLLATE Latin1_General_100_BIN2<>'ACTIVE' OR DATALENGTH(@PolicyStatus)<>6
           OR ISNULL(@Minimum,0)<>1 OR ISNULL(@Maximum,0)<>120
           OR @PolicyRowVersion<>@ExpectedPolicyRowVersion
            THROW 53592, 'The configuration management policy changed or is held.', 1;
        IF @ProposedInteger NOT BETWEEN 1 AND 120
           OR @ProposedInteger NOT BETWEEN @Minimum AND @Maximum
            THROW 53593, 'The approved integer is outside the current numeric policy.', 1;
        SELECT @TargetMinimum=MinNumericValue,@TargetMaximum=MaxNumericValue
        FROM cfg.SystemConfigurations WITH(UPDLOCK,HOLDLOCK)
        WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
          AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
          AND IsActive=1 AND IsEditable=1 AND IsSensitive=0
          AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
          AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
          AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
          AND RequiresApproval=1 AND RequiresRestart=1
          AND AllowedValuesJson IS NULL AND ValidationPattern IS NULL
          AND VersionNumber=@ExpectedVersion AND RowVersion=@TargetRowVersion;
        IF @@ROWCOUNT<>1 OR (@TargetMinimum IS NOT NULL AND @ProposedInteger<@TargetMinimum)
           OR (@TargetMaximum IS NOT NULL AND @ProposedInteger>@TargetMaximum)
           OR (@TargetMinimum IS NOT NULL AND @TargetMaximum IS NOT NULL
               AND @TargetMinimum>@TargetMaximum)
            THROW 53591, 'The target configuration changed or no longer satisfies current constraints.', 1;
        IF NOT EXISTS
        (
            SELECT 1 FROM cfg.SystemConfigurations WITH(UPDLOCK,HOLDLOCK)
            WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
              AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
              AND IsActive=1 AND IsEditable=1 AND IsSensitive=0
              AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
              AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
              AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
              AND RequiresApproval=1 AND RequiresRestart=1
              AND AllowedValuesJson IS NULL AND ValidationPattern IS NULL
              AND VersionNumber=@ExpectedVersion AND RowVersion=@TargetRowVersion
              AND NULLIF(LTRIM(RTRIM(ConfigurationValue)),N'') IS NOT NULL
              AND LTRIM(RTRIM(ConfigurationValue)) COLLATE Latin1_General_100_BIN2 NOT LIKE '%[^0-9]%'
              AND TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))) BETWEEN 1 AND 120
              AND (MinNumericValue IS NULL OR MinNumericValue<=TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))))
              AND (MaxNumericValue IS NULL OR MaxNumericValue>=TRY_CONVERT(INT,LTRIM(RTRIM(ConfigurationValue))))
              AND (MinNumericValue IS NULL OR MaxNumericValue IS NULL OR MinNumericValue<=MaxNumericValue)
        )
            THROW 53591, 'The current target value is invalid; apply is unavailable.', 1;

        UPDATE cfg.SystemConfigurations
        SET ConfigurationValue=CONVERT(NVARCHAR(20),@ProposedInteger),
            VersionNumber=VersionNumber+1,UpdatedByUserId=@ActorUserId,UpdatedAtUtc=SYSUTCDATETIME()
        WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
          AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key)
          AND IsActive=1 AND IsEditable=1 AND IsSensitive=0
          AND Category COLLATE Latin1_General_100_BIN2='Database' AND DATALENGTH(Category)=8
          AND ValueType COLLATE Latin1_General_100_BIN2='INTEGER' AND DATALENGTH(ValueType)=7
          AND StorageType COLLATE Latin1_General_100_BIN2='PLAIN' AND DATALENGTH(StorageType)=5
          AND RequiresApproval=1 AND RequiresRestart=1
          AND AllowedValuesJson IS NULL AND ValidationPattern IS NULL
          AND VersionNumber=@ExpectedVersion AND RowVersion=@TargetRowVersion;
        IF @@ROWCOUNT<>1 THROW 53591, 'The target configuration changed during apply.', 1;
        DECLARE @NewVersion INT=(SELECT VersionNumber FROM cfg.SystemConfigurations
                                  WHERE ConfigurationKey COLLATE Latin1_General_100_BIN2=@Key COLLATE Latin1_General_100_BIN2
                                    AND DATALENGTH(ConfigurationKey)=DATALENGTH(@Key));
        INSERT cfg.ConfigurationAppliedHistory
            (RequestId,ConfigurationKey,VersionNumber,AppliedInteger,ReasonCode,ActorUserId)
        VALUES(@RequestId,@Key,@NewVersion,@ProposedInteger,@ReasonCode,@ActorUserId);
        UPDATE cfg.ConfigurationChangeRequests
        SET StatusCode='APPLIED',AppliedByUserId=@ActorUserId,
            AppliedAtUtc=SYSUTCDATETIME(),UpdatedAtUtc=SYSUTCDATETIME()
        WHERE RequestId=@RequestId AND StatusCode='APPROVED'
          AND RowVersion=@ExpectedRequestRowVersion;
        IF @@ROWCOUNT<>1 THROW 53591, 'The configuration request changed during apply.', 1;
        INSERT aud.AuditEvents(ActorUserId,AuditActionTypeId,AuditResultTypeId,TargetType,TargetId,
                               ChangeSummaryJson,RequestId,CorrelationId)
        SELECT @ActorUserId,act.AuditActionTypeId,res.AuditResultTypeId,N'CONFIGURATION_APPLIED',
               @Key,
               (SELECT @Key AS ConfigurationKey,@NewVersion AS VersionNumber,
                       @ProposedInteger AS AppliedInteger,@ReasonCode AS ReasonCode,
                       N'RESTART_REQUIRED; RUNTIME_VALUE_UNCHANGED' AS RuntimeStatus
                FOR JSON PATH,WITHOUT_ARRAY_WRAPPER),@RequestIdHeader,@CorrelationId
        FROM mst.AuditActionTypes act CROSS JOIN mst.AuditResultTypes res
        WHERE act.Code='UPDATE' AND act.IsActive=1 AND res.Code='SUCCESS' AND res.IsActive=1;
        IF @@ROWCOUNT<>1 THROW 53596, 'Configuration audit metadata is unavailable.', 1;
        COMMIT TRANSACTION;
        SELECT RequestId,RowVersion AS RequestConcurrencyVersion
        FROM cfg.ConfigurationChangeRequests WHERE RequestId=@RequestId;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
GO
