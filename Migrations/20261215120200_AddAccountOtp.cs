using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuanLyNhaCungCapVLXD.Migrations
{
    /// <inheritdoc />
    public partial class AddAccountOtp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "VerifiedEmail",
                table: "Users",
                type: "nvarchar(160)",
                maxLength: 160,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VerifiedPhone",
                table: "Users",
                type: "nvarchar(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AccountOtpChallenges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Channel = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    Destination = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Username = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: true),
                    PasswordVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    PendingName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    PendingRole = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    PendingPasswordHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    EncryptedCode = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DispatchStartedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UsedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    FailedAttempts = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccountOtpChallenges", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_VerifiedEmail",
                table: "Users",
                column: "VerifiedEmail",
                unique: true,
                filter: "[VerifiedEmail] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Users_VerifiedPhone",
                table: "Users",
                column: "VerifiedPhone",
                unique: true,
                filter: "[VerifiedPhone] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AccountOtpChallenges_Destination_CreatedAt",
                table: "AccountOtpChallenges",
                columns: new[] { "Destination", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountOtpChallenges_DispatchStartedAt_CreatedAt",
                table: "AccountOtpChallenges",
                columns: new[] { "DispatchStartedAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AccountOtpChallenges_Username_CreatedAt",
                table: "AccountOtpChallenges",
                columns: new[] { "Username", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AccountOtpChallenges");

            migrationBuilder.DropIndex(
                name: "IX_Users_VerifiedEmail",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_VerifiedPhone",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "VerifiedEmail",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "VerifiedPhone",
                table: "Users");
        }
    }
}
