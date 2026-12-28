using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopMate.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleCorrectionsAndPaymentReversals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Notifications_CreditSaleId_Type",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "UX_Notifications_PaymentId",
                table: "Notifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Notifications_Reference",
                table: "Notifications");

            migrationBuilder.AddColumn<string>(
                name: "ReversalReason",
                table: "Payments",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReversedAt",
                table: "Payments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReversedByUserId",
                table: "Payments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CorrectionCount",
                table: "CreditSales",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "CreditSaleCorrections",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CreditSaleId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    PreviousTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    NewTotal = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PreviousItems = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    NewItems = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    CorrectedByUserId = table.Column<int>(type: "int", nullable: false),
                    CorrectedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditSaleCorrections", x => x.Id);
                    table.CheckConstraint("CK_CreditSaleCorrections_NewItems", "ISJSON([NewItems]) = 1");
                    table.CheckConstraint("CK_CreditSaleCorrections_PaidAmount", "[PaidAmount] >= 0 AND [PaidAmount] <= [NewTotal]");
                    table.CheckConstraint("CK_CreditSaleCorrections_PreviousItems", "ISJSON([PreviousItems]) = 1");
                    table.CheckConstraint("CK_CreditSaleCorrections_Reason", "LEN([Reason]) > 0");
                    table.CheckConstraint("CK_CreditSaleCorrections_Totals", "[PreviousTotal] > 0 AND [NewTotal] > 0");
                    table.ForeignKey(
                        name: "FK_CreditSaleCorrections_AspNetUsers_CorrectedByUserId",
                        column: x => x.CorrectedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CreditSaleCorrections_CreditSales_CreditSaleId_CustomerId",
                        columns: x => new { x.CreditSaleId, x.CustomerId },
                        principalTable: "CreditSales",
                        principalColumns: new[] { "Id", "CustomerId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_ReversedByUserId",
                table: "Payments",
                column: "ReversedByUserId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Reversal",
                table: "Payments",
                sql: "([ReversedAt] IS NULL AND [ReversedByUserId] IS NULL AND [ReversalReason] IS NULL) OR ([ReversedAt] IS NOT NULL AND [ReversedByUserId] IS NOT NULL AND LEN([ReversalReason]) > 0)");

            migrationBuilder.CreateIndex(
                name: "UX_Notifications_CreditSaleId_Type",
                table: "Notifications",
                columns: new[] { "CreditSaleId", "Type" },
                unique: true,
                filter: "[CreditSaleId] IS NOT NULL AND [Type] <> 'SaleCorrected'");

            migrationBuilder.CreateIndex(
                name: "UX_Notifications_PaymentId_Type",
                table: "Notifications",
                columns: new[] { "PaymentId", "Type" },
                unique: true,
                filter: "[PaymentId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Notifications_Reference",
                table: "Notifications",
                sql: "([Type] IN ('SaleRecorded', 'DueSoon', 'Overdue', 'SaleCorrected') AND [CreditSaleId] IS NOT NULL AND [PaymentId] IS NULL) OR ([Type] IN ('PaymentRecorded', 'PaymentReversed') AND [PaymentId] IS NOT NULL AND [CreditSaleId] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CreditSales_CorrectionCount",
                table: "CreditSales",
                sql: "[CorrectionCount] >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_CreditSaleCorrections_CorrectedByUserId",
                table: "CreditSaleCorrections",
                column: "CorrectedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CreditSaleCorrections_CreditSaleId_CorrectedAt",
                table: "CreditSaleCorrections",
                columns: new[] { "CreditSaleId", "CustomerId", "CorrectedAt", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_AspNetUsers_ReversedByUserId",
                table: "Payments",
                column: "ReversedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Payments_AspNetUsers_ReversedByUserId",
                table: "Payments");

            migrationBuilder.DropTable(
                name: "CreditSaleCorrections");

            migrationBuilder.DropIndex(
                name: "IX_Payments_ReversedByUserId",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Reversal",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "UX_Notifications_CreditSaleId_Type",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "UX_Notifications_PaymentId_Type",
                table: "Notifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Notifications_Reference",
                table: "Notifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CreditSales_CorrectionCount",
                table: "CreditSales");

            migrationBuilder.DropColumn(
                name: "ReversalReason",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ReversedAt",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ReversedByUserId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "CorrectionCount",
                table: "CreditSales");

            migrationBuilder.CreateIndex(
                name: "UX_Notifications_CreditSaleId_Type",
                table: "Notifications",
                columns: new[] { "CreditSaleId", "Type" },
                unique: true,
                filter: "[CreditSaleId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UX_Notifications_PaymentId",
                table: "Notifications",
                column: "PaymentId",
                unique: true,
                filter: "[PaymentId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Notifications_Reference",
                table: "Notifications",
                sql: "([Type] IN ('SaleRecorded', 'DueSoon', 'Overdue') AND [CreditSaleId] IS NOT NULL AND [PaymentId] IS NULL) OR ([Type] = 'PaymentRecorded' AND [PaymentId] IS NOT NULL AND [CreditSaleId] IS NULL)");
        }
    }
}
