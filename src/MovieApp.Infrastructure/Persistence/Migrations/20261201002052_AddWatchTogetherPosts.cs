using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWatchTogetherPosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ShowNameInPost",
                table: "watch_room_participants",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "watch_together_posts",
                columns: table => new
                {
                    ActivityId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParticipantCount = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_watch_together_posts", x => x.ActivityId);
                    table.ForeignKey(
                        name: "FK_watch_together_posts_social_activities_ActivityId",
                        column: x => x.ActivityId,
                        principalTable: "social_activities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "watch_together_post_films",
                columns: table => new
                {
                    ActivityId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    MovieId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_watch_together_post_films", x => new { x.ActivityId, x.Position });
                    table.ForeignKey(
                        name: "FK_watch_together_post_films_watch_together_posts_ActivityId",
                        column: x => x.ActivityId,
                        principalTable: "watch_together_posts",
                        principalColumn: "ActivityId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "watch_together_post_members",
                columns: table => new
                {
                    ActivityId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Slot = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_watch_together_post_members", x => new { x.ActivityId, x.UserId });
                    table.ForeignKey(
                        name: "FK_watch_together_post_members_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_watch_together_post_members_watch_together_posts_ActivityId",
                        column: x => x.ActivityId,
                        principalTable: "watch_together_posts",
                        principalColumn: "ActivityId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_watch_together_post_members_UserId",
                table: "watch_together_post_members",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_watch_together_posts_RoomId",
                table: "watch_together_posts",
                column: "RoomId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The type is stored as text and code without it cannot read these rows, which would
            // break every feed that reaches one. Likes and comments go with them.
            migrationBuilder.Sql("""DELETE FROM social_activities WHERE "ActivityType" = 'PickedTogether';""");

            migrationBuilder.DropTable(
                name: "watch_together_post_films");

            migrationBuilder.DropTable(
                name: "watch_together_post_members");

            migrationBuilder.DropTable(
                name: "watch_together_posts");

            migrationBuilder.DropColumn(
                name: "ShowNameInPost",
                table: "watch_room_participants");
        }
    }
}
