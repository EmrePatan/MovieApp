using MovieApp.Application.Models.Videos;
using MovieApp.Application.Services.Notifications;
using MovieApp.Application.Services.ReleaseDetection;
using MovieApp.Application.Services.Trailers;
using MovieApp.Domain.Entities;
using MovieApp.Domain.Enums;

namespace MovieApp.UnitTests.ReleaseNotifications;

public sealed class SmartReleaseAlertTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("Trailer", true, "YouTube", 2, true)]
    [InlineData("Teaser", true, "YouTube", 2, false)]
    [InlineData("Trailer", false, "YouTube", 2, false)]
    [InlineData("Trailer", true, "Vimeo", 2, false)]
    [InlineData("Trailer", true, "YouTube", 8, false)]
    [InlineData("Trailer", true, "YouTube", -1, false)]
    public void FindFreshTrailer_CountsOnlyRecentOfficialYouTubeTrailers(
        string type,
        bool official,
        string site,
        int ageDays,
        bool expected)
    {
        var video = new ProviderVideoResult(
            site, type, "key", "name", official, "en", "US", new DateTimeOffset(Now.AddDays(-ageDays)));

        Assert.Equal(expected, TrailerCheckService.FindFreshTrailer([video], Now) is not null);
    }

    [Fact]
    public void Scanner_AnnouncesFutureSeasonDateOnce()
    {
        var tvShowId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(Now);
        // Freshly announced: a date, but no episodes yet.
        var season = new Season { SeasonNumber = 3, AirDate = today.AddDays(60), Episodes = [] };

        var events = ReleaseDetectionScanner.DetectMissingEvents(
            tvShowId, [season], today, new HashSet<string>(), CatalogReleaseEventSource.ProviderRefresh, Now);

        var announced = Assert.Single(events);
        Assert.Equal(CatalogReleaseEventType.SeasonDateAnnounced, announced.EventType);
        Assert.Empty(ReleaseDetectionScanner.DetectMissingEvents(
            tvShowId,
            [season],
            today,
            new HashSet<string> { announced.DedupeKey },
            CatalogReleaseEventSource.ProviderRefresh,
            Now));
    }

    [Theory]
    [InlineData(UserReleaseNotificationType.ReleaseDateChanged, "tr-TR", "Yeni çıkış tarihi: 5 Mart 2027")]
    [InlineData(UserReleaseNotificationType.SeasonDateAnnounced, "en-US", "New season date: March 5, 2027")]
    [InlineData(UserReleaseNotificationType.MovieDigital, "tr-TR", "Dijitalde yayında")]
    public void LocalizeBody_ReadsStoredValue(UserReleaseNotificationType type, string locale, string expected) =>
        Assert.Equal(expected, ReleaseNotificationBodyLocalization.LocalizeBody(type, "2027-03-05", locale));
}
