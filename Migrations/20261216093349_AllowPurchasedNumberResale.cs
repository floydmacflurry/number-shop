using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarShop.Migrations
{
    /// <inheritdoc />
    public partial class AllowPurchasedNumberResale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CarNumbers_Number",
                table: "CarNumbers");

            migrationBuilder.CreateIndex(
                name: "IX_CarNumbers_Number",
                table: "CarNumbers",
                column: "Number",
                unique: true,
                filter: "\"IsSold\" = 0 AND \"Status\" IN ('Свободен', 'Забронирован')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CarNumbers_Number",
                table: "CarNumbers");

            migrationBuilder.CreateIndex(
                name: "IX_CarNumbers_Number",
                table: "CarNumbers",
                column: "Number",
                unique: true);
        }
    }
}
