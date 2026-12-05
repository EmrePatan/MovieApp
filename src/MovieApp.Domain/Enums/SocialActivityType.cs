namespace MovieApp.Domain.Enums;

public enum SocialActivityType
{
    WatchedMovie = 1,
    WatchedEpisode = 2,
    RatedMovie = 3,
    RatedTvShow = 4,
    ReviewedMovie = 5,
    ReviewedTvShow = 6,
    FavoritedMovie = 7,
    FavoritedTvShow = 8,
    RatedEpisode = 9,
    ReviewedEpisode = 10,

    /// <summary>A room's matches, shared by hand. See <see cref="Entities.WatchTogetherPost"/>.</summary>
    PickedTogether = 11
}
