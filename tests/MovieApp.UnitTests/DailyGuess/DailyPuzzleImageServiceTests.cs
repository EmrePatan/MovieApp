using System.Net;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MovieApp.Application.Configuration;
using MovieApp.Infrastructure.DailyGuess;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace MovieApp.UnitTests.DailyGuess;

public sealed class DailyPuzzleImageServiceTests
{
    private static readonly Guid MovieId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    [Fact]
    public async Task HardLevel_ErasesFineDetailAndKeepsOnlyBroadColour()
    {
        var handler = new StubHandler(_ => Ok(CheckerboardPng(640, 360, 8)));
        var service = CreateService(handler);

        var uri = await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", level: 1);

        var output = Decode(uri);
        Assert.Equal(480, output.Width);
        Assert.Equal(270, output.Height);
        Assert.True(MeanHorizontalStep(CheckerboardPng(640, 360, 8)) > 20, "the source must be high-contrast");
        Assert.True(MeanHorizontalStep(output) < 10, "the delivered picture must have lost its detail");
    }

    [Fact]
    public async Task EasierLevel_KeepsMoreDetailThanTheHardLevel()
    {
        var handler = new StubHandler(_ => Ok(CheckerboardPng(640, 360, 8)));
        var service = CreateService(handler);

        var hard = Decode(await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", level: 1));
        var easier = Decode(await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", level: 2));

        Assert.True(MeanHorizontalStep(easier) > MeanHorizontalStep(hard));
    }

    [Fact]
    public async Task Output_IsADataUriNotAUrlToTheOriginal()
    {
        var service = CreateService(new StubHandler(_ => Ok(CheckerboardPng(320, 180, 8))));

        var uri = await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", 1);

        Assert.StartsWith("data:image/jpeg;base64,", uri, StringComparison.Ordinal);
        Assert.DoesNotContain("scene.jpg", uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/../secret.jpg")]
    [InlineData("//evil.example/x.jpg")]
    [InlineData("scene.jpg")]
    [InlineData("/scene.jpg?x=1")]
    [InlineData("/sc ene.jpg")]
    [InlineData("")]
    public async Task UnexpectedBackdropPath_IsNeverFetched(string path)
    {
        var handler = new StubHandler(_ => Ok(CheckerboardPng(64, 36, 4)));
        var service = CreateService(handler);

        var uri = await service.GetObscuredSceneAsync(MovieId, path, 1);

        Assert.Null(uri);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task ProviderError_ReturnsNullAndShortCachesTheFailure()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        var service = CreateService(handler);

        Assert.Null(await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", 1));
        Assert.Null(await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", 1));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task NotAnImage_ReturnsNull()
    {
        var handler = new StubHandler(_ => Ok([1, 2, 3, 4, 5, 6, 7, 8]));
        var service = CreateService(handler);

        Assert.Null(await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", 1));
    }

    [Fact]
    public async Task OversizedDownload_ReturnsNull()
    {
        var handler = new StubHandler(_ =>
        {
            var response = Ok(new byte[16]);
            response.Content.Headers.ContentLength = 50 * 1024 * 1024;
            return response;
        });
        var service = CreateService(handler);

        Assert.Null(await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", 1));
    }

    [Fact]
    public async Task SuccessfulRender_IsCachedPerLevel()
    {
        var handler = new StubHandler(_ => Ok(CheckerboardPng(160, 90, 4)));
        var service = CreateService(handler);

        var first = await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", 1);
        var second = await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", 1);
        await service.GetObscuredSceneAsync(MovieId, "/scene.jpg", 2);

        Assert.Equal(first, second);
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task RequestsTheConfiguredCdnWithTheBackdropPath()
    {
        var handler = new StubHandler(_ => Ok(CheckerboardPng(64, 36, 4)));
        var service = CreateService(handler);

        await service.GetObscuredSceneAsync(MovieId, "/abc_DEF-1.jpg", 1);

        Assert.Equal("https://images.test/t/p/w500/abc_DEF-1.jpg", handler.LastUri?.ToString());
    }

    private static DailyPuzzleImageService CreateService(StubHandler handler) =>
        new(
            new HttpClient(handler),
            new MemoryCache(new MemoryCacheOptions()),
            Options.Create(new CatalogShareOptions { ImageCdnBaseUrl = "https://images.test/t/p/w500/" }),
            NullLogger<DailyPuzzleImageService>.Instance);

    private static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    private static byte[] CheckerboardPng(int width, int height, int square)
    {
        using var image = new Image<Rgb24>(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var light = ((x / square) + (y / square)) % 2 == 0;
                image[x, y] = light ? new Rgb24(250, 250, 250) : new Rgb24(5, 5, 5);
            }
        }

        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }

    private static Image<Rgb24> Decode(string? dataUri)
    {
        Assert.NotNull(dataUri);
        var base64 = dataUri[(dataUri.IndexOf(',', StringComparison.Ordinal) + 1)..];
        return Image.Load<Rgb24>(Convert.FromBase64String(base64));
    }

    private static double MeanHorizontalStep(byte[] png)
    {
        using var image = Image.Load<Rgb24>(png);
        return MeanHorizontalStep(image);
    }

    private static double MeanHorizontalStep(Image<Rgb24> image)
    {
        double total = 0;
        var count = 0;
        for (var y = 0; y < image.Height; y += 3)
        {
            for (var x = 1; x < image.Width; x++)
            {
                total += Math.Abs(image[x, y].R - image[x - 1, y].R);
                count++;
            }
        }

        return total / count;
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        public Uri? LastUri { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Calls++;
            LastUri = request.RequestUri;
            return Task.FromResult(respond(request));
        }
    }
}
