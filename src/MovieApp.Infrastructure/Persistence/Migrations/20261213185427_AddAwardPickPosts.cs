using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAwardPickPosts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "award_pick_posts",
                columns: table => new
                {
                    ActivityId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventSlug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    EventName = table.Column<string>(type: "text", nullable: false),
                    TotalPicks = table.Column<int>(type: "integer", nullable: false),
                    CategoryCount = table.Column<int>(type: "integer", nullable: false),
                    Picks = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_award_pick_posts", x => x.ActivityId);
                    table.ForeignKey(
                        name: "FK_award_pick_posts_social_activities_ActivityId",
                        column: x => x.ActivityId,
                        principalTable: "social_activities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "award_pick_posts");
        }
    }
}
