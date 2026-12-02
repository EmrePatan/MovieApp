using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.CatalogShare;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace MovieApp.Infrastructure.Social;

/// <summary>
/// Draws the profile link-preview card: avatar ring plus up to three posters on the brand background.
/// It deliberately draws no text (that would need a font package); the name, handle and counts
/// travel in the og:title / og:description tags next to the image.
/// </summary>
public sealed class PublicProfileOgImageRenderer(
    IHttpClientFactory httpClientFactory,
    IMemoryCache cache,
    IOptions<CatalogShareOptions> catalogShareOptions,
    ILogger<PublicProfileOgImageRenderer> logger) : IPublicProfileOgImageRenderer
{
    internal const int Width = 1200;
    internal const int Height = 630;
    private const int MaxPosters = 3;
    private const int MaxDownloadBytes = 3 * 1024 * 1024;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(10);
    private static readonly Rgba32 Background = new(5, 5, 8);
    private static readonly Rgba32 Gold = new(196, 163, 90);
    private static readonly Rgba32 Surface = new(20, 20, 28);

    private static readonly Action<ILogger, string, string, Exception?> LogFetchFailed =
        LoggerMessage.Define<string, string>(
            LogLevel.Warning,
            new EventId(1, nameof(LogFetchFailed)),
            "Profile OG image source could not be fetched ({Host}): {Reason}");

    public async Task<byte[]> RenderPngAsync(PublicProfilePageModel model, CancellationToken cancellationToken = default)
    {
        var posterUrls = model.Shelves
            .SelectMany(shelf => shelf.Items)
            .Select(item => ResolvePosterUrl(item.PosterPath))
            .Where(url => url is not null)
            .Cast<string>()
            .Distinct(StringComparer.Ordinal)
            .Take(MaxPosters)
            .ToList();
        var avatarUrl = IsSafeRemoteUrl(model.AvatarUrl) ? model.AvatarUrl : null;

        var cacheKey = "og-profile:" + model.Handle + ":" + avatarUrl + ":" + string.Join('|', posterUrls);
        if (cache.TryGetValue(cacheKey, out byte[]? cached) && cached is not null)
        {
            return cached;
        }

        var avatarTask = DownloadAsync(avatarUrl, cancellationToken);
        var posterTasks = posterUrls.Select(url => DownloadAsync(url, cancellationToken)).ToList();
        var avatarBytes = await avatarTask;
        var posterBytes = (await Task.WhenAll(posterTasks)).Where(bytes => bytes is not null).Cast<byte[]>().ToList();

        var png = Compose(avatarBytes, posterBytes);
        cache.Set(cacheKey, png, CacheTtl);
        return png;
    }

    internal static byte[] Compose(byte[]? avatarBytes, IReadOnlyList<byte[]> posterBytes)
    {
        using var canvas = new Image<Rgba32>(Width, Height, Background);

        var avatarSize = posterBytes.Count > 0 ? 240 : 320;
        var avatarX = posterBytes.Count > 0 ? 80 : (Width - avatarSize) / 2;
        var avatarY = (Height - avatarSize) / 2;
        using (var avatar = BuildAvatar(avatarBytes, avatarSize))
        {
            canvas.Mutate(ctx => ctx.DrawImage(avatar, new Point(avatarX, avatarY), 1f));
        }

        const int posterWidth = 240;
        const int posterHeight = 360;
        const int gap = 20;
        var left = 400;
        var top = (Height - posterHeight) / 2;
        foreach (var bytes in posterBytes.Take(MaxPosters))
        {
            using var poster = TryLoad(bytes);
            if (poster is null)
            {
                continue;
            }

            poster.Mutate(ctx => ctx.Resize(new ResizeOptions
            {
                Size = new Size(posterWidth, posterHeight),
                Mode = ResizeMode.Crop,
            }));
            canvas.Mutate(ctx => ctx.DrawImage(poster, new Point(left, top), 1f));
            left += posterWidth + gap;
        }

        using var bar = new Image<Rgba32>(Width, 10, Gold);
        canvas.Mutate(ctx => ctx.DrawImage(bar, new Point(0, Height - 10), 1f));

        using var stream = new MemoryStream();
        canvas.Save(stream, new PngEncoder { CompressionLevel = PngCompressionLevel.BestCompression });
        return stream.ToArray();
    }

    private static Image<Rgba32> BuildAvatar(byte[]? avatarBytes, int size)
    {
        const int ring = 8;
        var inner = size - ring * 2;
        using var source = avatarBytes is null ? null : TryLoad(avatarBytes);
        using var face = source is null
            ? new Image<Rgba32>(inner, inner, Surface)
            : source.Clone(ctx => ctx.Resize(new ResizeOptions { Size = new Size(inner, inner), Mode = ResizeMode.Crop }));
        if (source is null)
        {
            DrawSilhouette(face);
        }

        MaskToCircle(face);

        var result = new Image<Rgba32>(size, size, Gold);
        MaskToCircle(result);
        result.Mutate(ctx => ctx.DrawImage(face, new Point(ring, ring), 1f));
        return result;
    }

    /// <summary>Neutral head-and-shoulders placeholder for members without an avatar (no text, so no font needed).</summary>
    private static void DrawSilhouette(Image<Rgba32> image)
    {
        var size = (float)image.Width;
        var tint = new Rgba32(58, 58, 74);
        var headX = size * 0.5f;
        var headY = size * 0.38f;
        var headRadius = size * 0.17f;
        var bodyY = size * 0.98f;
        var bodyRadiusX = size * 0.36f;
        var bodyRadiusY = size * 0.34f;
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (var x = 0; x < row.Length; x++)
                {
                    var hx = x + 0.5f - headX;
                    var hy = y + 0.5f - headY;
                    var bx = (x + 0.5f - headX) / bodyRadiusX;
                    var by = (y + 0.5f - bodyY) / bodyRadiusY;
                    if (hx * hx + hy * hy <= headRadius * headRadius || bx * bx + by * by <= 1f)
                    {
                        row[x] = tint;
                    }
                }
            }
        });
    }

    private static void MaskToCircle(Image<Rgba32> image)
    {
        var radius = image.Width / 2f;
        image.ProcessPixelRows(accessor =>
        {
            for (var y = 0; y < accessor.Height; y++)
            {
                var row = accessor.GetRowSpan(y);
                for (var x = 0; x < row.Length; x++)
                {
                    var dx = x + 0.5f - radius;
                    var dy = y + 0.5f - radius;
                    var distance = MathF.Sqrt(dx * dx + dy * dy);
                    if (distance >= radius)
                    {
                        row[x] = default;
                    }
                    else if (distance > radius - 1f)
                    {
                        row[x].A = (byte)(row[x].A * (radius - distance));
                    }
                }
            }
        });
    }

    private static Image<Rgba32>? TryLoad(byte[] bytes)
    {
        try
        {
            return Image.Load<Rgba32>(bytes);
        }
        catch (Exception exception) when (exception is UnknownImageFormatException or InvalidImageContentException or NotSupportedException)
        {
            return null;
        }
    }

    private async Task<byte[]?> DownloadAsync(string? url, CancellationToken cancellationToken)
    {
        if (url is null)
        {
            return null;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            using var client = httpClientFactory.CreateClient(nameof(PublicProfileOgImageRenderer));
            using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxDownloadBytes)
            {
                return null;
            }

            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while ((read = await body.ReadAsync(chunk, timeout.Token)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxDownloadBytes)
                {
                    return null;
                }
            }

            return buffer.ToArray();
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                LogFetchFailed(logger, SafeHost(url), exception.GetType().Name, null);
            }

            return null;
        }
    }

    private string? ResolvePosterUrl(string? posterPath)
    {
        if (string.IsNullOrWhiteSpace(posterPath))
        {
            return null;
        }

        if (posterPath.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            return IsSafeRemoteUrl(posterPath) ? posterPath : null;
        }

        var path = posterPath.StartsWith('/') ? posterPath : "/" + posterPath;
        var url = catalogShareOptions.Value.ImageCdnBaseUrl.TrimEnd('/') + path;
        return IsSafeRemoteUrl(url) ? url : null;
    }

    /// <summary>https only, no IP literals, no localhost: image sources come from the database, never from the visitor.</summary>
    internal static bool IsSafeRemoteUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.HostNameType == UriHostNameType.Dns
        && !uri.IsLoopback
        && !uri.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase)
        && !uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase);

    private static string SafeHost(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : "unknown";
}
