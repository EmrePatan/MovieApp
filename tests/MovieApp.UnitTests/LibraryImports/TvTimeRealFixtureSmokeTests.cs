using System.IO;
using MovieApp.Application.Services.LibraryImports;

namespace MovieApp.UnitTests.LibraryImports;

public sealed class TvTimeRealFixtureSmokeTests
{
    [Fact]
    public void RealTraktAnonymizedGdprZipParses()
    {
        var zipPath = Path.Combine(FindFixturesDir(), "tv-time-gdpr-sample.zip");
        var bytes = File.ReadAllBytes(zipPath);
        var result = ImportFileParser.Parse(
            [new ImportFile("tv-time-gdpr-sample.zip", Convert.ToBase64String(bytes), IsBase64: true)],
            netflixDayFirstHint: false,
            new DateOnly(2026, 11, 29));

        Assert.Equal(ImportSource.TvTime, Assert.Single(result.Sources));
        Assert.True(result.Items.Count >= 10, $"expected >=10 items, got {result.Items.Count}");
        Assert.Contains(result.Items, i => i.Kind == ImportItemKind.Episode && i.Title.Contains("Treason"));
        Assert.Contains(result.Items, i => i.Kind == ImportItemKind.Episode && i.Title.Contains("Halo"));
        Assert.Contains(result.Items, i => i.Kind == ImportItemKind.Show && i.Title == "Legion" && i.Watchlist);
        Assert.Contains(result.Items, i => i.Kind == ImportItemKind.Movie && i.Title == "It" && i.Watched);
        Assert.Contains(result.Items, i => i.Kind == ImportItemKind.Movie && i.Title == "Grimcutty" && i.Watchlist);
    }

    private static string FindFixturesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "LibraryImports", "Fixtures");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            candidate = Path.Combine(dir.FullName, "tests", "MovieApp.UnitTests", "LibraryImports", "Fixtures");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("LibraryImports/Fixtures not found");
    }
}
