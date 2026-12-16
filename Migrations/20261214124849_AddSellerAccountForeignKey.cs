using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarShop.Migrations
{
    /// <inheritdoc />
    public partial class AddSellerAccountForeignKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_CarNumbers_SellerAccountId",
                table: "CarNumbers",
                column: "SellerAccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_CarNumbers_ShopAccounts_SellerAccountId",
                table: "CarNumbers",
                column: "SellerAccountId",
                principalTable: "ShopAccounts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CarNumbers_ShopAccounts_SellerAccountId",
                table: "CarNumbers");

            migrationBuilder.DropIndex(
                name: "IX_CarNumbers_SellerAccountId",
                table: "CarNumbers");
        }
    }
}
