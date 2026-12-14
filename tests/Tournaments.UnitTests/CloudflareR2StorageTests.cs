using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SkiaSharp;
using TournamentCreator.WebApi.Services;
using Tournaments.Application.Common.Interfaces;
using Tournaments.Application.Features.Tournaments.CreateTournament;
using Tournaments.Domain.Enums;
using Tournaments.Infrastructure;
using Tournaments.Infrastructure.Services;

namespace Tournaments.UnitTests;

public class CloudflareR2StorageTests
{
    private static FileStorageOptions CreateR2Options() => new()
    {
        Provider = "R2",
        Endpoint = "https://1234567890abcdef.r2.cloudflarestorage.com",
        BucketName = "tsurus-banners",
        AccessKeyId = "test-access-key",
        SecretAccessKey = "test-secret-key",
        PublicBaseUrl = "https://banners.tsurus-cup.pages.dev",
        Region = "auto",
        KeyPrefix = "banners"
    };

    [Fact]
    public async Task S3CompatibleFileStorageService_UploadAsync_ShouldSendSignedPutWithImmutableCacheAndReturnPublicUrl()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var httpClient = new HttpClient(handler);
        var options = Options.Create(CreateR2Options());
        var service = new S3CompatibleFileStorageService(httpClient, options, NullLogger<S3CompatibleFileStorageService>.Instance);

        await using var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake-webp-bytes"));
        var publicUrl = await service.UploadAsync(stream, "banner.webp", "image/webp", CancellationToken.None);

