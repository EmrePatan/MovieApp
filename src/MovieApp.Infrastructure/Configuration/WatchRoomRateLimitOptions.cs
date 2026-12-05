namespace MovieApp.Infrastructure.Configuration;

public sealed class WatchRoomRateLimitOptions
{
    public const string SectionName = "WatchRooms:RateLimit";

    public int CreatePermitLimit { get; set; } = 10;

    public int CreateWindowMinutes { get; set; } = 60;

    public int StartPermitLimit { get; set; } = 10;

    public int StartWindowMinutes { get; set; } = 10;

    public int ReadPermitLimit { get; set; } = 240;

    public int ReadWindowMinutes { get; set; } = 1;

    public int JoinPermitLimit { get; set; } = 20;

    public int JoinWindowMinutes { get; set; } = 10;

    public int VotePermitLimit { get; set; } = 200;

    public int VoteWindowMinutes { get; set; } = 1;
}
