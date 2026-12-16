using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarShop.Migrations
{
    /// <inheritdoc />
    public partial class AddDatabaseIntegrityConstraints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderItems_OrderId",
                table: "OrderItems");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Amount",
                table: "Payments",
                sql: "CAST(\"Amount\" AS NUMERIC) BETWEEN 0 AND 1000000000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Status",
                table: "Payments",
                sql: "\"Status\" IN ('Успешно', 'Ошибка', 'Отменён', 'Возврат')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_Status",
                table: "Orders",
                sql: "\"Status\" IN ('Новый', 'Ожидает оплаты', 'Оплачен', 'В обработке', 'Завершён', 'Отменён')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Orders_TotalPrice",
                table: "Orders",
                sql: "CAST(\"TotalPrice\" AS NUMERIC) BETWEEN 0 AND 1000000000");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_OrderId_LicensePlateId",
                table: "OrderItems",
                columns: new[] { "OrderId", "LicensePlateId" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_OrderItems_Price",
                table: "OrderItems",
                sql: "CAST(\"Price\" AS NUMERIC) BETWEEN 0 AND 1000000000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarNumbers_Category",
                table: "CarNumbers",
                sql: "\"Category\" IN ('Обычный', 'Зеркальные', 'Одинаковые цифры', 'Одинаковые буквы', 'Премиальные')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarNumbers_Price",
                table: "CarNumbers",
                sql: "CAST(\"Price\" AS NUMERIC) BETWEEN 0 AND 1000000000");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarNumbers_Region",
                table: "CarNumbers",
                sql: "\"Region\" BETWEEN 1 AND 999");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarNumbers_SoldStatus",
                table: "CarNumbers",
                sql: "(\"IsSold\" = 1 AND \"Status\" IN ('Продан', 'Архивировано')) OR (\"IsSold\" = 0 AND \"Status\" IN ('Свободен', 'Забронирован', 'Снят с продажи', 'Архивировано'))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarNumbers_Status",
                table: "CarNumbers",
                sql: "\"Status\" IN ('Свободен', 'Забронирован', 'Продан', 'Снят с продажи', 'Архивировано')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Amount",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Status",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_Status",
                table: "Orders");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Orders_TotalPrice",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_OrderId_LicensePlateId",
                table: "OrderItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_OrderItems_Price",
                table: "OrderItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CarNumbers_Category",
                table: "CarNumbers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CarNumbers_Price",
                table: "CarNumbers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CarNumbers_Region",
                table: "CarNumbers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CarNumbers_SoldStatus",
                table: "CarNumbers");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CarNumbers_Status",
                table: "CarNumbers");

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_OrderId",
                table: "OrderItems",
                column: "OrderId");
        }
    }
}