        Assert.StartsWith("https://banners.tsurus-cup.pages.dev/banners/", publicUrl, StringComparison.Ordinal);
        Assert.EndsWith(".webp", publicUrl, StringComparison.Ordinal);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, sent.Method);
        Assert.StartsWith("https://1234567890abcdef.r2.cloudflarestorage.com/tsurus-banners/banners/", sent.RequestUri!.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal("public, max-age=31536000, immutable", sent.CacheControl);
        Assert.Equal("image/webp", sent.ContentType);
        Assert.True(sent.Headers.ContainsKey("x-amz-date"));
        Assert.True(sent.Headers.ContainsKey("x-amz-content-sha256"));
        Assert.True(sent.Headers.TryGetValue("Authorization", out var auth));
        Assert.StartsWith("AWS4-HMAC-SHA256 Credential=test-access-key/", auth, StringComparison.Ordinal);
        Assert.Contains("SignedHeaders=cache-control;content-type;host;x-amz-content-sha256;x-amz-date", auth, StringComparison.Ordinal);
    }

    [Fact]
    public async Task S3CompatibleFileStorageService_DeleteAsync_ShouldSignDeleteForMatchingBaseUrlAndIgnoreOthers()
    {
        var handler = new RecordingHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
        var httpClient = new HttpClient(handler);
        var options = Options.Create(CreateR2Options());
        var service = new S3CompatibleFileStorageService(httpClient, options, NullLogger<S3CompatibleFileStorageService>.Instance);

        await service.DeleteAsync("/uploads/banners/local-only.png", CancellationToken.None);
        Assert.Empty(handler.Requests);

        await service.DeleteAsync("https://banners.tsurus-cup.pages.dev/banners/abc123.webp", CancellationToken.None);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, sent.Method);
        Assert.Equal("https://1234567890abcdef.r2.cloudflarestorage.com/tsurus-banners/banners/abc123.webp", sent.RequestUri!.AbsoluteUri);
        Assert.True(sent.Headers.TryGetValue("Authorization", out var auth));
        Assert.StartsWith("AWS4-HMAC-SHA256 Credential=test-access-key/", auth, StringComparison.Ordinal);
    }

    [Fact]
    public void Validator_ShouldAllowConfiguredR2BaseUrlAndRejectArbitraryDomains()
    {
        var policy = new BannerStoragePolicy(Options.Create(CreateR2Options()));
        var validator = new CreateTournamentValidator(policy);

        var validCmd = new CreateTournamentCommand(
            "Tsurus Cup 2026",
            TournamentType.GroupStageAndPlayoffs,
            PlayoffFormat.DoubleElimination,
            8,
            2,
            SeriesFormat.Bo2,
            SeriesFormat.Bo3,
            SeriesFormat.Bo5,
            true,
            "https://banners.tsurus-cup.pages.dev/banners/abc.webp",
            DateTime.UtcNow.AddDays(1));

        Assert.True(validator.Validate(validCmd).IsValid);
        Assert.True(validator.Validate(validCmd with { BannerUrl = "/uploads/banners/abc.png" }).IsValid);

        Assert.False(validator.Validate(validCmd with { BannerUrl = "https://evil.example.com/banners/abc.webp" }).IsValid);
        Assert.False(validator.Validate(validCmd with { BannerUrl = "https://banners.tsurus-cup.pages.dev/banners/sub/abc.webp" }).IsValid);
        Assert.False(validator.Validate(validCmd with { BannerUrl = "https://banners.tsurus-cup.pages.dev/banners/../secret.webp" }).IsValid);
        Assert.False(validator.Validate(validCmd with { BannerUrl = "https://banners.tsurus-cup.pages.dev/banners/abc.webp?x=1" }).IsValid);
    }

    [Fact]
    public void AddTournamentsInfrastructure_ShouldSelectLocalOrR2StorageBasedOnConfiguration()
    {
        var localConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();

        var localServices = new ServiceCollection();
        localServices.AddLogging();
        localServices.AddTournamentsInfrastructure(localConfig);
        using var localProvider = localServices.BuildServiceProvider();
        using (var scope = localProvider.CreateScope())
        {
            Assert.IsType<LocalFileStorageService>(scope.ServiceProvider.GetRequiredService<IFileStorageService>());
            Assert.Null(scope.ServiceProvider.GetRequiredService<IBannerStoragePolicy>().PublicBaseUrl);
        }

        var r2Config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["R2_ENDPOINT"] = "https://1234567890abcdef.r2.cloudflarestorage.com",
                ["R2_BUCKET_NAME"] = "tsurus-banners",
                ["R2_ACCESS_KEY_ID"] = "ak",
                ["R2_SECRET_ACCESS_KEY"] = "sk",
                ["R2_PUBLIC_BASE_URL"] = "https://banners.tsurus-cup.pages.dev/"
            })
            .Build();

        var r2Services = new ServiceCollection();
        r2Services.AddLogging();
        r2Services.AddTournamentsInfrastructure(r2Config);
        using var r2Provider = r2Services.BuildServiceProvider();
        using (var scope = r2Provider.CreateScope())
        {
            Assert.IsType<S3CompatibleFileStorageService>(scope.ServiceProvider.GetRequiredService<IFileStorageService>());
            Assert.Equal("https://banners.tsurus-cup.pages.dev", scope.ServiceProvider.GetRequiredService<IBannerStoragePolicy>().PublicBaseUrl);
        }
    }

    [Fact]
    public async Task WebpBannerImageOptimizer_ShouldConvertPngToWebp_AndPreserveDimensions()
    {
        using var inputPng = new MemoryStream();
        using (var bitmap = new SKBitmap(960, 300))
        {
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(new SKColor(25, 110, 200, 255));
            }

            using var image = SKImage.FromBitmap(bitmap);
            using var encodedPng = image.Encode(SKEncodedImageFormat.Png, 100);
            encodedPng.SaveTo(inputPng);
        }
        inputPng.Position = 0;

        var optimizer = new WebpBannerImageOptimizer();
        await using var optimized = await optimizer.OptimizeToWebpAsync(inputPng);

        Assert.Equal("banner.webp", optimized.FileName);
        Assert.Equal("image/webp", optimized.ContentType);

        var bytes = optimized.Stream.ToArray();
        Assert.True(bytes.Length > 12);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal("WEBP", Encoding.ASCII.GetString(bytes, 8, 4));

        optimized.Stream.Position = 0;
        using var decoded = SKBitmap.Decode(optimized.Stream);
        Assert.NotNull(decoded);
        Assert.Equal(960, decoded!.Width);
        Assert.Equal(300, decoded.Height);
    }

    [Fact]
    public async Task WebpBannerImageOptimizer_ShouldThrowInvalidDataException_ForCorruptedBytes()
    {
        await using var corrupt = new MemoryStream(Encoding.UTF8.GetBytes("not-a-valid-image-payload"));
        var optimizer = new WebpBannerImageOptimizer();

        await Assert.ThrowsAsync<InvalidDataException>(() => optimizer.OptimizeToWebpAsync(corrupt));
    }

    private sealed record RecordedRequest(
        HttpMethod Method,
        Uri? RequestUri,
        Dictionary<string, string> Headers,
        string? CacheControl,
        string? ContentType);

    private sealed class RecordingHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<RecordedRequest> Requests { get; } = [];

        public RecordingHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.ToDictionary(
                h => h.Key,
                h => string.Join(",", h.Value),
                StringComparer.OrdinalIgnoreCase);

            var cacheControl = request.Headers.TryGetValues("Cache-Control", out var cc)
                ? string.Join(", ", cc)
                : null;
            var contentType = request.Content?.Headers.ContentType?.ToString();

            Requests.Add(new RecordedRequest(request.Method, request.RequestUri, headers, cacheControl, contentType));
            return Task.FromResult(_responder(request));
        }
    }
}
