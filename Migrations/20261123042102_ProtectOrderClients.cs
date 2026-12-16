using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarShop.Migrations
{
    /// <inheritdoc />
    public partial class ProtectOrderClients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Buyers_ClientId",
                table: "Orders");

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Buyers_ClientId",
                table: "Orders",
                column: "ClientId",
                principalTable: "Buyers",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Buyers_ClientId",
                table: "Orders");

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Buyers_ClientId",
                table: "Orders",
                column: "ClientId",
                principalTable: "Buyers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
