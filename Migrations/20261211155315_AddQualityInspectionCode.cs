using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuanLyNhaCungCapVLXD.Migrations
{
    /// <inheritdoc />
    public partial class AddQualityInspectionCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Code",
                table: "QualityInspections",
                type: "nvarchar(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("UPDATE [QualityInspections] SET [Code] = N'KTCL-' + CONVERT(nvarchar(20), [Id]) WHERE [Code] = N'';");

            migrationBuilder.CreateIndex(
                name: "IX_QualityInspections_Code",
                table: "QualityInspections",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_QualityInspections_Code",
                table: "QualityInspections");

            migrationBuilder.DropColumn(
                name: "Code",
                table: "QualityInspections");
        }
    }
}
