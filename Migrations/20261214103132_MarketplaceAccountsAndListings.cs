using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarShop.Migrations
{
    /// <inheritdoc />
    public partial class MarketplaceAccountsAndListings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "CarNumbers",
                type: "TEXT",
                nullable: false,
                defaultValue: "Обычный");

            migrationBuilder.AddColumn<string>(
                name: "Description",
                table: "CarNumbers",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ListingTitle",
                table: "CarNumbers",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "SellerAccountId",
                table: "CarNumbers",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ShopAccounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Email = table.Column<string>(type: "TEXT", maxLength: 120, nullable: false),
                    PasswordHash = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    DisplayName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    BuyerId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShopAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShopAccounts_Buyers_BuyerId",
                        column: x => x.BuyerId,
                        principalTable: "Buyers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FavoriteNumbers",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AccountId = table.Column<int>(type: "INTEGER", nullable: false),
                    CarNumberId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FavoriteNumbers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FavoriteNumbers_CarNumbers_CarNumberId",
                        column: x => x.CarNumberId,
                        principalTable: "CarNumbers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FavoriteNumbers_ShopAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "ShopAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FavoriteNumbers_AccountId_CarNumberId",
                table: "FavoriteNumbers",
                columns: new[] { "AccountId", "CarNumberId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FavoriteNumbers_CarNumberId",
                table: "FavoriteNumbers",
                column: "CarNumberId");

            migrationBuilder.CreateIndex(
                name: "IX_ShopAccounts_BuyerId",
                table: "ShopAccounts",
                column: "BuyerId");

            migrationBuilder.CreateIndex(
                name: "IX_ShopAccounts_Email",
                table: "ShopAccounts",
                column: "Email",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "FavoriteNumbers");

            migrationBuilder.DropTable(
                name: "ShopAccounts");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "CarNumbers");

            migrationBuilder.DropColumn(
                name: "Description",
                table: "CarNumbers");

            migrationBuilder.DropColumn(
                name: "ListingTitle",
                table: "CarNumbers");

            migrationBuilder.DropColumn(
                name: "SellerAccountId",
                table: "CarNumbers");
        }
    }
}
