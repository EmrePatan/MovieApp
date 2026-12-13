using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSmartReleaseAlerts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReleaseRegion",
                table: "users",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReleaseRegionChangedAtUtc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PushSuppressedAtUtc",
                table: "user_release_notifications",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "DateChangePushEnabled",
                table: "user_notification_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "DigitalReleasePushEnabled",
                table: "user_notification_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "EpisodePushEnabled",
                table: "user_notification_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "MovieReleasePushEnabled",
                table: "user_notification_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "QuietHoursEnabled",
                table: "user_notification_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "QuietHoursEndMinute",
                table: "user_notification_preferences",
                type: "integer",
                nullable: false,
                defaultValue: 540);

            migrationBuilder.AddColumn<int>(
                name: "QuietHoursStartMinute",
                table: "user_notification_preferences",
                type: "integer",
                nullable: false,
                defaultValue: 1320);

            migrationBuilder.AddColumn<bool>(
                name: "SeasonPushEnabled",
                table: "user_notification_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "TrailerPushEnabled",
                table: "user_notification_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "DigitalReleaseDate",
                table: "movie_regional_releases",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "TheatricalReleaseDate",
                table: "movie_regional_releases",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Region",
                table: "catalog_release_events",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            // Every release recorded so far was a Turkish one: that was the only region checked.
            migrationBuilder.Sql("""
                UPDATE catalog_release_events
                SET "Region" = 'TR', "DedupeKey" = "DedupeKey" || ':TR'
                WHERE "EventType" = 'MovieReleased';
                """);

            // Season dates that are already public are not news. Record them as absorbed, or the first
            // scan after the deploy would announce every one of them to every follower.
            migrationBuilder.Sql("""
                INSERT INTO catalog_release_events (
                    "Id", "TvShowId", "MovieId", "EventType", "SeasonNumber", "EpisodeNumber",
                    "ReleaseAtUtc", "DetectedAtUtc", "Source", "DedupeKey")
                SELECT gen_random_uuid(), s."TvShowId", NULL, 'SeasonDateAnnounced', s."SeasonNumber", NULL,
                       premiere.day::timestamp AT TIME ZONE 'UTC', now(), 'BaselineAbsorb',
                       'tv:' || s."TvShowId"::text || ':season:' || s."SeasonNumber" || ':announced'
                FROM seasons AS s
                CROSS JOIN LATERAL (
                    SELECT COALESCE(
                        (SELECT MIN(e."AirDate") FROM episodes AS e
                         WHERE e."SeasonId" = s."Id" AND e."EpisodeNumber" >= 1),
                        s."AirDate") AS day
                ) AS premiere
                WHERE s."SeasonNumber" >= 1 AND premiere.day > CURRENT_DATE
                ON CONFLICT ("DedupeKey") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The previous code cannot read the new type names, so their rows go with the columns.
            // It also expects one release per movie, so only the Turkish one is kept.
            migrationBuilder.Sql("""
                DELETE FROM push_notification_deliveries WHERE "UserReleaseNotificationId" IN (
                    SELECT "Id" FROM user_release_notifications WHERE "NotificationType" IN
                        ('MovieInTheaters', 'MovieDigital', 'ReleaseDateChanged', 'SeasonDateAnnounced', 'Trailer'));
                DELETE FROM user_release_notification_events WHERE "CatalogReleaseEventId" IN (
                    SELECT "Id" FROM catalog_release_events WHERE "EventType" IN
                        ('MovieInTheaters', 'MovieDigital', 'MovieDateChanged', 'SeasonDateAnnounced', 'Trailer')
                        OR ("EventType" = 'MovieReleased' AND "Region" <> 'TR'));
                DELETE FROM user_release_notifications WHERE "NotificationType" IN
                    ('MovieInTheaters', 'MovieDigital', 'ReleaseDateChanged', 'SeasonDateAnnounced', 'Trailer');
                DELETE FROM catalog_release_events WHERE "EventType" IN
                    ('MovieInTheaters', 'MovieDigital', 'MovieDateChanged', 'SeasonDateAnnounced', 'Trailer')
                    OR ("EventType" = 'MovieReleased' AND "Region" <> 'TR');
                UPDATE catalog_release_events
                SET "DedupeKey" = regexp_replace("DedupeKey", ':TR$', '')
                WHERE "EventType" = 'MovieReleased';
                """);

            migrationBuilder.DropColumn(
                name: "ReleaseRegion",
                table: "users");

            migrationBuilder.DropColumn(
                name: "ReleaseRegionChangedAtUtc",
                table: "users");

            migrationBuilder.DropColumn(
                name: "PushSuppressedAtUtc",
                table: "user_release_notifications");

            migrationBuilder.DropColumn(
                name: "DateChangePushEnabled",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "DigitalReleasePushEnabled",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "EpisodePushEnabled",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "MovieReleasePushEnabled",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "QuietHoursEnabled",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "QuietHoursEndMinute",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "QuietHoursStartMinute",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "SeasonPushEnabled",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "TrailerPushEnabled",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "DigitalReleaseDate",
                table: "movie_regional_releases");

            migrationBuilder.DropColumn(
                name: "TheatricalReleaseDate",
                table: "movie_regional_releases");

            migrationBuilder.DropColumn(
                name: "Region",
                table: "catalog_release_events");
        }
    }
}
