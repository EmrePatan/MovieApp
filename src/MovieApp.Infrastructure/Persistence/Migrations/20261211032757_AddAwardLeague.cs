using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAwardLeague : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "award_events",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    WikidataId = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    CeremonyAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    PredictionsLockAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    ScoringRequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ScoredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_award_events", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "award_categories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    Points = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_award_categories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_award_categories_award_events_EventId",
                        column: x => x.EventId,
                        principalTable: "award_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "award_event_results",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Score = table.Column<int>(type: "integer", nullable: false),
                    CorrectCount = table.Column<int>(type: "integer", nullable: false),
                    PickCount = table.Column<int>(type: "integer", nullable: false),
                    Rank = table.Column<int>(type: "integer", nullable: false),
                    Percentile = table.Column<int>(type: "integer", nullable: false),
                    ComputedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_award_event_results", x => new { x.EventId, x.UserId });
                    table.ForeignKey(
                        name: "FK_award_event_results_award_events_EventId",
                        column: x => x.EventId,
                        principalTable: "award_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_award_event_results_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "award_nominees",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Subtitle = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    MovieId = table.Column<Guid>(type: "uuid", nullable: true),
                    TvShowId = table.Column<Guid>(type: "uuid", nullable: true),
                    PersonId = table.Column<Guid>(type: "uuid", nullable: true),
                    ForWorkMovieId = table.Column<Guid>(type: "uuid", nullable: true),
                    ForWorkTvShowId = table.Column<Guid>(type: "uuid", nullable: true),
                    IsWinner = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_award_nominees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_award_nominees_award_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "award_categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_award_nominees_movies_ForWorkMovieId",
                        column: x => x.ForWorkMovieId,
                        principalTable: "movies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_award_nominees_movies_MovieId",
                        column: x => x.MovieId,
                        principalTable: "movies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_award_nominees_people_PersonId",
                        column: x => x.PersonId,
                        principalTable: "people",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_award_nominees_tv_shows_ForWorkTvShowId",
                        column: x => x.ForWorkTvShowId,
                        principalTable: "tv_shows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_award_nominees_tv_shows_TvShowId",
                        column: x => x.TvShowId,
                        principalTable: "tv_shows",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "award_predictions",
                columns: table => new
                {
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CategoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    NomineeId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_award_predictions", x => new { x.UserId, x.CategoryId });
                    table.ForeignKey(
                        name: "FK_award_predictions_award_categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "award_categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_award_predictions_award_events_EventId",
                        column: x => x.EventId,
                        principalTable: "award_events",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_award_predictions_award_nominees_NomineeId",
                        column: x => x.NomineeId,
                        principalTable: "award_nominees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_award_predictions_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_award_categories_EventId_Key",
                table: "award_categories",
                columns: new[] { "EventId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_award_event_results_EventId_Rank",
                table: "award_event_results",
                columns: new[] { "EventId", "Rank" });

            migrationBuilder.CreateIndex(
                name: "IX_award_event_results_UserId",
                table: "award_event_results",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_award_events_Slug",
                table: "award_events",
                column: "Slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_award_events_Status",
                table: "award_events",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_award_nominees_CategoryId_Key",
                table: "award_nominees",
                columns: new[] { "CategoryId", "Key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_award_nominees_ForWorkMovieId",
                table: "award_nominees",
                column: "ForWorkMovieId");

            migrationBuilder.CreateIndex(
                name: "IX_award_nominees_ForWorkTvShowId",
                table: "award_nominees",
                column: "ForWorkTvShowId");

            migrationBuilder.CreateIndex(
                name: "IX_award_nominees_MovieId",
                table: "award_nominees",
                column: "MovieId");

            migrationBuilder.CreateIndex(
                name: "IX_award_nominees_PersonId",
                table: "award_nominees",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_award_nominees_TvShowId",
                table: "award_nominees",
                column: "TvShowId");

            migrationBuilder.CreateIndex(
                name: "IX_award_predictions_CategoryId",
                table: "award_predictions",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_award_predictions_EventId_UserId",
                table: "award_predictions",
                columns: new[] { "EventId", "UserId" });

            migrationBuilder.CreateIndex(
                name: "IX_award_predictions_NomineeId",
                table: "award_predictions",
                column: "NomineeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "award_event_results");

            migrationBuilder.DropTable(
                name: "award_predictions");

            migrationBuilder.DropTable(
                name: "award_nominees");

            migrationBuilder.DropTable(
                name: "award_categories");

            migrationBuilder.DropTable(
                name: "award_events");
        }
    }
}
