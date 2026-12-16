using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuanLyNhaCungCapVLXD.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerWork : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AssignedEmployeeId",
                table: "DeliveryLots",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "MaterialConsultations",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    GuestId = table.Column<int>(type: "int", nullable: false),
                    MaterialId = table.Column<int>(type: "int", nullable: true),
                    MaterialName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Unit = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Quantity = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Question = table.Column<string>(type: "nvarchar(1500)", maxLength: 1500, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AssignedEmployeeId = table.Column<int>(type: "int", nullable: true),
                    RespondedById = table.Column<int>(type: "int", nullable: true),
                    Reply = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    RespondedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MaterialConsultations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MaterialConsultations_Materials_MaterialId",
                        column: x => x.MaterialId,
                        principalTable: "Materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_MaterialConsultations_Users_AssignedEmployeeId",
                        column: x => x.AssignedEmployeeId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaterialConsultations_Users_GuestId",
                        column: x => x.GuestId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MaterialConsultations_Users_RespondedById",
                        column: x => x.RespondedById,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "SavedMaterials",
                columns: table => new
                {
                    GuestId = table.Column<int>(type: "int", nullable: false),
                    MaterialId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedMaterials", x => new { x.GuestId, x.MaterialId });
                    table.ForeignKey(
                        name: "FK_SavedMaterials_Materials_MaterialId",
                        column: x => x.MaterialId,
                        principalTable: "Materials",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_SavedMaterials_Users_GuestId",
                        column: x => x.GuestId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WorkHandovers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MaterialConsultationId = table.Column<int>(type: "int", nullable: true),
                    DeliveryLotId = table.Column<int>(type: "int", nullable: true),
                    FromEmployeeId = table.Column<int>(type: "int", nullable: false),
                    ToEmployeeId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    TransferredAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkHandovers", x => x.Id);
                    table.CheckConstraint("CK_WorkHandovers_Target", "([MaterialConsultationId] IS NULL AND [DeliveryLotId] IS NOT NULL) OR ([MaterialConsultationId] IS NOT NULL AND [DeliveryLotId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_WorkHandovers_DeliveryLots_DeliveryLotId",
                        column: x => x.DeliveryLotId,
                        principalTable: "DeliveryLots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkHandovers_MaterialConsultations_MaterialConsultationId",
                        column: x => x.MaterialConsultationId,
                        principalTable: "MaterialConsultations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkHandovers_Users_FromEmployeeId",
                        column: x => x.FromEmployeeId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkHandovers_Users_ToEmployeeId",
                        column: x => x.ToEmployeeId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryLots_AssignedEmployeeId",
                table: "DeliveryLots",
                column: "AssignedEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialConsultations_AssignedEmployeeId",
                table: "MaterialConsultations",
                column: "AssignedEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialConsultations_GuestId_CreatedAt",
                table: "MaterialConsultations",
                columns: new[] { "GuestId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_MaterialConsultations_MaterialId",
                table: "MaterialConsultations",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_MaterialConsultations_RespondedById",
                table: "MaterialConsultations",
                column: "RespondedById");

            migrationBuilder.CreateIndex(
                name: "IX_SavedMaterials_MaterialId",
                table: "SavedMaterials",
                column: "MaterialId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkHandovers_DeliveryLotId",
                table: "WorkHandovers",
                column: "DeliveryLotId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkHandovers_FromEmployeeId",
                table: "WorkHandovers",
                column: "FromEmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkHandovers_MaterialConsultationId",
                table: "WorkHandovers",
                column: "MaterialConsultationId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkHandovers_ToEmployeeId",
                table: "WorkHandovers",
                column: "ToEmployeeId");

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryLots_Users_AssignedEmployeeId",
                table: "DeliveryLots",
                column: "AssignedEmployeeId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryLots_Users_AssignedEmployeeId",
                table: "DeliveryLots");

            migrationBuilder.DropTable(
                name: "SavedMaterials");

            migrationBuilder.DropTable(
                name: "WorkHandovers");

            migrationBuilder.DropTable(
                name: "MaterialConsultations");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryLots_AssignedEmployeeId",
                table: "DeliveryLots");

            migrationBuilder.DropColumn(
                name: "AssignedEmployeeId",
                table: "DeliveryLots");
        }
    }
}
