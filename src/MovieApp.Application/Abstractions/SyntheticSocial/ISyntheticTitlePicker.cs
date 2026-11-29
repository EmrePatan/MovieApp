namespace MovieApp.Application.Abstractions.SyntheticSocial;

public interface ISyntheticTitlePicker
{
    Task<SyntheticTitlePick?> PickAsync(
        string genreLane,
        CancellationToken cancellationToken = default);
}

public sealed record SyntheticTitlePick(
    Guid ContentId,
    string ContentType,
    string Title,
    string? Overview,
    string? PosterPath,
    int VoteCount,
    string PopularityTier);
