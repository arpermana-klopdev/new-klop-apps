using System.Reflection;

namespace KLOP.Core.Infrastructure.Persistence;

public sealed class SqliteNamedQueryCatalog
{
    private const string ResourcePrefix = "KLOP.Core.Infrastructure.SqlQueries.";
    private readonly Assembly _assembly = typeof(SqliteNamedQueryCatalog).Assembly;

    public string Get(string queryFileName)
    {
        if (Path.GetFileName(queryFileName) != queryFileName
            || !queryFileName.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A named SQL query file name is required.", nameof(queryFileName));
        }

        var matchingName = _assembly.GetManifestResourceNames().SingleOrDefault(
            name => string.Equals(name, ResourcePrefix + queryFileName, StringComparison.Ordinal));
        if (matchingName is null)
        {
            throw new InvalidOperationException($"The SQLite query resource '{queryFileName}' was not found.");
        }

        using var stream = _assembly.GetManifestResourceStream(matchingName)
            ?? throw new InvalidOperationException($"The SQLite query resource '{queryFileName}' could not be opened.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
