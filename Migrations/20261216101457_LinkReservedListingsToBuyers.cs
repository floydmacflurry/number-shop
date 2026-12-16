using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CarShop.Migrations
{
    /// <inheritdoc />
    public partial class LinkReservedListingsToBuyers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Сохраняем резерв и восстанавливаем покупателя только для однозначно связанного заказа.
            migrationBuilder.Sql("""
                UPDATE CarNumbers
                SET BuyerId = (
                    SELECT Orders.ClientId
                    FROM OrderItems
                    INNER JOIN Orders ON Orders.Id = OrderItems.OrderId
                    WHERE OrderItems.LicensePlateId = CarNumbers.Id
                      AND Orders.Status IN ('Новый', 'Ожидает оплаты')
                )
                WHERE Status = 'Забронирован'
                  AND BuyerId IS NULL
                  AND (
                    SELECT COUNT(*)
                    FROM OrderItems
                    INNER JOIN Orders ON Orders.Id = OrderItems.OrderId
                    WHERE OrderItems.LicensePlateId = CarNumbers.Id
                      AND Orders.Status IN ('Новый', 'Ожидает оплаты')
                  ) = 1;
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CarNumbers_ReservationBuyer",
                table: "CarNumbers",
                sql: "\"Status\" != 'Забронирован' OR \"BuyerId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CarNumbers_ReservationBuyer",
                table: "CarNumbers");
        }
    }
}
