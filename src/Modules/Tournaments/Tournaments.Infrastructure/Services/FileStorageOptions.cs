using Microsoft.Extensions.Options;
using Tournaments.Application.Common.Interfaces;

namespace Tournaments.Infrastructure.Services;

public class FileStorageOptions
{
    public const string SectionName = "Storage";

    public string Provider { get; set; } = "Local";
    public string Endpoint { get; set; } = string.Empty;
    public string BucketName { get; set; } = string.Empty;
    public string AccessKeyId { get; set; } = string.Empty;
    public string SecretAccessKey { get; set; } = string.Empty;
    public string PublicBaseUrl { get; set; } = string.Empty;
    public string Region { get; set; } = "auto";
    public string KeyPrefix { get; set; } = "banners";

    public bool IsR2Configured =>
        !string.IsNullOrWhiteSpace(Endpoint) &&
        !string.IsNullOrWhiteSpace(BucketName) &&
        !string.IsNullOrWhiteSpace(AccessKeyId) &&
        !string.IsNullOrWhiteSpace(SecretAccessKey) &&
        !string.IsNullOrWhiteSpace(PublicBaseUrl);
}

public sealed class BannerStoragePolicy : IBannerStoragePolicy
{
    private readonly IOptions<FileStorageOptions> _options;

    public BannerStoragePolicy(IOptions<FileStorageOptions> options)
    {
        _options = options;
    }

    public string? PublicBaseUrl =>
        _options.Value.IsR2Configured
            ? _options.Value.PublicBaseUrl.Trim().TrimEnd('/')
            : null;
}
