using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MovieApp.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUserOnboardingState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "OnboardingFinishedAtUtc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OnboardingStartedAtUtc",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            // Accounts that exist before onboarding ships must never see it.
            migrationBuilder.Sql(
                """UPDATE users SET "OnboardingFinishedAtUtc" = NOW() WHERE "OnboardingFinishedAtUtc" IS NULL;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OnboardingFinishedAtUtc",
                table: "users");

            migrationBuilder.DropColumn(
                name: "OnboardingStartedAtUtc",
                table: "users");
        }
    }
}
