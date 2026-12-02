using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Application.Services.DailyGuess;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Processing;

namespace MovieApp.Infrastructure.DailyGuess;

/// <summary>
/// Fetches the film's backdrop and shrinks it to a handful of pixels before sending it on, so the clear
/// picture never reaches the player. Blurring in the browser would not do: the original file would still be
/// one "view source" away.
/// </summary>
public sealed partial class DailyPuzzleImageService(
    HttpClient httpClient,
    IMemoryCache cache,
    IOptions<CatalogShareOptions> catalogShareOptions,
    ILogger<DailyPuzzleImageService> logger) : IDailyPuzzleImageService
{
    private const int OutputWidth = 480;
    private const int MaxSourceBytes = 4 * 1024 * 1024;
    private const int JpegQuality = 60;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromHours(36);
    private static readonly TimeSpan FailureCacheDuration = TimeSpan.FromSeconds(30);

    // A backdrop path from TMDB is a slash and a short token. Anything else is not appended to a URL.
    [GeneratedRegex(@"^/[A-Za-z0-9_-]{1,64}\.(jpg|jpeg|png)$", RegexOptions.CultureInvariant)]
    private static partial Regex BackdropPathPattern();

    public async Task<string?> GetObscuredSceneAsync(
        Guid movieId,
        string backdropPath,
        int level,
        CancellationToken cancellationToken = default)
    {
        if (!BackdropPathPattern().IsMatch(backdropPath))
        {
            return null;
        }

        var cacheKey = $"daily-guess-scene:{movieId:N}:{backdropPath}:{level}";
        if (cache.TryGetValue(cacheKey, out string? cached))
        {
            return cached;
        }

        string? dataUri = null;
        try
        {
            dataUri = await RenderAsync(backdropPath, level, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException
                                              or UnknownImageFormatException or InvalidImageContentException
                                              or NotSupportedException or InvalidOperationException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            DailyPuzzleImageLogMessages.LogRenderFailed(logger, movieId, exception);
        }

        cache.Set(cacheKey, dataUri, dataUri is null ? FailureCacheDuration : CacheDuration);
        return dataUri;
    }

    private async Task<string?> RenderAsync(string backdropPath, int level, CancellationToken cancellationToken)
    {
        var baseUrl = catalogShareOptions.Value.ImageCdnBaseUrl.TrimEnd('/');
        using var response = await httpClient.GetAsync(
            $"{baseUrl}{backdropPath}",
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        if (response.Content.Headers.ContentLength is > MaxSourceBytes)
        {
            return null;
        }

        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        await CopyLimitedAsync(source, buffer, cancellationToken);
        buffer.Position = 0;

        using var image = await Image.LoadAsync(new DecoderOptions { MaxFrames = 1 }, buffer, cancellationToken);
        var (pixelWidth, blurRadius) = level <= 1 ? (20, 10f) : (64, 5f);

        // Both sizes are worked out from the real aspect ratio, so shrinking to a few pixels and growing back
        // does not squash the picture.
        var pixelHeight = Math.Max(1, (int)Math.Round(image.Height * (double)pixelWidth / image.Width));
        var outputHeight = Math.Max(1, (int)Math.Round(image.Height * (double)OutputWidth / image.Width));

        image.Mutate(context => context
            .Resize(pixelWidth, pixelHeight, KnownResamplers.Box)
            .Resize(OutputWidth, outputHeight, KnownResamplers.Triangle)
            .GaussianBlur(blurRadius));

        using var output = new MemoryStream();
        await image.SaveAsJpegAsync(output, new JpegEncoder { Quality = JpegQuality }, cancellationToken);
        return $"data:image/jpeg;base64,{Convert.ToBase64String(output.ToArray())}";
    }

    private static async Task CopyLimitedAsync(Stream source, Stream destination, CancellationToken cancellationToken)
    {
        var chunk = new byte[16 * 1024];
        var total = 0;
        int read;
        while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > MaxSourceBytes)
            {
                throw new InvalidOperationException("Source image is larger than allowed.");
            }

            await destination.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }
    }
}

internal static partial class DailyPuzzleImageLogMessages
{
    [LoggerMessage(
        EventId = 1,
        Level = LogLevel.Warning,
        Message = "Could not render the daily puzzle scene for movie {MovieId}.")]
    internal static partial void LogRenderFailed(ILogger logger, Guid movieId, Exception exception);
}
