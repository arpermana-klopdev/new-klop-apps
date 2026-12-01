using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using KLOP.Core.Application.Abstractions.Storage;

namespace KLOP.Core.Infrastructure.Storage;

public sealed partial class LocalFileObjectStorage : IObjectStorage
{
    private readonly string _rootPath;

    public LocalFileObjectStorage(string rootPath)
    {
        _rootPath = Path.GetFullPath(rootPath);
        Directory.CreateDirectory(_rootPath);
    }

    public string CreatePrivateReference(string tenantReference, string documentId, string documentVersionId)
    {
        if (!Guid.TryParseExact(documentId, "N", out _)
            || !Guid.TryParseExact(documentVersionId, "N", out _))
        {
            throw new ArgumentException("Opaque document identifiers are invalid.");
        }

        var tenantDigest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(tenantReference)));
        return $"{tenantDigest}/{documentId}/{documentVersionId}";
    }

    public async Task PutAsync(
        string privateReference,
        Stream content,
        long contentLength,
        string sha256,
        CancellationToken cancellationToken)
    {
        var target = ResolvePath(privateReference);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if (File.Exists(target))
        {
            await VerifyExistingAsync(target, contentLength, sha256, cancellationToken);
            return;
        }

        var temporary = $"{target}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var destination = new FileStream(
                temporary,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[81920];
                long copied = 0;
                int read;
                while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    copied += read;
                    hash.AppendData(buffer, 0, read);
                    await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }

                var actualHash = Convert.ToHexStringLower(hash.GetHashAndReset());
                if (copied != contentLength || !CryptographicOperations.FixedTimeEquals(
                        Convert.FromHexString(actualHash),
                        Convert.FromHexString(sha256)))
                {
                    throw new InvalidDataException("Stored document content did not match its verified metadata.");
                }
            }

            try
            {
                File.Move(temporary, target);
            }
            catch (IOException) when (File.Exists(target))
            {
                await VerifyExistingAsync(target, contentLength, sha256, cancellationToken);
            }
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    public Task<Stream?> OpenReadAsync(string privateReference, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ResolvePath(privateReference);
        Stream? stream = File.Exists(path)
            ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous)
            : null;
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string privateReference, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ResolvePath(privateReference);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        return Task.CompletedTask;
    }

    private string ResolvePath(string privateReference)
    {
        if (!PrivateReferencePattern().IsMatch(privateReference))
        {
            throw new ArgumentException("Private object reference is invalid.", nameof(privateReference));
        }

        var path = Path.GetFullPath(
            privateReference.Replace('/', Path.DirectorySeparatorChar),
            _rootPath);
        var rootPrefix = _rootPath.EndsWith(Path.DirectorySeparatorChar)
            ? _rootPath
            : _rootPath + Path.DirectorySeparatorChar;
        if (!path.StartsWith(rootPrefix, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal))
        {
            throw new ArgumentException("Private object reference is outside the configured storage root.");
        }

        return path;
    }

    private static async Task VerifyExistingAsync(
        string path,
        long expectedLength,
        string expectedSha256,
        CancellationToken cancellationToken)
    {
        var file = new FileInfo(path);
        if (file.Length != expectedLength)
        {
            throw new IOException("An immutable document object already exists with different content.");
        }

        await using var stream = file.OpenRead();
        var actualHash = await SHA256.HashDataAsync(stream, cancellationToken);
        if (!CryptographicOperations.FixedTimeEquals(actualHash, Convert.FromHexString(expectedSha256)))
        {
            throw new IOException("An immutable document object already exists with different content.");
        }
    }

    [GeneratedRegex("^[a-f0-9]{64}/[a-f0-9]{32}/[a-f0-9]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex PrivateReferencePattern();
}
