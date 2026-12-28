using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopMate.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCreditLimitHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CreditLimitHistory",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    PreviousCreditLimit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    NewCreditLimit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ChangedByUserId = table.Column<int>(type: "int", nullable: false),
                    ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CreditLimitHistory", x => x.Id);
                    table.CheckConstraint("CK_CreditLimitHistory_Changed", "[PreviousCreditLimit] IS NULL OR [PreviousCreditLimit] <> [NewCreditLimit]");
                    table.CheckConstraint("CK_CreditLimitHistory_NewCreditLimit", "[NewCreditLimit] >= 0");
                    table.CheckConstraint("CK_CreditLimitHistory_PreviousCreditLimit", "[PreviousCreditLimit] IS NULL OR [PreviousCreditLimit] >= 0");
                    table.ForeignKey(
                        name: "FK_CreditLimitHistory_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CreditLimitHistory_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CreditLimitHistory_ChangedByUserId",
                table: "CreditLimitHistory",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CreditLimitHistory_CustomerId_ChangedAt",
                table: "CreditLimitHistory",
                columns: new[] { "CustomerId", "ChangedAt", "Id" },
                descending: new[] { false, true, true });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CreditLimitHistory");
        }
    }
}
