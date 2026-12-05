namespace MovieApp.Domain.Entities;

/// <summary>
/// The result of a room, shared to the feed. It keeps its own copy of what it shows because the
/// room is deleted after a day.
/// </summary>
public sealed class WatchTogetherPost
{
    public Guid ActivityId { get; set; }

    /// <summary>Not a foreign key: the room goes first. Unique, so a room is shared once.</summary>
    public Guid RoomId { get; set; }

    /// <summary>Everyone who was in the room, named or not.</summary>
    public int ParticipantCount { get; set; }

    public List<WatchTogetherPostFilm> Films { get; set; } = [];

    public List<WatchTogetherPostMember> Members { get; set; } = [];
}

public sealed class WatchTogetherPostFilm
{
    public Guid ActivityId { get; set; }

    public int Position { get; set; }

    public Guid MovieId { get; set; }
}

/// <summary>
/// Someone other than the sharer who agreed to be named. Nothing at all is stored about the rest.
/// </summary>
public sealed class WatchTogetherPostMember
{
    public Guid ActivityId { get; set; }

    public Guid UserId { get; set; }

    public int Slot { get; set; }
}
