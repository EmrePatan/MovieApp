using MovieApp.Domain.Enums;

namespace MovieApp.Domain.Entities;

public sealed class SyntheticSocialAction
{
    public Guid Id { get; set; }

    public Guid BotUserId { get; set; }

    public SyntheticSocialActionType ActionType { get; set; }

    public string PayloadJson { get; set; } = "{}";

    public DateTime DueAtUtc { get; set; }

    public SyntheticSocialActionStatus Status { get; set; }

    public string IdempotencyKey { get; set; } = string.Empty;

    public string? LastError { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public static SyntheticSocialAction Create(
        Guid botUserId,
        SyntheticSocialActionType actionType,
        string payloadJson,
        DateTime dueAtUtc,
        string idempotencyKey,
        DateTime utcNow)
    {
        if (botUserId == Guid.Empty)
        {
            throw new ArgumentException("Bot user id is required.", nameof(botUserId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);

        return new SyntheticSocialAction
        {
            Id = Guid.NewGuid(),
            BotUserId = botUserId,
            ActionType = actionType,
            PayloadJson = string.IsNullOrWhiteSpace(payloadJson) ? "{}" : payloadJson,
            DueAtUtc = dueAtUtc,
            Status = SyntheticSocialActionStatus.Pending,
            IdempotencyKey = idempotencyKey.Trim(),
            CreatedAt = utcNow,
        };
    }

    public void MarkDone(DateTime utcNow)
    {
        Status = SyntheticSocialActionStatus.Done;
        CompletedAtUtc = utcNow;
        LastError = null;
    }

    public void MarkFailed(string error, DateTime utcNow)
    {
        Status = SyntheticSocialActionStatus.Failed;
        CompletedAtUtc = utcNow;
        LastError = error.Length <= 1000 ? error : error[..1000];
    }

    public void MarkSkipped(string reason, DateTime utcNow)
    {
        Status = SyntheticSocialActionStatus.Skipped;
        CompletedAtUtc = utcNow;
        LastError = reason.Length <= 1000 ? reason : reason[..1000];
    }
}
