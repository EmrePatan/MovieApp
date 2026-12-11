using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserWatchGoals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "user_watch_goals",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: false),
                    MovieTarget = table.Column<int>(type: "integer", nullable: false),
                    ShowTarget = table.Column<int>(type: "integer", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_user_watch_goals", x => new { x.UserId, x.Year });
                    table.CheckConstraint("CK_user_watch_goals_movie_target", "\"MovieTarget\" BETWEEN 1 AND 1000");
                    table.CheckConstraint("CK_user_watch_goals_show_target", "\"ShowTarget\" IS NULL OR \"ShowTarget\" BETWEEN 1 AND 200");
                    table.ForeignKey(
                        name: "FK_user_watch_goals_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "user_watch_goals");
        }
    }
}
