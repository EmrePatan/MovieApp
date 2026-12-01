using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWatchRooms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "watch_rooms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HostUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    InviteTokenHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Region = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_watch_rooms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_watch_rooms_users_HostUserId",
                        column: x => x.HostUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "watch_room_candidates",
                columns: table => new
                {
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    MovieId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Year = table.Column<int>(type: "integer", nullable: true),
                    PosterUrl = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    VoteAverage = table.Column<decimal>(type: "numeric(4,2)", precision: 4, scale: 2, nullable: false),
                    Overview = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_watch_room_candidates", x => new { x.RoomId, x.Position });
                    table.ForeignKey(
                        name: "FK_watch_room_candidates_watch_rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "watch_rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "watch_room_participants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoomId = table.Column<Guid>(type: "uuid", nullable: false),
                    Slot = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    KeyHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    DisplayName = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ProviderIds = table.Column<List<int>>(type: "integer[]", nullable: false),
                    JoinedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_watch_room_participants", x => x.Id);
                    table.CheckConstraint("CK_watch_room_participants_slot", "\"Slot\" BETWEEN 0 AND 3");
                    table.ForeignKey(
                        name: "FK_watch_room_participants_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_watch_room_participants_watch_rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "watch_rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "watch_room_votes",
                columns: table => new
                {
                    ParticipantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Liked = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_watch_room_votes", x => new { x.ParticipantId, x.Position });
                    table.ForeignKey(
                        name: "FK_watch_room_votes_watch_room_participants_ParticipantId",
                        column: x => x.ParticipantId,
                        principalTable: "watch_room_participants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_watch_room_participants_RoomId_KeyHash",
                table: "watch_room_participants",
                columns: new[] { "RoomId", "KeyHash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_watch_room_participants_RoomId_Slot",
                table: "watch_room_participants",
                columns: new[] { "RoomId", "Slot" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_watch_room_participants_RoomId_UserId",
                table: "watch_room_participants",
                columns: new[] { "RoomId", "UserId" },
                unique: true,
                filter: "\"UserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_watch_room_participants_UserId",
                table: "watch_room_participants",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_watch_rooms_ExpiresAtUtc",
                table: "watch_rooms",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_watch_rooms_HostUserId",
                table: "watch_rooms",
                column: "HostUserId");

            migrationBuilder.CreateIndex(
                name: "IX_watch_rooms_InviteTokenHash",
                table: "watch_rooms",
                column: "InviteTokenHash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "watch_room_candidates");

            migrationBuilder.DropTable(
                name: "watch_room_votes");

            migrationBuilder.DropTable(
                name: "watch_room_participants");

            migrationBuilder.DropTable(
                name: "watch_rooms");
        }
    }
}
