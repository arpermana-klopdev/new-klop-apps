using System.Security.Cryptography;
using System.Text.Json;
using Dapper;
using KLOP.Core.Infrastructure.Configuration;
using KLOP.Core.Infrastructure.Persistence;

if (args.Length < 2)
{
    Console.Error.WriteLine(
        "Usage: KLOP.Core.DatabaseStudio <build|validate|provision-key> <klop-core-api-project-root> [account-code] [runtime-db-path] [expiry-days]");
    return 2;
}

var projectRoot = Path.GetFullPath(args[1]);
var databasePath = Path.Combine(projectRoot, "database", "studio", "KlopCoreDB.db");
var databaseDirectory = Path.Combine(projectRoot, "database", "sqlite");
var studioDirectory = Path.GetDirectoryName(databasePath)!;
var options = new DatabaseProviderOptions(
    DatabaseProvider.Sqlite,
    $"Data Source={databasePath};Foreign Keys=True;Pooling=False");
var connectionFactory = new CoreDatabaseConnectionFactory(options);

switch (args[0])
{
    case "build":
        Directory.CreateDirectory(studioDirectory);
        foreach (var suffix in new[] { string.Empty, "-wal", "-shm" })
        {
            var oldSnapshot = databasePath + suffix;
            if (File.Exists(oldSnapshot))
            {
                File.Delete(oldSnapshot);
            }
        }

        await using (var connection = connectionFactory.CreateConnection())
        {
            await connection.OpenAsync();
            await using (var transaction = await connection.BeginTransactionAsync())
            {
                foreach (var directoryName in new[] { "schema", "seeds" })
                {
                    var script = await File.ReadAllTextAsync(
                        Path.Combine(databaseDirectory, directoryName, "001_foundation.sql"));
                    await connection.ExecuteAsync(script, transaction: transaction);
                }

                await transaction.CommitAsync();
            }

            await connection.ExecuteAsync("VACUUM");
        }

        await ValidateAsync(connectionFactory);
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["database/studio/KlopCoreDB.db"] = await ComputeSha256Async(databasePath)
        };
        foreach (var directoryName in new[] { "schema", "seeds", "queries" })
        {
            var sourceDirectory = Path.Combine(databaseDirectory, directoryName);
            var searchPattern = directoryName == "queries" ? "*.sql" : "001_foundation.sql";
            foreach (var sourceFile in Directory.GetFiles(sourceDirectory, searchPattern).Order(StringComparer.Ordinal))
            {
                var relativePath = Path.GetRelativePath(projectRoot, sourceFile).Replace('\\', '/');
                files[relativePath] = await ComputeSha256Async(sourceFile);
            }
        }

        var sourceMappingPath = Path.Combine(databaseDirectory, "source-mapping.json");
        files["database/sqlite/source-mapping.json"] = await ComputeSha256Async(sourceMappingPath);
        var manifest = new DatabaseVersionManifest("KlopCoreDB", 1, "KlopCoreDB.db", files);
        var manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions
        {
            WriteIndented = true
        });
        await File.WriteAllTextAsync(
            Path.Combine(studioDirectory, "VERSION_MANIFEST.json"),
            manifestJson + "\n");
        var projectManifest = new
        {
            project = "KLOP CORE FOUNDATION",
            version = "1.0",
            status = "DRAFT / REVIEW REQUIRED",
            targetFramework = "net10.0",
            database = new
            {
                name = "KlopCoreDB",
                version = 1,
                snapshot = "database/studio/KlopCoreDB.db",
                sha256 = files["database/studio/KlopCoreDB.db"]
            }
        };
        await File.WriteAllTextAsync(
            Path.Combine(projectRoot, "VERSION_MANIFEST.json"),
            JsonSerializer.Serialize(projectManifest, new JsonSerializerOptions
            {
                WriteIndented = true
            }) + "\n");
        Console.WriteLine($"Built {Path.GetRelativePath(projectRoot, databasePath)}");
        Console.WriteLine($"SHA256 {files["database/studio/KlopCoreDB.db"]}");
        return 0;

    case "validate":
        await ValidateAsync(connectionFactory);
        Console.WriteLine("Database validation passed.");
        return 0;

    case "provision-key":
        if (args.Length < 3)
        {
            Console.Error.WriteLine(
                "Usage: KLOP.Core.DatabaseStudio provision-key <project-root> <KLOP_PLATFORM_APP|KLOP_CORE_ADMIN> [runtime-db-path] [expiry-days]");
            return 2;
        }

        await ProvisionLocalApiKeyAsync(projectRoot, args[2], args);
        return 0;

    default:
        Console.Error.WriteLine($"Unknown command '{args[0]}'. Use 'build', 'validate', or 'provision-key'.");
        return 2;
}

