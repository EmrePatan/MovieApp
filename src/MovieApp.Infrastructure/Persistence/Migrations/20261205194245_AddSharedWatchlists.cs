using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSharedWatchlists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AddedByUserId",
                table: "watchlist_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "WatchlistId",
                table: "social_notifications",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "watchlist_members",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WatchlistId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    InvitedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    InvitedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    JoinedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_watchlist_members", x => x.Id);
                    table.ForeignKey(
                        name: "FK_watchlist_members_users_InvitedByUserId",
                        column: x => x.InvitedByUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_watchlist_members_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_watchlist_members_watchlists_WatchlistId",
                        column: x => x.WatchlistId,
                        principalTable: "watchlists",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_watchlist_items_AddedByUserId",
                table: "watchlist_items",
                column: "AddedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_social_notifications_WatchlistId",
                table: "social_notifications",
                column: "WatchlistId");

            migrationBuilder.CreateIndex(
                name: "IX_watchlist_members_InvitedByUserId",
                table: "watchlist_members",
                column: "InvitedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_watchlist_members_UserId_Status",
                table: "watchlist_members",
                columns: new[] { "UserId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_watchlist_members_WatchlistId_UserId",
                table: "watchlist_members",
                columns: new[] { "WatchlistId", "UserId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_social_notifications_watchlists_WatchlistId",
                table: "social_notifications",
                column: "WatchlistId",
                principalTable: "watchlists",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_social_notifications_watchlists_WatchlistId",
                table: "social_notifications");

            migrationBuilder.DropTable(
                name: "watchlist_members");

            migrationBuilder.DropIndex(
                name: "IX_watchlist_items_AddedByUserId",
                table: "watchlist_items");

            migrationBuilder.DropIndex(
                name: "IX_social_notifications_WatchlistId",
                table: "social_notifications");

            migrationBuilder.DropColumn(
                name: "AddedByUserId",
                table: "watchlist_items");

            migrationBuilder.DropColumn(
                name: "WatchlistId",
                table: "social_notifications");
        }
    }
}
