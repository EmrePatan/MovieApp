using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddLibraryImportJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "library_import_jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Language = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    SkippedCount = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_library_import_jobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_library_import_jobs_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "library_import_rows",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    JobId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ItemJson = table.Column<string>(type: "text", nullable: false),
                    MatchJson = table.Column<string>(type: "text", nullable: true),
                    AddedWatched = table.Column<bool>(type: "boolean", nullable: false),
                    AddedRating = table.Column<bool>(type: "boolean", nullable: false),
                    AddedToWatchlist = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_library_import_rows", x => x.Id);
                    table.ForeignKey(
                        name: "FK_library_import_rows_library_import_jobs_JobId",
                        column: x => x.JobId,
                        principalTable: "library_import_jobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_library_import_jobs_Status_UpdatedAtUtc",
                table: "library_import_jobs",
                columns: new[] { "Status", "UpdatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_library_import_jobs_UserId",
                table: "library_import_jobs",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_library_import_rows_JobId_Status_Position",
                table: "library_import_rows",
                columns: new[] { "JobId", "Status", "Position" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "library_import_rows");

            migrationBuilder.DropTable(
                name: "library_import_jobs");
        }
    }
}
