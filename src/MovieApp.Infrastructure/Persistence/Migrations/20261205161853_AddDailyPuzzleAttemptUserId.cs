using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDailyPuzzleAttemptUserId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "UserId",
                table: "daily_puzzle_attempts",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_daily_puzzle_attempts_PlayerKeyHash",
                table: "daily_puzzle_attempts",
                column: "PlayerKeyHash");

            migrationBuilder.CreateIndex(
                name: "IX_daily_puzzle_attempts_UserId_PuzzleDate",
                table: "daily_puzzle_attempts",
                columns: new[] { "UserId", "PuzzleDate" },
                filter: "\"UserId\" IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_daily_puzzle_attempts_users_UserId",
                table: "daily_puzzle_attempts",
                column: "UserId",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_daily_puzzle_attempts_users_UserId",
                table: "daily_puzzle_attempts");

            migrationBuilder.DropIndex(
                name: "IX_daily_puzzle_attempts_PlayerKeyHash",
                table: "daily_puzzle_attempts");

            migrationBuilder.DropIndex(
                name: "IX_daily_puzzle_attempts_UserId_PuzzleDate",
                table: "daily_puzzle_attempts");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "daily_puzzle_attempts");
        }
    }
}
