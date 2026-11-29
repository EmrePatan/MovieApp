namespace MovieApp.Application.Configuration;

public sealed class SyntheticSocialOptions
{
    public const string SectionName = "SyntheticSocial";

    public bool Enabled { get; set; }

    /// <summary>Hangfire cron for planning (UTC). Default: top of each hour.</summary>
    public string PlannerCron { get; set; } = "7 * * * *";

    /// <summary>Hangfire cron for executing due actions (UTC).</summary>
    public string ExecutorCron { get; set; } = "*/5 * * * *";

    public int ActiveBotTarget { get; set; } = 55;

    public int LurkerBotTarget { get; set; } = 95;

    public int ActionsPerPlanMin { get; set; } = 3;

    public int ActionsPerPlanMax { get; set; } = 8;

    public int ExecutorBatchSize { get; set; } = 40;

    public int JitterMinutesMin { get; set; } = 3;

    public int JitterMinutesMax { get; set; } = 55;

    /// <summary>Templates (default) or Llm when an OpenAI-compatible endpoint is configured.</summary>
    public string ContentMode { get; set; } = "Templates";

    public string? LlmBaseUrl { get; set; }

    public string? LlmApiKey { get; set; }

    public string LlmModel { get; set; } = "llama-3.3-70b-versatile";

    public int ReviewAndRateWeight { get; set; } = 55;

    public int FavoriteWeight { get; set; } = 12;

    public int WatchlistAddWeight { get; set; } = 8;

    public int EnsureListWeight { get; set; } = 5;

    public int CommentOnReviewWeight { get; set; } = 6;

    public int LikeActivityWeight { get; set; } = 7;

    public int LikeCommentWeight { get; set; } = 4;

    public int FollowBotWeight { get; set; } = 3;

    public bool UseLlm =>
        string.Equals(ContentMode, "Llm", StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(LlmBaseUrl)
        && !string.IsNullOrWhiteSpace(LlmApiKey);
}
