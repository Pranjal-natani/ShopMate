using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopMate.Data.Migrations
{
    /// <inheritdoc />
    public partial class HardenConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_CreditSales_CreditSaleId",
                table: "Notifications");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_Payments_PaymentId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Payments_CustomerId",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_PaymentId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "UX_Notifications_CreditSaleId_Type_Reminders",
                table: "Notifications");

            // Hand-added: SQL Server cannot change the collation of a column that a CHECK constraint references
            // (error 5074). EF rebuilds the unique index itself; the CHECKs are dropped here and re-added below.
            migrationBuilder.DropCheckConstraint(name: "CK_Payments_Idempotency", table: "Payments");
            migrationBuilder.DropCheckConstraint(name: "CK_CreditSales_Idempotency", table: "CreditSales");

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                table: "Payments",
                type: "varchar(100)",
                unicode: false,
                maxLength: 100,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "varchar(100)",
                oldUnicode: false,
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                table: "CreditSales",
                type: "varchar(100)",
                unicode: false,
                maxLength: 100,
                nullable: false,
                collation: "Latin1_General_100_BIN2",
                oldClrType: typeof(string),
                oldType: "varchar(100)",
                oldUnicode: false,
                oldMaxLength: 100);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Idempotency",
                table: "Payments",
                sql: "LEN([IdempotencyKey]) > 0 AND LEN([IdempotencyRequestHash]) = 64");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CreditSales_Idempotency",
                table: "CreditSales",
                sql: "LEN([IdempotencyKey]) > 0 AND LEN([IdempotencyRequestHash]) = 64");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Products_Unit",
                table: "Products",
                sql: "[Unit] IN ('Kg', 'Gram', 'Litre', 'Piece', 'Packet')");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_CustomerId_PaymentDate",
                table: "Payments",
                columns: new[] { "CustomerId", "PaymentDate", "Id" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Method",
                table: "Payments",
                sql: "[Method] IN ('Cash', 'Upi')");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_CreditSaleId_CustomerId",
                table: "Notifications",
                columns: new[] { "CreditSaleId", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_PaymentId_CustomerId",
                table: "Notifications",
                columns: new[] { "PaymentId", "CustomerId" });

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
                name: "CK_Notifications_ReadAt",
                table: "Notifications",
                sql: "([IsRead] = 1 AND [ReadAt] IS NOT NULL) OR ([IsRead] = 0 AND [ReadAt] IS NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Customers_Status",
                table: "Customers",
                sql: "[Status] IN ('Active', 'Inactive', 'Blocked')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CreditSaleItems_Unit",
                table: "CreditSaleItems",
                sql: "[Unit] IN ('Kg', 'Gram', 'Litre', 'Piece', 'Packet')");

            migrationBuilder.CreateIndex(
                name: "UX_CreditLimitHistory_CustomerId_FirstAssignment",
                table: "CreditLimitHistory",
                column: "CustomerId",
                unique: true,
                filter: "[PreviousCreditLimit] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_CreditSales_CreditSaleId_CustomerId",
                table: "Notifications",
                columns: new[] { "CreditSaleId", "CustomerId" },
                principalTable: "CreditSales",
                principalColumns: new[] { "Id", "CustomerId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_Payments_PaymentId_CustomerId",
                table: "Notifications",
                columns: new[] { "PaymentId", "CustomerId" },
                principalTable: "Payments",
                principalColumns: new[] { "Id", "CustomerId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_CreditSales_CreditSaleId_CustomerId",
                table: "Notifications");

            migrationBuilder.DropForeignKey(
                name: "FK_Notifications_Payments_PaymentId_CustomerId",
                table: "Notifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Products_Unit",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Payments_CustomerId_PaymentDate",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Method",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_CreditSaleId_CustomerId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_PaymentId_CustomerId",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "UX_Notifications_CreditSaleId_Type",
                table: "Notifications");

            migrationBuilder.DropIndex(
                name: "UX_Notifications_PaymentId",
                table: "Notifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Notifications_ReadAt",
                table: "Notifications");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Customers_Status",
                table: "Customers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CreditSaleItems_Unit",
                table: "CreditSaleItems");

            migrationBuilder.DropIndex(
                name: "UX_CreditLimitHistory_CustomerId_FirstAssignment",
                table: "CreditLimitHistory");

            // Hand-added, see Up.
            migrationBuilder.DropCheckConstraint(name: "CK_Payments_Idempotency", table: "Payments");
            migrationBuilder.DropCheckConstraint(name: "CK_CreditSales_Idempotency", table: "CreditSales");

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                table: "Payments",
                type: "varchar(100)",
                unicode: false,
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(100)",
                oldUnicode: false,
                oldMaxLength: 100,
                oldCollation: "Latin1_General_100_BIN2");

            migrationBuilder.AlterColumn<string>(
                name: "IdempotencyKey",
                table: "CreditSales",
                type: "varchar(100)",
                unicode: false,
                maxLength: 100,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(100)",
                oldUnicode: false,
                oldMaxLength: 100,
                oldCollation: "Latin1_General_100_BIN2");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Idempotency",
                table: "Payments",
                sql: "LEN([IdempotencyKey]) > 0 AND LEN([IdempotencyRequestHash]) = 64");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CreditSales_Idempotency",
                table: "CreditSales",
                sql: "LEN([IdempotencyKey]) > 0 AND LEN([IdempotencyRequestHash]) = 64");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_CustomerId",
                table: "Payments",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_PaymentId",
                table: "Notifications",
                column: "PaymentId");

            migrationBuilder.CreateIndex(
                name: "UX_Notifications_CreditSaleId_Type_Reminders",
                table: "Notifications",
                columns: new[] { "CreditSaleId", "Type" },
                unique: true,
                filter: "[Type] IN ('DueSoon', 'Overdue')");

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_CreditSales_CreditSaleId",
                table: "Notifications",
                column: "CreditSaleId",
                principalTable: "CreditSales",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Notifications_Payments_PaymentId",
                table: "Notifications",
                column: "PaymentId",
                principalTable: "Payments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
