using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MovieApp.Application.Abstractions.SyntheticSocial;
using MovieApp.Application.Configuration;

namespace MovieApp.Infrastructure.SyntheticSocial;

public sealed class SyntheticContentGenerator(
    IOptions<SyntheticSocialOptions> options,
    IHttpClientFactory httpClientFactory,
    ILogger<SyntheticContentGenerator> logger) : ISyntheticContentGenerator
{
    public async Task<string> GenerateReviewAsync(
        SyntheticContentRequest request,
        CancellationToken cancellationToken = default)
    {
        if (options.Value.UseLlm)
        {
            try
            {
                var llm = await TryGenerateWithLlmAsync(request, cancellationToken);
                if (!string.IsNullOrWhiteSpace(llm))
                {
                    return llm.Trim();
                }
            }
            catch (Exception ex)
            {
                SyntheticSocialLogMessages.LogLlmReviewFailed(logger, ex);
            }
        }

        var random = Random.Shared;
        var template = SyntheticContentSnippetBank.PickReviewTemplate(request.Locale, request.Tone, random);
        // Templates mostly omit the title on purpose — feed already shows the poster card.
        var text = template.Replace("{title}", request.Title, StringComparison.OrdinalIgnoreCase);
        return ApplyRegister(StripLeadingTitle(text, request.Title), request.RegisterBias, random);
    }

    public string GenerateComment(SyntheticContentRequest request)
    {
        var random = Random.Shared;
        var text = SyntheticContentSnippetBank.PickComment(request.Locale, random);
        return ApplyRegister(text, request.RegisterBias, random);
    }

    public int SuggestScore(string tone, string registerBias)
    {
        var random = Random.Shared;
        return tone.ToLowerInvariant() switch
        {
            "hype" => random.Next(8, 11),
            "dry" => random.Next(4, 8),
            "cinephile" => random.Next(6, 10),
            _ => random.Next(5, 10),
        };
    }

    private async Task<string?> TryGenerateWithLlmAsync(
        SyntheticContentRequest request,
        CancellationToken cancellationToken)
    {
        var opts = options.Value;
        var client = httpClientFactory.CreateClient(nameof(SyntheticContentGenerator));
        client.BaseAddress = new Uri(opts.LlmBaseUrl!.TrimEnd('/') + "/");
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", opts.LlmApiKey);

        var moodHint = request.Tone.Trim().ToLowerInvariant() switch
        {
            "hype" => "Energetic, slang OK, 1-2 emojis OK.",
            "casual" => "Chatty, light humor OK, occasional emoji OK.",
            "dry" => "Understated, little or no emoji.",
            "cinephile" => "Craft-focused, restrained, no emoji spam.",
            _ => "Natural social voice.",
        };

        var prompt =
            $"Write a short authentic movie/TV review in locale {request.Locale}. Tone={request.Tone}. {moodHint} " +
            $"Title context (do NOT open with the title; the app already shows it): {request.Title}. " +
            $"Overview hint={request.Overview ?? "n/a"}. " +
            "1-3 sentences, no spoilers, no hashtags, no marketing voice. Return plain text only.";

        var body = new
        {
            model = opts.LlmModel,
            temperature = 0.9,
            messages = new object[]
            {
                new { role = "system", content = "You write naturalistic social movie comments that never lead with the title." },
                new { role = "user", content = prompt },
            },
        };

        using var response = await client.PostAsJsonAsync("chat/completions", body, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();
    }

    private static string ApplyRegister(string text, string registerBias, Random random)
    {
        if (string.Equals(registerBias, "typo", StringComparison.OrdinalIgnoreCase) && text.Length > 12)
        {
            // Light single slip: drop one random vowel-ish char once.
            var idx = random.Next(3, text.Length - 2);
            if (char.IsLetter(text[idx]))
            {
                return text.Remove(idx, 1);
            }
        }

        return text;
    }

    internal static string StripLeadingTitle(string text, string title)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(title))
        {
            return text;
        }

        var trimmed = text.TrimStart();
        if (!trimmed.StartsWith(title, StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        var rest = trimmed[title.Length..].TrimStart(' ', '\t', ':', '-', '–', '—', ',');
        if (rest.StartsWith("için", StringComparison.OrdinalIgnoreCase))
        {
            rest = rest["için".Length..].TrimStart(' ', '\t', ':');
        }

        return string.IsNullOrWhiteSpace(rest) ? text : rest;
    }
}
