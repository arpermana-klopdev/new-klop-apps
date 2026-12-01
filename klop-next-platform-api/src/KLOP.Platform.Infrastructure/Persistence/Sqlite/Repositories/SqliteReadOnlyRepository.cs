using Dapper;
using System.Globalization;
using System.Data;
using KLOP.Platform.Application;
using KLOP.Platform.Domain;
using Microsoft.Data.Sqlite;

namespace KLOP.Platform.Infrastructure;

public sealed class SqliteReadOnlyRepository(
    SqliteConnectionFactory factory,
    RuntimeSettings settings,
    IRuntimeConfigurationReader configurationReader,
    SqliteRegistrationConnectionFactory registrationConnectionFactory,
    ILegalDocumentStorage legalDocumentStorage)
{
    public async Task<(long UserId, long ChallengeId)> Register(
        string email,
        string displayName,
        string passwordHash,
        byte[] tokenHash,
        string requestId,
        Guid correlationId,
        string? registrationTypeCode,
        Guid? termsDocumentVersionId,
        bool? termsAccepted,
        bool developmentTermsBypassEnabled,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(RegistrationTypeCodes.Normalize(registrationTypeCode ?? ""),
                RegistrationTypeCodes.Personal, StringComparison.Ordinal) ||
            !settings.PersonalRegistrationEnabled)
            throw new TenantRegistrationDisabledException();
        if (developmentTermsBypassEnabled)
            throw new PlatformFeatureUnavailableException();
        if (termsDocumentVersionId is null || termsDocumentVersionId == Guid.Empty || termsAccepted != true)
            throw new RegistrationConsentRequiredException();
        if (tokenHash.Length != 32)
            throw new InvalidOperationException("The SQLite registration runtime is unavailable or invalid.");

        await using var connection = OpenRegistrationConnection();
        using var transaction = connection.BeginTransaction(deferred: false);
        try
        {
            var personalEnabled = await ReadPolicyFlag(connection, transaction,
                "registration.personal.enabled", cancellationToken);
            var legalEnforced = await ReadPolicyFlag(connection, transaction,
                "registration.legal_consent_enforcement", cancellationToken);
            if (!personalEnabled)
                throw new TenantRegistrationDisabledException();
            if (!legalEnforced)
                throw new PlatformFeatureUnavailableException();

            var maximumUploadBytes = await ReadMaximumUploadBytes(connection, transaction, cancellationToken);
            var tenantTypeId = await connection.QuerySingleOrDefaultAsync<long?>(new CommandDefinition(
                """
                SELECT TenantTypeId
                FROM mst__TenantTypes
                WHERE Code = @Code AND IsActive = 1
                """,
                new { Code = RegistrationTypeCodes.Personal },
                transaction, settings.CommandTimeoutSeconds, cancellationToken: cancellationToken));
            var onboardingStatusId = await ReadMasterId(connection, transaction,
                "mst__OnboardingStatuses", "OnboardingStatusId", "DRAFT", cancellationToken);
            var verificationPurposeId = await ReadMasterId(connection, transaction,
                "mst__VerificationPurposes", "VerificationPurposeId", "EMAIL_CONFIRMATION", cancellationToken);
            var auditActionId = await ReadMasterId(connection, transaction,
                "mst__AuditActionTypes", "AuditActionTypeId", "CREATE", cancellationToken);
            var auditResultId = await ReadMasterId(connection, transaction,
                "mst__AuditResultTypes", "AuditResultTypeId", "SUCCESS", cancellationToken);
            if (tenantTypeId is null || onboardingStatusId is null || verificationPurposeId is null ||
                auditActionId is null || auditResultId is null)
                throw new PlatformFeatureUnavailableException();

            LegalTermsDocument? currentTerms;
            try
            {
                currentTerms = await GetCurrentTerms(connection, transaction, cancellationToken);
            }
            catch (Exception exception) when (exception is FormatException or DataException)
            {
                throw new LegalDocumentStorageUnavailableException(
                    "The published legal document metadata is invalid.");
            }
            if (currentTerms is null)
                throw new TermsVersionOutdatedException();
            if (currentTerms.DocumentVersionId == Guid.Empty ||
                currentTerms.DocumentTypeCode != "TERMS_AND_CONDITIONS" ||
                currentTerms.PublicationStatus != "PUBLISHED" ||
                currentTerms.EffectiveAtUtc > DateTime.UtcNow ||
                !string.Equals(currentTerms.RegistrationTypeCode, RegistrationTypeCodes.Personal,
                    StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(currentTerms.Title) ||
                string.IsNullOrWhiteSpace(currentTerms.VersionIdentifier) ||
                currentTerms.ContentHash.Length != 32 ||
                currentTerms.MimeType != "application/pdf" ||
                currentTerms.FileSizeBytes <= 0 ||
                currentTerms.FileSizeBytes > maximumUploadBytes ||
                !Guid.TryParseExact(currentTerms.StorageReference, "N", out var storageId) ||
                storageId == Guid.Empty)
                throw new LegalDocumentStorageUnavailableException(
                    "The published legal document metadata is invalid.");
            if (currentTerms.DocumentVersionId != termsDocumentVersionId)
                throw new TermsVersionOutdatedException();

            await using (await legalDocumentStorage.OpenPdf(
                currentTerms.StorageReference, currentTerms.FileSizeBytes, maximumUploadBytes,
                currentTerms.ContentHash, cancellationToken))
            {
            }

            var cleanEmail = email.Trim();
            var normalizedEmail = SecretTokens.NormalizeEmail(email);
            var alreadyRegistered = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                """
                SELECT COUNT(*) FROM iam__Users
                WHERE NormalizedEmail = @NormalizedEmail
                """,
                new { NormalizedEmail = normalizedEmail }, transaction,
                settings.CommandTimeoutSeconds, cancellationToken: cancellationToken));
            if (alreadyRegistered != 0)
                throw new DuplicateRegistrationException();

            var userId = await connection.QuerySingleAsync<long>(new CommandDefinition(
                """
                INSERT INTO iam__Users (Email, NormalizedEmail, DisplayName, IsActive)
                VALUES (@Email, @NormalizedEmail, @DisplayName, 1)
                RETURNING UserId
                """,
                new
                {
                    Email = cleanEmail,
                    NormalizedEmail = normalizedEmail,
                    DisplayName = displayName.Trim()
                }, transaction, settings.CommandTimeoutSeconds, cancellationToken: cancellationToken));

            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO iam__UserCredentials (UserId, PasswordHash)
                VALUES (@UserId, @PasswordHash)
                """,
                new { UserId = userId, PasswordHash = passwordHash }, transaction,
                settings.CommandTimeoutSeconds, cancellationToken: cancellationToken));

            var expiresAt = DateTime.UtcNow.AddHours(settings.EmailVerificationHours)
                .ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
            var challengeId = await connection.QuerySingleAsync<long>(new CommandDefinition(
                """
                INSERT INTO iam__VerificationChallenges
                    (UserId, VerificationPurposeId, TokenHash, ExpiresAtUtc)
                VALUES (@UserId, @PurposeId, @TokenHash, @ExpiresAtUtc)
                RETURNING ChallengeId
                """,
                new
                {
                    UserId = userId,
                    PurposeId = verificationPurposeId.Value,
                    TokenHash = tokenHash,
                    ExpiresAtUtc = expiresAt
                }, transaction, settings.CommandTimeoutSeconds, cancellationToken: cancellationToken));

            var applicationId = await connection.QuerySingleAsync<long>(new CommandDefinition(
                """
                INSERT INTO reg__RegistrationApplications
                    (UserId, TenantTypeId, OnboardingStatusId, IsCurrent, RequestId, CorrelationId)
                VALUES (@UserId, @TenantTypeId, @StatusId, 1, @RequestId, @CorrelationId)
                RETURNING ApplicationId
                """,
                new
                {
                    UserId = userId,
                    TenantTypeId = tenantTypeId.Value,
                    StatusId = onboardingStatusId.Value,
                    RequestId = requestId,
                    CorrelationId = correlationId.ToString("D")
                }, transaction, settings.CommandTimeoutSeconds, cancellationToken: cancellationToken));

            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO reg__RegistrationApplicationHistory
                    (ApplicationId, FromStatusId, ToStatusId, ActorUserId, EventCode, RequestId, CorrelationId)
                VALUES (@ApplicationId, NULL, @StatusId, @UserId, 'REGISTRATION_ACCEPTED', @RequestId, @CorrelationId)
                """,
                new
                {
                    ApplicationId = applicationId,
                    StatusId = onboardingStatusId.Value,
                    UserId = userId,
                    RequestId = requestId,
                    CorrelationId = correlationId.ToString("D")
                }, transaction, settings.CommandTimeoutSeconds, cancellationToken: cancellationToken));

            var consentId = await connection.QuerySingleAsync<long>(new CommandDefinition(
                """
                INSERT INTO leg__UserLegalConsents
                    (UserId, ApplicationId, TenantTypeId, DocumentVersionId, DocumentContentHash,
                     ConsentPurposeCode, AcceptedAtUtc, SourceCode, RequestId, CorrelationId)
                VALUES (@UserId, @ApplicationId, @TenantTypeId, @DocumentVersionId, @DocumentContentHash,
                        'TERMS_AND_CONDITIONS', @AcceptedAtUtc, 'PUBLIC_REGISTRATION', @RequestId, @CorrelationId)
                RETURNING ConsentId
                """,
                new
                {
                    UserId = userId,
                    ApplicationId = applicationId,
                    TenantTypeId = tenantTypeId.Value,
                    DocumentVersionId = termsDocumentVersionId.Value.ToString("N"),
                    DocumentContentHash = currentTerms.ContentHash,
                    AcceptedAtUtc = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
                        CultureInfo.InvariantCulture),
                    RequestId = requestId,
                    CorrelationId = correlationId.ToString("D")
                }, transaction, settings.CommandTimeoutSeconds, cancellationToken: cancellationToken));

            await InsertAudit(connection, transaction, auditActionId.Value, auditResultId.Value,
                "KLOP.PLATFORM.LEGAL", "LEGAL_CONSENT", consentId.ToString(CultureInfo.InvariantCulture),
                """{"purpose":"TERMS_AND_CONDITIONS","source":"PUBLIC_REGISTRATION"}""",
                requestId, correlationId, cancellationToken);
            await InsertAudit(connection, transaction, auditActionId.Value, auditResultId.Value,
                "KLOP.PLATFORM.REGISTRATION", "USER", userId.ToString(CultureInfo.InvariantCulture),
                """{"registrationType":"PERSONAL","verificationState":"EMAIL_PENDING"}""",
                requestId, correlationId, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            transaction.Commit();
            return (userId, challengeId);
        }
        catch (SqliteException exception) when (IsDuplicateEmail(exception))
        {
            transaction.Rollback();
            throw new DuplicateRegistrationException();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    public Task<LegalTermsDocument?> GetCurrentTerms(
        string registrationType, CancellationToken cancellationToken) =>
        QueryTerms(
            """
            AND scope.TenantTypeId = (
                SELECT TenantTypeId FROM mst__TenantTypes
                WHERE Code = @RegistrationTypeCode AND IsActive = 1
            )
            ORDER BY v.EffectiveAtUtc DESC, v.PublishedAtUtc DESC, v.CreatedAtUtc DESC
            LIMIT 1
            """,
            new { RegistrationTypeCode = RegistrationTypeCodes.Normalize(registrationType) },
            cancellationToken);

    public Task<LegalTermsDocument?> GetPublicTermsFile(
        Guid documentVersionId, CancellationToken cancellationToken) =>
        QueryTerms(
            """
            AND v.DocumentVersionId = @DocumentVersionId
            ORDER BY tenant.Code
            LIMIT 1
            """,
            new { DocumentVersionId = documentVersionId.ToString("N") },
            cancellationToken);

    public async Task<IReadOnlyList<OrganizationType>> OrganizationTypes(CancellationToken cancellationToken)
    {
        using var connection = factory.Open();
        var rows = await connection.QueryAsync<OrganizationType>(new CommandDefinition(
            """
            SELECT OrganizationTypeId, Code, Name, CountryCode
            FROM mst__OrganizationTypes
            WHERE IsActive = 1
            ORDER BY SortOrder, Code
            """,
            commandTimeout: settings.CommandTimeoutSeconds,
            cancellationToken: cancellationToken));
        return rows.AsList();
    }

    private async Task<LegalTermsDocument?> QueryTerms(
        string filter,
        object parameters,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = factory.Open();
            var row = await connection.QuerySingleOrDefaultAsync<SqliteTermsRow>(new CommandDefinition(
                $"""
                SELECT v.DocumentVersionId, d.DocumentTypeCode, v.Title, v.VersionIdentifier,
                       tenant.Code AS RegistrationTypeCode, v.EffectiveAtUtc, v.PublicationStatus,
                       v.StorageReference, v.ContentHash, v.MimeType, v.FileSizeBytes
                FROM leg__LegalDocumentVersions v
                JOIN leg__LegalDocuments d ON d.LegalDocumentId = v.LegalDocumentId
                JOIN leg__LegalDocumentVersionScopes scope ON scope.DocumentVersionId = v.DocumentVersionId
                JOIN mst__TenantTypes tenant ON tenant.TenantTypeId = scope.TenantTypeId AND tenant.IsActive = 1
                WHERE d.DocumentTypeCode = 'TERMS_AND_CONDITIONS'
                  AND v.PublicationStatus = 'PUBLISHED'
                  AND v.EffectiveAtUtc <= strftime('%Y-%m-%dT%H:%M:%fZ','now')
                {filter}
                """,
                parameters, commandTimeout: settings.CommandTimeoutSeconds,
                cancellationToken: cancellationToken));
            return ToLegalTerms(row);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is SqliteException or InvalidOperationException or
                                           DataException or FormatException)
        {
            throw new PlatformFeatureUnavailableException();
        }
    }

    private SqliteConnection OpenRegistrationConnection()
    {
        try
        {
            return registrationConnectionFactory.Open();
        }
        catch (Exception exception) when (exception is SqliteException or InvalidOperationException)
        {
            throw new PlatformFeatureUnavailableException();
        }
    }

    private static async Task<bool> ReadPolicyFlag(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string key,
        CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleOrDefaultAsync<ConfigurationEntry>(new CommandDefinition(
            """
            SELECT ConfigurationKey, ConfigurationValue, ValueType, StorageType
            FROM cfg__SystemConfigurations
            WHERE ConfigurationKey = @Key AND IsActive = 1
            """,
            new { Key = key }, transaction, cancellationToken: cancellationToken));
        if (row is null || row.ValueType != "BOOLEAN" || row.StorageType != "PLAIN" ||
            !bool.TryParse(row.ConfigurationValue, out var value))
            throw new PlatformFeatureUnavailableException();
        return value;
    }

    private static async Task<long> ReadMaximumUploadBytes(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleOrDefaultAsync<ConfigurationEntry>(new CommandDefinition(
            """
            SELECT ConfigurationKey, ConfigurationValue, ValueType, StorageType
            FROM cfg__SystemConfigurations
            WHERE ConfigurationKey = 'legal.maximum_upload_bytes' AND IsActive = 1
            """,
            transaction: transaction, cancellationToken: cancellationToken));
        if (row is null || row.ValueType != "INTEGER" || row.StorageType != "PLAIN" ||
            !long.TryParse(row.ConfigurationValue, NumberStyles.None, CultureInfo.InvariantCulture,
                out var value) || value <= 0)
            throw new PlatformFeatureUnavailableException();
        return value;
    }

    private static Task<long?> ReadMasterId(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string table,
        string idColumn,
        string code,
        CancellationToken cancellationToken) =>
        connection.QuerySingleOrDefaultAsync<long?>(new CommandDefinition(
            $"SELECT {idColumn} FROM {table} WHERE Code = @Code AND IsActive = 1",
            new { Code = code }, transaction, cancellationToken: cancellationToken));

    private async Task<LegalTermsDocument?> GetCurrentTerms(
        SqliteConnection connection,
        SqliteTransaction transaction,
        CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleOrDefaultAsync<SqliteTermsRow>(new CommandDefinition(
            """
            SELECT v.DocumentVersionId, d.DocumentTypeCode, v.Title, v.VersionIdentifier,
                   tenant.Code AS RegistrationTypeCode, v.EffectiveAtUtc, v.PublicationStatus,
                   v.StorageReference, v.ContentHash, v.MimeType, v.FileSizeBytes
            FROM leg__LegalDocumentVersions v
            JOIN leg__LegalDocuments d ON d.LegalDocumentId = v.LegalDocumentId
            JOIN leg__LegalDocumentVersionScopes scope ON scope.DocumentVersionId = v.DocumentVersionId
            JOIN mst__TenantTypes tenant ON tenant.TenantTypeId = scope.TenantTypeId AND tenant.IsActive = 1
            WHERE tenant.Code = 'PERSONAL'
              AND d.DocumentTypeCode = 'TERMS_AND_CONDITIONS'
              AND v.PublicationStatus = 'PUBLISHED'
              AND v.EffectiveAtUtc <= strftime('%Y-%m-%dT%H:%M:%fZ','now')
            ORDER BY v.EffectiveAtUtc DESC, v.PublishedAtUtc DESC, v.CreatedAtUtc DESC
            LIMIT 1
            """,
            transaction: transaction, commandTimeout: settings.CommandTimeoutSeconds,
            cancellationToken: cancellationToken));
        return ToLegalTerms(row);
    }

    private static LegalTermsDocument? ToLegalTerms(SqliteTermsRow? row) =>
        row is null
            ? null
            : new LegalTermsDocument
            {
                DocumentVersionId = Guid.ParseExact(row.DocumentVersionId, "N"),
                DocumentTypeCode = row.DocumentTypeCode,
                Title = row.Title,
                VersionIdentifier = row.VersionIdentifier,
                RegistrationTypeCode = row.RegistrationTypeCode,
                EffectiveAtUtc = DateTime.Parse(row.EffectiveAtUtc, CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
                PublicationStatus = row.PublicationStatus,
                StorageReference = row.StorageReference,
                ContentHash = row.ContentHash,
                MimeType = row.MimeType,
                FileSizeBytes = row.FileSizeBytes
            };

    private async Task InsertAudit(
        SqliteConnection connection,
        SqliteTransaction transaction,
        long actionId,
        long resultId,
        string actorService,
        string targetType,
        string targetId,
        string summary,
        string requestId,
        Guid correlationId,
        CancellationToken cancellationToken) =>
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO aud__AuditEvents
                (ActorService, AuditActionTypeId, AuditResultTypeId, TargetType, TargetId,
                 ChangeSummaryJson, RequestId, CorrelationId)
            VALUES
                (@ActorService, @ActionId, @ResultId, @TargetType, @TargetId,
                 @Summary, @RequestId, @CorrelationId)
            """,
            new
            {
                ActorService = actorService,
                ActionId = actionId,
                ResultId = resultId,
                TargetType = targetType,
                TargetId = targetId,
                Summary = summary,
                RequestId = requestId,
                CorrelationId = correlationId.ToString("D")
            }, transaction, settings.CommandTimeoutSeconds, cancellationToken: cancellationToken));

    private static bool IsDuplicateEmail(SqliteException exception) =>
        exception.SqliteExtendedErrorCode == 2067 &&
        exception.Message.Contains("iam__Users.NormalizedEmail", StringComparison.Ordinal);

    private sealed class SqliteTermsRow
    {
        public string DocumentVersionId { get; set; } = "";
        public string DocumentTypeCode { get; set; } = "";
        public string Title { get; set; } = "";
        public string VersionIdentifier { get; set; } = "";
        public string RegistrationTypeCode { get; set; } = "";
        public string EffectiveAtUtc { get; set; } = "";
        public string PublicationStatus { get; set; } = "";
        public string StorageReference { get; set; } = "";
        public byte[] ContentHash { get; set; } = [];
        public string MimeType { get; set; } = "";
        public long FileSizeBytes { get; set; }
    }

    public async Task<IReadOnlyList<TenantType>> TenantTypes(CancellationToken cancellationToken)
    {
        using var connection = factory.Open();
        var rows = await connection.QueryAsync<TenantType>(new CommandDefinition(
            """
            SELECT Code, Name, AllowMultipleMembers, IsActive
            FROM mst__TenantTypes
            WHERE IsActive = 1
            ORDER BY SortOrder, Code
            """,
            commandTimeout: settings.CommandTimeoutSeconds,
            cancellationToken: cancellationToken));
        return rows.AsList();
    }

    public Task<ConfigurationEntry?> GetConfiguration(string key, CancellationToken cancellationToken) =>
        configurationReader.GetConfiguration(key, cancellationToken);

    public async Task CheckDatabase(CancellationToken cancellationToken)
    {
        using var connection = factory.Open();
        var integrity = await connection.ExecuteScalarAsync<string>(new CommandDefinition(
            "PRAGMA quick_check", commandTimeout: settings.CommandTimeoutSeconds,
            cancellationToken: cancellationToken));
        if (integrity != "ok")
            throw new InvalidOperationException("The SQLite runtime database is not ready.");
        var currentSettings = await RuntimeSettings.Load(configurationReader,
            settings.DevelopmentTermsBypassEnabled, cancellationToken);
        if (currentSettings != settings)
            throw new InvalidOperationException("The SQLite runtime configuration changed after startup.");
    }
}
