using MovieApp.Infrastructure.Social;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace MovieApp.UnitTests.Identity;

public sealed class PublicProfileOgImageRendererTests
{
    private static byte[] SolidPng(int width, int height, Rgba32 color)
    {
        using var image = new Image<Rgba32>(width, height, color);
        using var stream = new MemoryStream();
        image.SaveAsPng(stream);
        return stream.ToArray();
    }

    [Fact]
    public void ComposeWithoutAvatarOrPostersStillProducesTheCard()
    {
        var png = PublicProfileOgImageRenderer.Compose(null, []);

        using var image = Image.Load<Rgba32>(png);
        Assert.Equal(1200, image.Width);
        Assert.Equal(630, image.Height);
        // Gold bar along the bottom edge, brand background above it.
        Assert.Equal(new Rgba32(196, 163, 90), image[600, 625]);
        Assert.Equal(new Rgba32(5, 5, 8), image[5, 5]);
    }

    [Fact]
    public void ComposePlacesPostersAndAvatar()
    {
        var avatar = SolidPng(64, 64, new Rgba32(200, 20, 20));
        var posters = new List<byte[]>
        {
            SolidPng(100, 150, new Rgba32(10, 200, 10)),
            SolidPng(100, 150, new Rgba32(10, 10, 200)),
        };

        var png = PublicProfileOgImageRenderer.Compose(avatar, posters);

        using var image = Image.Load<Rgba32>(png);
        Assert.Equal(new Rgba32(200, 20, 20), image[200, 315]); // avatar centre
        Assert.Equal(new Rgba32(10, 200, 10), image[500, 315]); // first poster
        Assert.Equal(new Rgba32(10, 10, 200), image[760, 315]); // second poster
        Assert.Equal(new Rgba32(5, 5, 8), image[1150, 315]); // no third poster
    }

    [Fact]
    public void ComposeIgnoresUndecodableImages()
    {
        var garbage = new byte[] { 1, 2, 3, 4, 5 };

        var png = PublicProfileOgImageRenderer.Compose(garbage, [garbage, SolidPng(10, 15, new Rgba32(1, 2, 3))]);

        using var image = Image.Load<Rgba32>(png);
        Assert.Equal(1200, image.Width);
        Assert.Equal(new Rgba32(1, 2, 3), image[500, 315]);
    }

    [Theory]
    [InlineData("https://image.tmdb.org/t/p/w500/a.jpg", true)]
    [InlineData("https://cdn.example.com/avatar.png", true)]
    [InlineData("http://image.tmdb.org/t/p/w500/a.jpg", false)]
    [InlineData("https://localhost/a.png", false)]
    [InlineData("https://127.0.0.1/a.png", false)]
    [InlineData("https://169.254.169.254/latest/meta-data", false)]
    [InlineData("https://[::1]/a.png", false)]
    [InlineData("https://printer.local/a.png", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("not a url", false)]
    [InlineData(null, false)]
    public void OnlyPublicHttpsHostsAreFetched(string? url, bool expected)
    {
        Assert.Equal(expected, PublicProfileOgImageRenderer.IsSafeRemoteUrl(url));
    }
}
