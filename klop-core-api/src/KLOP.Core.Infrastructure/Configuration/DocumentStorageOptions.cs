namespace KLOP.Core.Infrastructure.Configuration;

public sealed record DocumentStorageOptions(
    string Provider,
    string? LocalRootPath,
    string? BucketName,
    string? Region);
