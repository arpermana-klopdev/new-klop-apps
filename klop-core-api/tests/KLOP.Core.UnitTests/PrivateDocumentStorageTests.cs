using System.Security.Cryptography;
using KLOP.Core.Application.Abstractions.Storage;
using KLOP.Core.Infrastructure.Configuration;
using KLOP.Core.Infrastructure.Storage;

namespace KLOP.Core.UnitTests;

public sealed class PrivateDocumentStorageTests
{
    [Fact]
    public async Task LocalStorageVerifiesContentAndRejectsTraversalReferences()
    {
        var root = Path.Combine(Path.GetTempPath(), $"klop-private-storage-{Guid.NewGuid():N}");
        try
        {
            var storage = new LocalFileObjectStorage(root);
            var reference = storage.CreatePrivateReference(
                "tenant-local",
                Guid.NewGuid().ToString("N"),
                Guid.NewGuid().ToString("N"));
            var content = "%PDF-1.7\nsynthetic"u8.ToArray();
            var hash = Convert.ToHexStringLower(SHA256.HashData(content));

            await storage.PutAsync(reference, new MemoryStream(content), content.Length, hash, default);
            await using var saved = await storage.OpenReadAsync(reference, default);
            Assert.NotNull(saved);
            using var actual = new MemoryStream();
            await saved.CopyToAsync(actual);
            Assert.Equal(content, actual.ToArray());
            var badReference = storage.CreatePrivateReference(
                "tenant-local",
                Guid.NewGuid().ToString("N"),
                Guid.NewGuid().ToString("N"));
            await Assert.ThrowsAsync<InvalidDataException>(() => storage.PutAsync(
                badReference,
                new MemoryStream(content),
                content.Length,
                new string('0', 64),
                default));
            Assert.Null(await storage.OpenReadAsync(badReference, default));
            Assert.Throws<ArgumentException>(() => { _ = storage.OpenReadAsync("../outside", default); });
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task S3AdapterUsesPrivateKeysAndNeverCallsACloudClientForInvalidReferences()
    {
        var fake = new RecordingS3ObjectClient();
        var storage = new S3ObjectStorage(
            fake,
            new DocumentStorageOptions("S3", null, "private-test-bucket", "us-east-1"));
        var reference = storage.CreatePrivateReference(
            "tenant-local",
            Guid.NewGuid().ToString("N"),
            Guid.NewGuid().ToString("N"));

        await storage.PutAsync(reference, new MemoryStream([1, 2, 3]), 3, new string('a', 64), default);
        Assert.Equal("private-test-bucket", fake.BucketName);
        Assert.StartsWith("documents/", fake.Key, StringComparison.Ordinal);
        Assert.DoesNotContain("tenant-local", fake.Key, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>(() => { _ = storage.OpenReadAsync("../outside", default); });
        Assert.Equal(1, fake.PutCount);
        Assert.Equal(0, fake.ReadCount);
    }

    private sealed class RecordingS3ObjectClient : IS3ObjectClient
    {
        public string? BucketName { get; private set; }
        public string? Key { get; private set; }
        public int PutCount { get; private set; }
        public int ReadCount { get; private set; }

        public Task PutAsync(
            string bucketName,
            string key,
            Stream content,
            long contentLength,
            string sha256,
            CancellationToken cancellationToken)
        {
            BucketName = bucketName;
            Key = key;
            PutCount++;
            return Task.CompletedTask;
        }

        public Task<Stream?> OpenReadAsync(string bucketName, string key, CancellationToken cancellationToken)
        {
            ReadCount++;
            return Task.FromResult<Stream?>(null);
        }

        public Task DeleteAsync(string bucketName, string key, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
