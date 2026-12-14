using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Tournaments.Application.Common.Interfaces;

namespace Tournaments.Infrastructure.Services;

/// <summary>
/// Implementação de armazenamento compatível com S3 (Cloudflare R2) usando assinatura AWS SigV4 pura em .NET.
/// </summary>
public class S3CompatibleFileStorageService : IFileStorageService
{
    private const string CacheControlValue = "public, max-age=31536000, immutable";
    private const string EmptySha256Hex = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    private readonly HttpClient _httpClient;
    private readonly FileStorageOptions _options;
    private readonly ILogger<S3CompatibleFileStorageService> _logger;

    public S3CompatibleFileStorageService(
        HttpClient httpClient,
        IOptions<FileStorageOptions> options,
        ILogger<S3CompatibleFileStorageService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> UploadAsync(
        Stream stream,
        string originalFileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        if (!_options.IsR2Configured)
        {
            throw new InvalidOperationException("Armazenamento Cloudflare R2 não está configurado.");
        }

        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        ReadOnlyMemory<byte> payload = buffer.TryGetBuffer(out var segment)
            ? segment
            : buffer.ToArray();

        var extension = Path.GetExtension(originalFileName).ToLowerInvariant();
        var prefix = NormalizePrefix(_options.KeyPrefix);
        var objectKey = $"{prefix}/{Guid.NewGuid():N}{extension}";

        var effectiveContentType = string.IsNullOrWhiteSpace(contentType)
            ? ResolveContentType(extension)
            : contentType.Trim();

        var requestUri = BuildObjectUri(objectKey);
        var payloadHashHex = ComputeSha256Hex(payload.Span);
        var utcNow = DateTime.UtcNow;

        using var request = new HttpRequestMessage(HttpMethod.Put, requestUri)
        {
            Content = new ReadOnlyMemoryContent(payload)
        };
        request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(effectiveContentType);
        request.Headers.TryAddWithoutValidation("Cache-Control", CacheControlValue);

        var headersToSign = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["cache-control"] = CacheControlValue,
            ["content-type"] = effectiveContentType,
            ["host"] = requestUri.Authority,
            ["x-amz-content-sha256"] = payloadHashHex,
            ["x-amz-date"] = utcNow.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture)
        };

        SignRequest(request, HttpMethod.Put, requestUri, headersToSign, payloadHashHex, utcNow);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            _logger.LogError(
                "Falha ao enviar banner '{ObjectKey}' para o storage R2. Status: {StatusCode}. Detalhes: {ErrorBody}",
                objectKey,
                (int)response.StatusCode,
                errorBody);
            response.EnsureSuccessStatusCode();
        }

        var publicUrl = $"{_options.PublicBaseUrl.Trim().TrimEnd('/')}/{objectKey}";
        _logger.LogInformation("Banner enviado com sucesso para o storage R2: {PublicUrl}", publicUrl);
        return publicUrl;
    }

    public async Task DeleteAsync(string fileUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(fileUrl) || !_options.IsR2Configured)
            return;

        var basePrefix = _options.PublicBaseUrl.Trim().TrimEnd('/') + "/";
        var trimmedUrl = fileUrl.Trim();
        if (!trimmedUrl.StartsWith(basePrefix, StringComparison.OrdinalIgnoreCase))
            return;

        var objectKey = trimmedUrl[basePrefix.Length..].TrimStart('/');
        if (string.IsNullOrWhiteSpace(objectKey))
            return;

        try
        {
            var requestUri = BuildObjectUri(objectKey);
            var utcNow = DateTime.UtcNow;

            using var request = new HttpRequestMessage(HttpMethod.Delete, requestUri);
            var headersToSign = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["host"] = requestUri.Authority,
                ["x-amz-content-sha256"] = EmptySha256Hex,
                ["x-amz-date"] = utcNow.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture)
            };

            SignRequest(request, HttpMethod.Delete, requestUri, headersToSign, EmptySha256Hex, utcNow);

            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.NotFound)
            {
                _logger.LogWarning(
                    "Falha ao remover objeto '{ObjectKey}' do storage R2. Status: {StatusCode}",
                    objectKey,
                    (int)response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Erro ao remover banner '{ObjectKey}' do storage R2: {Message}", objectKey, ex.Message);
        }
    }

    private Uri BuildObjectUri(string objectKey)
    {
        var endpoint = _options.Endpoint.Trim().TrimEnd('/');
        var bucket = _options.BucketName.Trim().Trim('/');
        return new Uri($"{endpoint}/{bucket}/{objectKey}");
    }

    private void SignRequest(
        HttpRequestMessage request,
        HttpMethod method,
        Uri requestUri,
        SortedDictionary<string, string> headersToSign,
        string payloadHashHex,
        DateTime utcNow)
    {
        var dateStamp = utcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var amzDate = utcNow.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        var region = string.IsNullOrWhiteSpace(_options.Region) ? "auto" : _options.Region.Trim();

        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHashHex);
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);

        var canonicalUri = BuildCanonicalUri(requestUri.AbsolutePath);
        var canonicalHeaders = new StringBuilder();
        foreach (var kvp in headersToSign)
        {
            canonicalHeaders.Append(kvp.Key).Append(':').Append(kvp.Value.Trim()).Append('\n');
        }

        var signedHeaders = string.Join(";", headersToSign.Keys);
        var canonicalRequest = string.Join('\n',
            method.Method.ToUpperInvariant(),
            canonicalUri,
            string.Empty,
            canonicalHeaders.ToString(),
            signedHeaders,
            payloadHashHex);

        var credentialScope = $"{dateStamp}/{region}/s3/aws4_request";
        var stringToSign = string.Join('\n',
            "AWS4-HMAC-SHA256",
            amzDate,
            credentialScope,
            ComputeSha256Hex(Encoding.UTF8.GetBytes(canonicalRequest)));

        var signingKey = DeriveSigningKey(_options.SecretAccessKey.Trim(), dateStamp, region, "s3");
        var signature = Convert.ToHexString(HMACSHA256.HashData(signingKey, Encoding.UTF8.GetBytes(stringToSign)))
            .ToLowerInvariant();

        var authorization = $"AWS4-HMAC-SHA256 Credential={_options.AccessKeyId.Trim()}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
    }

    private static string BuildCanonicalUri(string absolutePath)
    {
        if (string.IsNullOrEmpty(absolutePath))
            return "/";

        var segments = absolutePath.Split('/');
        return string.Join("/", segments.Select(s => Uri.EscapeDataString(Uri.UnescapeDataString(s))));
    }

    private static byte[] DeriveSigningKey(string secretKey, string dateStamp, string region, string service)
    {
        var kSecret = Encoding.UTF8.GetBytes($"AWS4{secretKey}");
        var kDate = HMACSHA256.HashData(kSecret, Encoding.UTF8.GetBytes(dateStamp));
        var kRegion = HMACSHA256.HashData(kDate, Encoding.UTF8.GetBytes(region));
        var kService = HMACSHA256.HashData(kRegion, Encoding.UTF8.GetBytes(service));
        return HMACSHA256.HashData(kService, Encoding.UTF8.GetBytes("aws4_request"));
    }

    private static string ComputeSha256Hex(ReadOnlySpan<byte> data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static string NormalizePrefix(string? prefix)
    {
        var clean = (prefix ?? string.Empty).Trim().Trim('/');
        return string.IsNullOrWhiteSpace(clean) ? "banners" : clean;
    }

    private static string ResolveContentType(string extension) => extension switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg"
    };
}
