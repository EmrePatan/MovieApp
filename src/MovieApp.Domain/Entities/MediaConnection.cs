using MovieApp.Domain.MediaConnections;

namespace MovieApp.Domain.Entities;

/// <summary>
/// Links a Movie Cave account to an external media server for live scrobble (webhook) sync.
/// Distinct from library ZIP import.
/// </summary>
public sealed class MediaConnection
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string Provider { get; set; } = string.Empty;

    /// <summary>SHA-256 hex of the raw webhook path token. Raw token is shown once on create/rotate.</summary>
    public string WebhookTokenHash { get; set; } = string.Empty;

    public bool IsActive { get; set; }

    public DateTime LinkedAtUtc { get; set; }

    public DateTime? RotatedAtUtc { get; set; }

    public DateTime? DisconnectedAtUtc { get; set; }

    public DateTime? LastEventAtUtc { get; set; }

    public User User { get; set; } = null!;

    public static MediaConnection Create(
        Guid id,
        Guid userId,
        string provider,
        string webhookTokenHash,
        DateTime utcNow)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("User id is required.", nameof(userId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(webhookTokenHash);

        return new MediaConnection
        {
            Id = id,
            UserId = userId,
            Provider = MediaConnectionProviders.Normalize(provider),
            WebhookTokenHash = webhookTokenHash.Trim(),
            IsActive = true,
            LinkedAtUtc = utcNow,
        };
    }

    public void RotateToken(string webhookTokenHash, DateTime utcNow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(webhookTokenHash);
        WebhookTokenHash = webhookTokenHash.Trim();
        RotatedAtUtc = utcNow;
        IsActive = true;
        DisconnectedAtUtc = null;
    }

    public void Disconnect(DateTime utcNow)
    {
        IsActive = false;
        DisconnectedAtUtc = utcNow;
    }

    public void RecordEvent(DateTime utcNow) => LastEventAtUtc = utcNow;
}
