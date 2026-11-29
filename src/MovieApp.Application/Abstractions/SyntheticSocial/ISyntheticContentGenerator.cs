namespace MovieApp.Application.Abstractions.SyntheticSocial;

public interface ISyntheticContentGenerator
{
    Task<string> GenerateReviewAsync(
        SyntheticContentRequest request,
        CancellationToken cancellationToken = default);

    string GenerateComment(SyntheticContentRequest request);

    int SuggestScore(string tone, string registerBias);
}

public sealed record SyntheticContentRequest(
    string Locale,
    string Tone,
    string RegisterBias,
    string Title,
    string? Overview,
    string Kind);
