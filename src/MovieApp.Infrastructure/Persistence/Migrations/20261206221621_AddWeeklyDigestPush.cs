using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWeeklyDigestPush : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_user_release_notifications_content_ref",
                table: "user_release_notifications");

            migrationBuilder.AddColumn<bool>(
                name: "WeeklyDigestPushEnabled",
                table: "user_notification_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "TimeZone",
                table: "push_devices",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_user_release_notifications_digest_window",
                table: "user_release_notifications",
                columns: new[] { "UserId", "NotificationType", "AggregationWindowKey" },
                unique: true,
                filter: "\"TvShowId\" IS NULL AND \"MovieId\" IS NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_user_release_notifications_content_ref",
                table: "user_release_notifications",
                sql: "(\"TvShowId\" IS NOT NULL AND \"MovieId\" IS NULL) OR (\"TvShowId\" IS NULL AND \"MovieId\" IS NOT NULL) OR (\"TvShowId\" IS NULL AND \"MovieId\" IS NULL AND \"NotificationType\" = 'WeeklyDigest')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Digest rows point at no title, so the old check constraint would reject them.
            migrationBuilder.Sql("DELETE FROM user_release_notifications WHERE \"NotificationType\" = 'WeeklyDigest';");

            migrationBuilder.DropIndex(
                name: "IX_user_release_notifications_digest_window",
                table: "user_release_notifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_user_release_notifications_content_ref",
                table: "user_release_notifications");

            migrationBuilder.DropColumn(
                name: "WeeklyDigestPushEnabled",
                table: "user_notification_preferences");

            migrationBuilder.DropColumn(
                name: "TimeZone",
                table: "push_devices");

            migrationBuilder.AddCheckConstraint(
                name: "CK_user_release_notifications_content_ref",
                table: "user_release_notifications",
                sql: "(\"TvShowId\" IS NOT NULL AND \"MovieId\" IS NULL) OR (\"TvShowId\" IS NULL AND \"MovieId\" IS NOT NULL)");
        }
    }
}
