using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPublicWebProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PublicHandle",
                table: "user_privacy_settings",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PublicProfileEnabled",
                table: "user_privacy_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PublicShelfMask",
                table: "user_privacy_settings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "ux_user_privacy_settings_public_handle",
                table: "user_privacy_settings",
                column: "PublicHandle",
                unique: true,
                filter: "\"PublicHandle\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_user_privacy_settings_public_handle",
                table: "user_privacy_settings");

            migrationBuilder.DropColumn(
                name: "PublicHandle",
                table: "user_privacy_settings");

            migrationBuilder.DropColumn(
                name: "PublicProfileEnabled",
                table: "user_privacy_settings");

            migrationBuilder.DropColumn(
                name: "PublicShelfMask",
                table: "user_privacy_settings");
        }
    }
}
