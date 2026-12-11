using System.Text.Json;
using MovieApp.Application.Services.AwardLeague;
using MovieApp.Infrastructure.AwardLeague;

namespace MovieApp.UnitTests.AwardLeague;

/// <summary>The event files shipped with tools/AwardOps must apply as they are.</summary>
public sealed class AwardSeedEventTests
{
    public static TheoryData<string> Files => new() { "oscars-2027.json", "golden-globes-2027.json", "bafta-2027.json" };

    [Theory]
    [MemberData(nameof(Files))]
    public void SeedFileIsAValidDefinition(string file)
    {
        var path = Path.Combine(RepositoryRoot(), "tools", "AwardOps", "events", file);
        var definition = JsonSerializer.Deserialize<AwardEventDefinition>(File.ReadAllText(path), AwardDefinitionJson.Options)!;

        Assert.Equal(Path.GetFileNameWithoutExtension(file), AwardEventAdminService.Validate(definition));
        Assert.True(definition.Categories.Count >= 24);
        Assert.True(definition.PredictionsLockAtUtc < definition.CeremonyAtUtc);
        Assert.All(definition.Categories, category => Assert.Empty(category.Nominees));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MovieApp.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("MovieApp.sln not found above the test output.");
    }
}
