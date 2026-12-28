using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopMate.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddIdempotencyKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "Payments",
                type: "varchar(100)",
                unicode: false,
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyRequestHash",
                table: "Payments",
                type: "char(64)",
                unicode: false,
                fixedLength: true,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyKey",
                table: "CreditSales",
                type: "varchar(100)",
                unicode: false,
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IdempotencyRequestHash",
                table: "CreditSales",
                type: "char(64)",
                unicode: false,
                fixedLength: true,
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "UX_Payments_IdempotencyKey",
                table: "Payments",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Idempotency",
                table: "Payments",
                sql: "([IdempotencyKey] IS NULL AND [IdempotencyRequestHash] IS NULL) OR ([IdempotencyKey] IS NOT NULL AND [IdempotencyRequestHash] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "UX_CreditSales_IdempotencyKey",
                table: "CreditSales",
                column: "IdempotencyKey",
                unique: true,
                filter: "[IdempotencyKey] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CreditSales_Idempotency",
                table: "CreditSales",
                sql: "([IdempotencyKey] IS NULL AND [IdempotencyRequestHash] IS NULL) OR ([IdempotencyKey] IS NOT NULL AND [IdempotencyRequestHash] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_Payments_IdempotencyKey",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Idempotency",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "UX_CreditSales_IdempotencyKey",
                table: "CreditSales");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CreditSales_Idempotency",
                table: "CreditSales");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "IdempotencyRequestHash",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "IdempotencyKey",
                table: "CreditSales");

            migrationBuilder.DropColumn(
                name: "IdempotencyRequestHash",
                table: "CreditSales");
        }
    }
}
