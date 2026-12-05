using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDailyPuzzles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "daily_puzzle_attempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PuzzleDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PlayerKeyHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Guesses = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_puzzle_attempts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "daily_puzzles",
                columns: table => new
                {
                    PuzzleDate = table.Column<DateOnly>(type: "date", nullable: false),
                    MovieId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_daily_puzzles", x => x.PuzzleDate);
                    table.ForeignKey(
                        name: "FK_daily_puzzles_movies_MovieId",
                        column: x => x.MovieId,
                        principalTable: "movies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_daily_puzzle_attempts_PuzzleDate_PlayerKeyHash",
                table: "daily_puzzle_attempts",
                columns: new[] { "PuzzleDate", "PlayerKeyHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_daily_puzzles_MovieId",
                table: "daily_puzzles",
                column: "MovieId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "daily_puzzle_attempts");

            migrationBuilder.DropTable(
                name: "daily_puzzles");
        }
    }
}
