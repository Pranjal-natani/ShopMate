using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopMate.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInitialShopkeeper : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ShopkeeperUserId",
                table: "Shops",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Shops_ShopkeeperUserId",
                table: "Shops",
                column: "ShopkeeperUserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Shops_AspNetUsers_ShopkeeperUserId",
                table: "Shops",
                column: "ShopkeeperUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Shops_AspNetUsers_ShopkeeperUserId",
                table: "Shops");

            migrationBuilder.DropIndex(
                name: "IX_Shops_ShopkeeperUserId",
                table: "Shops");

            migrationBuilder.DropColumn(
                name: "ShopkeeperUserId",
                table: "Shops");
        }
    }
}
