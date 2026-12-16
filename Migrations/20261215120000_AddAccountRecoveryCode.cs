using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuanLyNhaCungCapVLXD.Migrations;

public partial class AddAccountRecoveryCode : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "RecoveryCodeHash",
            table: "Users",
            type: "nvarchar(64)",
            maxLength: 64,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "RecoveryCodeHash", table: "Users");
    }
}
