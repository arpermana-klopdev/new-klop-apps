using Amazon.S3;
using Amazon.S3.Model;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using KLOP.Core.Application.Abstractions.Storage;
using KLOP.Core.Infrastructure.Configuration;

namespace KLOP.Core.Infrastructure.Storage;

public interface IS3ObjectClient
{
    Task PutAsync(
        string bucketName,
        string key,
        Stream content,
        long contentLength,
        string sha256,
        CancellationToken cancellationToken);

    Task<Stream?> OpenReadAsync(string bucketName, string key, CancellationToken cancellationToken);

    Task DeleteAsync(string bucketName, string key, CancellationToken cancellationToken);
}

public sealed class AwsS3ObjectClient(IAmazonS3 client) : IS3ObjectClient
{
    public async Task PutAsync(
        string bucketName,
        string key,
        Stream content,
        long contentLength,
        string sha256,
        CancellationToken cancellationToken)
    {
        try
        {
            var metadata = await client.GetObjectMetadataAsync(bucketName, key, cancellationToken);
            var existingHash = metadata.Metadata["x-amz-meta-sha256"];
            if (metadata.ContentLength != contentLength
                || !string.Equals(existingHash, sha256, StringComparison.Ordinal))
            {
                throw new IOException("An immutable document object already exists with different content.");
            }

            return;
        }
        catch (AmazonS3Exception exception) when (
            exception.StatusCode == System.Net.HttpStatusCode.NotFound
            || exception.ErrorCode == "NoSuchKey")
        {
        }

        if (!content.CanSeek)
        {
            throw new InvalidDataException("S3 document uploads require a rewindable bounded stream.");
        }

        var startPosition = content.Position;
        var actualHash = await SHA256.HashDataAsync(content, cancellationToken);
        var actualLength = content.Position - startPosition;
        content.Position = startPosition;
        if (actualLength != contentLength
            || sha256.Length != 64
            || !sha256.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f')
            || !CryptographicOperations.FixedTimeEquals(actualHash, Convert.FromHexString(sha256)))
        {
            throw new InvalidDataException("S3 document content did not match its verified metadata.");
        }

        var request = new PutObjectRequest
        {
            BucketName = bucketName,
            Key = key,
            InputStream = content,
            AutoCloseStream = false,
            CannedACL = S3CannedACL.Private,
            ServerSideEncryptionMethod = ServerSideEncryptionMethod.AES256
        };
        request.Headers.ContentLength = contentLength;
        request.Metadata["sha256"] = sha256;
        await client.PutObjectAsync(request, cancellationToken);
    }

    public async Task<Stream?> OpenReadAsync(
        string bucketName,
        string key,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.GetObjectAsync(bucketName, key, cancellationToken);
            return new ResponseOwnedStream(response);
        }
        catch (AmazonS3Exception exception) when (
            exception.StatusCode == System.Net.HttpStatusCode.NotFound
            || exception.ErrorCode == "NoSuchKey")
        {
            return null;
        }
    }

    public async Task DeleteAsync(string bucketName, string key, CancellationToken cancellationToken)
    {
        await client.DeleteObjectAsync(bucketName, key, cancellationToken);
    }

    private sealed class ResponseOwnedStream(GetObjectResponse response) : Stream
    {
        public override bool CanRead => response.ResponseStream.CanRead;
        public override bool CanSeek => response.ResponseStream.CanSeek;
        public override bool CanWrite => false;
        public override long Length => response.ResponseStream.Length;
        public override long Position
        {
            get => response.ResponseStream.Position;
            set => response.ResponseStream.Position = value;
        }

        public override void Flush() => response.ResponseStream.Flush();
        public override int Read(byte[] buffer, int offset, int count) =>
            response.ResponseStream.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default) =>
            response.ResponseStream.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) =>
            response.ResponseStream.Seek(offset, origin);
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                response.Dispose();
            }

            base.Dispose(disposing);
        }

        public override ValueTask DisposeAsync()
        {
            response.Dispose();
            GC.SuppressFinalize(this);
            return ValueTask.CompletedTask;
        }
    }
}

public sealed partial class S3ObjectStorage(
    IS3ObjectClient client,
    DocumentStorageOptions options) : IObjectStorage
{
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

    public Task PutAsync(
        string privateReference,
        Stream content,
        long contentLength,
        string sha256,
        CancellationToken cancellationToken)
    {
        return client.PutAsync(
            GetBucket(),
            GetKey(privateReference),
            content,
            contentLength,
            sha256,
            cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(string privateReference, CancellationToken cancellationToken)
    {
        return client.OpenReadAsync(GetBucket(), GetKey(privateReference), cancellationToken);
    }

    public Task DeleteAsync(string privateReference, CancellationToken cancellationToken)
    {
        return client.DeleteAsync(GetBucket(), GetKey(privateReference), cancellationToken);
    }

    private string GetBucket() =>
        !string.IsNullOrWhiteSpace(options.BucketName)
            ? options.BucketName
            : throw new InvalidOperationException("The private document storage bucket is not configured.");

    private static string GetKey(string privateReference)
    {
        if (!PrivateReferencePattern().IsMatch(privateReference))
        {
            throw new ArgumentException("Private object reference is invalid.", nameof(privateReference));
        }

        return $"documents/{privateReference}";
    }

    [GeneratedRegex("^[a-f0-9]{64}/[a-f0-9]{32}/[a-f0-9]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex PrivateReferencePattern();
}