static async Task ValidateAsync(CoreDatabaseConnectionFactory connectionFactory)
{
    await using var connection = connectionFactory.CreateConnection();
    await connection.OpenAsync();
    var integrity = await connection.ExecuteScalarAsync<string>("PRAGMA integrity_check");
    var foreignKeyViolations = await connection.QueryAsync("PRAGMA foreign_key_check");
    var userVersion = await connection.ExecuteScalarAsync<int>("PRAGMA user_version");
    var tableCount = await connection.ExecuteScalarAsync<int>(
        "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'");
    var keyCount = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM iam_ApiKeys");
    var accounts = (await connection.QueryAsync<string>(
        "SELECT AccountCode FROM iam_ServiceAccounts ORDER BY AccountCode")).ToArray();
    var environments = (await connection.QueryAsync<string>(
        "SELECT EnvironmentCode FROM mst_Environments ORDER BY EnvironmentCode")).ToArray();

    if (integrity != "ok"
        || foreignKeyViolations.Any()
        || userVersion != 1
        || tableCount != 18
        || keyCount != 0
        || !accounts.SequenceEqual(["KLOP_CORE_ADMIN", "KLOP_PLATFORM_APP"])
        || !environments.SequenceEqual(["Development", "Production"]))
    {
        throw new InvalidOperationException(
            $"SQLite validation failed (integrity={integrity}, foreignKeyViolations={foreignKeyViolations.Count()}, " +
            $"userVersion={userVersion}, tables={tableCount}, apiKeys={keyCount}).");
    }

    Console.WriteLine(
        $"Integrity={integrity}; foreignKeyViolations=0; tables={tableCount}; accounts={accounts.Length}; apiKeys=0.");
}

static async Task<string> ComputeSha256Async(string path)
{
    await using var file = File.OpenRead(path);
    var hash = await SHA256.HashDataAsync(file);
    return Convert.ToHexString(hash).ToLowerInvariant();
}

static async Task ProvisionLocalApiKeyAsync(string projectRoot, string accountCode, string[] arguments)
{
    if (accountCode is not ("KLOP_PLATFORM_APP" or "KLOP_CORE_ADMIN"))
    {
        throw new ArgumentException("Only the two seeded KLOP CORE service accounts can be provisioned.");
    }

    var runtimeDatabasePath = Path.GetFullPath(arguments.Length > 3
        ? arguments[3]
        : Path.Combine(projectRoot, "src", "KLOP.Core.Api", "App_Data", "KlopCoreDB.db"));
    var snapshotDirectory = Path.GetFullPath(Path.Combine(projectRoot, "database", "studio"));
    var snapshotRelativePath = Path.GetRelativePath(snapshotDirectory, runtimeDatabasePath);
    if (!snapshotRelativePath.StartsWith("..", StringComparison.Ordinal)
        && !Path.IsPathRooted(snapshotRelativePath))
    {
        throw new InvalidOperationException("Operational credentials must never be written to the design snapshot.");
    }

    if (!File.Exists(runtimeDatabasePath))
    {
        throw new FileNotFoundException(
            "Run the Development API once to initialize its runtime database before provisioning a key.",
            runtimeDatabasePath);
    }

    var expiryDays = arguments.Length > 4
        ? int.Parse(arguments[4], System.Globalization.CultureInfo.InvariantCulture)
        : 90;
    if (expiryDays is < 1 or > 365)
    {
        throw new ArgumentOutOfRangeException(nameof(arguments), "Expiry must be between 1 and 365 days.");
    }

    var keyIdentifier = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    var secret = RandomNumberGenerator.GetBytes(32);
    var encodedSecret = Convert.ToBase64String(secret)
        .TrimEnd('=')
        .Replace('+', '-')
        .Replace('/', '_');
    var presentedKey = $"kcp_{keyIdentifier}_{encodedSecret}";
    var keyHash = SHA256.HashData(secret);
    CryptographicOperations.ZeroMemory(secret);
    var options = new DatabaseProviderOptions(
        DatabaseProvider.Sqlite,
        $"Data Source={runtimeDatabasePath};Foreign Keys=True;Pooling=False");
    var connectionFactory = new CoreDatabaseConnectionFactory(options);
    var queryCatalog = new SqliteNamedQueryCatalog();
    await using var connection = connectionFactory.CreateConnection();
    await connection.OpenAsync();
    var serviceAccountId = await connection.QuerySingleOrDefaultAsync<string>(
        queryCatalog.Get("iam_ServiceAccount_GetActiveByCode.sql"),
        new { AccountCode = accountCode });
    if (serviceAccountId is null)
    {
        throw new InvalidOperationException($"Active service account '{accountCode}' was not found.");
    }

    var now = DateTimeOffset.UtcNow;
    await connection.ExecuteAsync(queryCatalog.Get("iam_ApiKey_Provision.sql"), new
    {
        ApiKeyId = Guid.NewGuid().ToString("D"),
        ServiceAccountId = serviceAccountId,
        KeyIdentifier = keyIdentifier,
        KeyHash = keyHash,
        CreatedAtUtc = now,
        ExpiresAtUtc = now.AddDays(expiryDays),
        Description = "Synthetic local Development credential"
    });

    Console.WriteLine("Save this credential now. It cannot be retrieved again:");
    Console.WriteLine(presentedKey);
}

internal sealed record DatabaseVersionManifest(
    string Database,
    int Version,
    string Snapshot,
    SortedDictionary<string, string> Files);
