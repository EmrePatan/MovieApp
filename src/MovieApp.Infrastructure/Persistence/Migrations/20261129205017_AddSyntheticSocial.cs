using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSyntheticSocial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsBot",
                table: "user_watchlist_shares");

            migrationBuilder.DropColumn(
                name: "IsBot",
                table: "media_connections");

            migrationBuilder.CreateTable(
                name: "synthetic_social_actions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BotUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActionType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    PayloadJson = table.Column<string>(type: "jsonb", nullable: false),
                    DueAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LastError = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_synthetic_social_actions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_synthetic_social_actions_users_BotUserId",
                        column: x => x.BotUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "synthetic_social_personas",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Locale = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Tone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RegisterBias = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    GenreLane = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ActiveHourStartUtc = table.Column<int>(type: "integer", nullable: false),
                    ActiveHourEndUtc = table.Column<int>(type: "integer", nullable: false),
                    IsLurker = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_synthetic_social_personas", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_synthetic_social_personas_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_users_IsBot",
                table: "users",
                column: "IsBot");

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_social_actions_BotUserId",
                table: "synthetic_social_actions",
                column: "BotUserId");

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_social_actions_IdempotencyKey",
                table: "synthetic_social_actions",
                column: "IdempotencyKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_social_actions_Status_DueAtUtc",
                table: "synthetic_social_actions",
                columns: new[] { "Status", "DueAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_synthetic_social_personas_IsLurker",
                table: "synthetic_social_personas",
                column: "IsLurker");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "synthetic_social_actions");

            migrationBuilder.DropTable(
                name: "synthetic_social_personas");

            migrationBuilder.DropIndex(
                name: "IX_users_IsBot",
                table: "users");

            migrationBuilder.AddColumn<bool>(
                name: "IsBot",
                table: "user_watchlist_shares",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsBot",
                table: "media_connections",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }
    }
}
