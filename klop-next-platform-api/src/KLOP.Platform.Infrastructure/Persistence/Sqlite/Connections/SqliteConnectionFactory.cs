using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace KLOP.Platform.Infrastructure;

public sealed class SqliteConnectionFactory
{
    private const int RuntimeSchemaVersion = 120;
    private const int RegistrationRuntimeSchemaVersion = 121;
    private const string StudioSourceSha256 =
        "c86aefcd447f569f6f4dd519f32aa2fae8f12cbba45d0d446a3fc726ab4140b2";
    private readonly string runtimePath;
    private readonly string studioSourcePath;
    private readonly string connectionString;

    public string RuntimePath => runtimePath;
    public string StudioSourcePath => studioSourcePath;

    public SqliteConnectionFactory(IConfiguration configuration)
        : this(ResolveRuntimePath(configuration), ResolveStudioSourcePath())
    {
    }

    public SqliteConnectionFactory(string runtimePath, string studioSourcePath)
    {
        try
        {
            this.runtimePath = Path.GetFullPath(runtimePath);
            this.studioSourcePath = Path.GetFullPath(studioSourcePath);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or
                                           UnauthorizedAccessException or NotSupportedException)
        {
            throw new InvalidOperationException("The SQLite runtime database path is invalid.");
        }
        ValidatePathsAndSource();
        connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = this.runtimePath,
            Mode = SqliteOpenMode.ReadOnly,
            Cache = SqliteCacheMode.Private,
            ForeignKeys = true,
            DefaultTimeout = 5,
            Pooling = false
        }.ToString();
    }

    public SqliteConnection Open()
    {
        SqliteConnection? connection = null;
        try
        {
            ValidatePathsAndSource();
            connection = new SqliteConnection(connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT
                    (SELECT user_version FROM pragma_user_version) AS SchemaVersion,
                    (SELECT COUNT(*) FROM sqlite_master
                     WHERE type = 'table' AND name IN (
                         'cfg__SystemConfigurations',
                         'mst__OrganizationTypes',
                         'mst__TenantTypes'))
                """;
            using var result = command.ExecuteReader();
            if (!result.Read() ||
                result.GetInt32(0) is not (RuntimeSchemaVersion or RegistrationRuntimeSchemaVersion) ||
                result.GetInt32(1) != 3)
                throw new InvalidOperationException();
            using var foreignKeys = connection.CreateCommand();
            foreignKeys.CommandText = "PRAGMA foreign_keys";
            if (Convert.ToInt32(foreignKeys.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) != 1)
                throw new InvalidOperationException();
            return connection;
        }
        catch (Exception exception) when (exception is SqliteException or IOException or
                                           UnauthorizedAccessException or InvalidOperationException)
        {
            connection?.Dispose();
            throw new InvalidOperationException("The SQLite runtime database is unavailable or invalid.");
        }
    }

    public void ValidateIntegrity()
    {
        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA quick_check";
            command.CommandTimeout = 5;
            if (!string.Equals(command.ExecuteScalar() as string, "ok", StringComparison.Ordinal))
                throw new InvalidOperationException();
        }
        catch (Exception exception) when (exception is SqliteException or InvalidOperationException)
        {
            throw new InvalidOperationException("The SQLite runtime database is unavailable or invalid.");
        }
    }

    public static string ResolveRuntimePath(IConfiguration configuration)
    {
        try
        {
            var sourceRoot = FindSourceRoot();
            var configuredPath = configuration["Database:SQLite:Path"];
            return string.IsNullOrWhiteSpace(configuredPath)
                ? Path.Combine(sourceRoot, "database", "runtime", "KlopPlatform.db")
                : Path.IsPathRooted(configuredPath)
                    ? configuredPath
                    : Path.Combine(sourceRoot, configuredPath);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or
                                           UnauthorizedAccessException or NotSupportedException)
        {
            throw new InvalidOperationException("The SQLite runtime database path is invalid.");
        }
    }

    public static string ResolveStudioSourcePath() =>
        Path.Combine(FindSourceRoot(), "database", "studio", "v1.2", "KlopPlatform.db");

    private static string FindSourceRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            var source = Path.Combine(directory.FullName, "database", "studio", "v1.2", "KlopPlatform.db");
            if (File.Exists(source))
                return directory.FullName;
        }

        throw new InvalidOperationException("The pinned SQLite source database could not be located.");
    }

    private void ValidatePathsAndSource()
    {
        try
        {
            if (string.Equals(runtimePath, studioSourcePath, StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(runtimePath) || !File.Exists(studioSourcePath) ||
                new FileInfo(runtimePath).LinkTarget is not null)
                throw new InvalidOperationException();

            var sourceHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(studioSourcePath)));
            if (!sourceHash.Equals(StudioSourceSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                           CryptographicException or ArgumentException)
        {
            throw new InvalidOperationException("The SQLite runtime database is unavailable or invalid.");
        }
    }
}
