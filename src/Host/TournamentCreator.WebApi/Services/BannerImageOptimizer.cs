using SkiaSharp;

namespace TournamentCreator.WebApi.Services;

public sealed record OptimizedBannerImage(
    MemoryStream Stream,
    string FileName,
    string ContentType) : IAsyncDisposable, IDisposable
{
    public void Dispose() => Stream.Dispose();
    public ValueTask DisposeAsync() => Stream.DisposeAsync();
}

public interface IBannerImageOptimizer
{
    Task<OptimizedBannerImage> OptimizeToWebpAsync(Stream inputStream, CancellationToken ct = default);
}

/// <summary>
/// Re-codifica banners válidos para WebP de alta qualidade (Quality = 90)
/// via SkiaSharp, removendo metadados EXIF/IPTC/XMP (sanitização anti-polyglot).
/// </summary>
public sealed class WebpBannerImageOptimizer : IBannerImageOptimizer
{
    private const int WebpQuality = 90;

    public Task<OptimizedBannerImage> OptimizeToWebpAsync(Stream inputStream, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (inputStream.CanSeek)
        {
            inputStream.Position = 0;
        }

        using var bitmap = SKBitmap.Decode(inputStream);
        if (bitmap is null)
        {
            throw new InvalidDataException("A imagem enviada está corrompida ou malformada.");
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Webp, WebpQuality);
        if (encoded is null)
        {
            throw new InvalidDataException("Não foi possível converter a imagem para WebP.");
        }

        var outputStream = new MemoryStream();
        encoded.SaveTo(outputStream);
        outputStream.Position = 0;

        return Task.FromResult(new OptimizedBannerImage(outputStream, "banner.webp", "image/webp"));
    }
}
