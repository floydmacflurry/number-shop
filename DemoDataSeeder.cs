using Microsoft.EntityFrameworkCore;

// Заполняет существующую базу демонстрационными данными.
public static class DemoDataSeeder
{
    private sealed record BuyerData(string FullName, string Phone, string Email, int DaysAgo);
    private sealed record NumberData(string Number, int Region, decimal Price, int DaysAgo);
    private sealed record OrderData(int NumberIndex, int BuyerIndex, string Status, int DaysAgo, decimal Discount);

    private static readonly BuyerData[] Buyers =
    {
        new("Александр Воронов", "+7 900 000-01-01", "alex.voronov@demo.number-shop.test", 180),
        new("Мария Соколова", "+7 900 000-01-02", "maria.sokolova@demo.number-shop.test", 172),
        new("Дмитрий Крылов", "+7 900 000-01-03", "dmitry.krylov@demo.number-shop.test", 160),
        new("Елена Орлова", "+7 900 000-01-04", "elena.orlova@demo.number-shop.test", 151),
        new("Иван Белов", "+7 900 000-01-05", "ivan.belov@demo.number-shop.test", 140),
        new("Наталья Фомина", "+7 900 000-01-06", "natalia.fomina@demo.number-shop.test", 132),
        new("Сергей Миронов", "+7 900 000-01-07", "sergey.mironov@demo.number-shop.test", 120),
        new("Ольга Кузнецова", "+7 900 000-01-08", "olga.kuznetsova@demo.number-shop.test", 111),
        new("Павел Егоров", "+7 900 000-01-09", "pavel.egorov@demo.number-shop.test", 100),
        new("Татьяна Волкова", "+7 900 000-01-10", "tatiana.volkova@demo.number-shop.test", 92),
        new("Андрей Захаров", "+7 900 000-01-11", "andrey.zakharov@demo.number-shop.test", 80),
        new("Ирина Павлова", "+7 900 000-01-12", "irina.pavlova@demo.number-shop.test", 71),
        new("Михаил Семёнов", "+7 900 000-01-13", "mihail.semenov@demo.number-shop.test", 60),
        new("Светлана Никитина", "+7 900 000-01-14", "svetlana.nikitina@demo.number-shop.test", 52),
        new("Роман Макаров", "+7 900 000-01-15", "roman.makarov@demo.number-shop.test", 40),
        new("Юлия Андреева", "+7 900 000-01-16", "ulia.andreeva@demo.number-shop.test", 32),
        new("Владимир Гусев", "+7 900 000-01-17", "vladimir.gusev@demo.number-shop.test", 20),
        new("Ксения Лебедева", "+7 900 000-01-18", "ksenia.lebedeva@demo.number-shop.test", 14),
        new("Денис Титов", "+7 900 000-01-19", "denis.titov@demo.number-shop.test", 8),
        new("Алина Белова", "+7 900 000-01-20", "alina.belova@demo.number-shop.test", 3)
    };

    private static readonly NumberData[] Numbers =
    {
        new("А123ВС66", 66, 18000, 90), new("В777ОР96", 96, 245000, 88),
        new("Е505КХ02", 2, 52000, 85), new("М010ММ77", 77, 310000, 82),
        new("К321АВ178", 178, 22000, 80), new("О909ОО196", 196, 185000, 78),
        new("Р444СТ66", 66, 138000, 74), new("Т707УК02", 2, 67000, 72),
        new("Н123ЕН96", 96, 19000, 70), new("С888ОР77", 77, 265000, 68),
        new("У212ХА50", 50, 36000, 65), new("А555АА99", 99, 420000, 62),
        new("В234ЕК66", 66, 21000, 60), new("Е111КМ96", 96, 155000, 58),
        new("К808КК02", 2, 205000, 56), new("М456ОР178", 178, 24000, 54),
        new("Н999НН77", 77, 490000, 52), new("О303УТ196", 196, 33000, 50),
        new("Р101РС66", 66, 47000, 48), new("С222СА02", 2, 175000, 46),
        new("Т333ТВ96", 96, 168000, 44), new("У654ХМ77", 77, 23000, 42),
        new("А909ЕК50", 50, 58000, 40), new("В111ВВ99", 99, 510000, 38),
        new("Е234МН66", 66, 20000, 36), new("К777КТ96", 96, 285000, 34),
        new("М202МС02", 2, 39000, 32), new("Н555ОР178", 178, 148000, 30),
        new("О121ОО77", 77, 225000, 28), new("Р888РР196", 196, 390000, 26),
        new("С345ТУ66", 66, 19000, 24), new("Т606ТК02", 2, 63000, 22),
        new("У777УХ96", 96, 295000, 20), new("А432ВС77", 77, 22000, 18),
        new("В505ВМ50", 50, 72000, 16), new("Е999ЕЕ99", 99, 455000, 14),
        new("К246МН66", 66, 18000, 12), new("М888МР96", 96, 275000, 10),
        new("Н404НК02", 2, 41000, 7), new("О777ОС178", 178, 320000, 4)
    };

    // 15 заказов используют разные номера, поэтому один номер не продаётся дважды.
    private static readonly OrderData[] Orders =
    {
        new(0, 0, "Завершён", 75, 0), new(1, 1, "Завершён", 70, 5000),
        new(2, 2, "Завершён", 65, 0), new(3, 3, "В обработке", 55, 0),
        new(4, 4, "В обработке", 50, 1000), new(5, 5, "В обработке", 45, 0),
        new(6, 6, "Оплачен", 35, 0), new(7, 7, "Оплачен", 30, 2000),
        new(8, 8, "Оплачен", 25, 0), new(9, 9, "Ожидает оплаты", 18, 0),
        new(10, 10, "Ожидает оплаты", 12, 0), new(11, 11, "Ожидает оплаты", 8, 500),
        new(12, 12, "Новый", 5, 0), new(13, 13, "Новый", 2, 0),
        new(14, 14, "Отменён", 1, 0)
    };

    public static async Task SeedAsync()
    {
        await using var db = new AppDbContext();
        await db.Database.MigrateAsync();

        // Покупатели ищутся по демонстрационному email и не дублируются.
        var buyerIds = new List<int>();
        foreach (var buyerData in Buyers)
        {
            var buyer = await db.Buyers.FirstOrDefaultAsync(item => item.Email == buyerData.Email);
            if (buyer == null)
            {
                buyer = new Buyer
                {
                    FullName = buyerData.FullName,
                    Phone = buyerData.Phone,
                    Email = buyerData.Email,
                    CreatedAt = DateTime.Now.Date.AddDays(-buyerData.DaysAgo)
                };
                db.Buyers.Add(buyer);
                await db.SaveChangesAsync();
            }
            buyerIds.Add(buyer.Id);
        }

        // Номер уникален в базе, при повторном запуске он пропускается.
        var numberIds = new List<int>();
        foreach (var numberData in Numbers)
        {
            var number = await db.CarNumbers.FirstOrDefaultAsync(item => item.Number == numberData.Number);
            if (number == null)
            {
                number = new CarNumber
                {
                    Number = numberData.Number,
                    Region = numberData.Region,
                    Price = numberData.Price,
                    CreatedAt = DateTime.Now.Date.AddDays(-numberData.DaysAgo),
                    Status = "Свободен"
                };
                db.CarNumbers.Add(number);
                await db.SaveChangesAsync();
            }
            numberIds.Add(number.Id);
        }

        // Заказ ищется по номеру: у каждого номера может быть только одна демонстрационная сделка.
        foreach (var orderData in Orders)
        {
            var numberId = numberIds[orderData.NumberIndex];
            var existing = await db.OrderItems.AnyAsync(item => item.LicensePlateId == numberId && item.Order!.Client!.Email != null && item.Order.Client.Email.EndsWith("@demo.number-shop.test"));
            if (existing) continue;

            var buyerId = buyerIds[orderData.BuyerIndex];
            var number = await db.CarNumbers.FindAsync(numberId);
            if (number == null) continue;

            var price = Math.Max(0, number.Price - orderData.Discount);
            var order = new Order
            {
                ClientId = buyerId,
                OrderDate = DateTime.Now.Date.AddDays(-orderData.DaysAgo),
                Status = orderData.Status,
                TotalPrice = price,
                Items = { new OrderItem { LicensePlateId = numberId, Price = price } }
            };
            if (orderData.Status is "Оплачен" or "В обработке" or "Завершён")
            {
                number.IsSold = true;
                number.Status = "Продан";
                number.BuyerId = buyerId;
            }
            else if (orderData.Status is "Новый" or "Ожидает оплаты")
            {
                number.Status = "Забронирован";
            }
            else
            {
                number.Status = "Свободен";
            }
            db.Orders.Add(order);
            await db.SaveChangesAsync();
        }

        Console.WriteLine("Демонстрационные данные готовы.");
        Console.WriteLine($"Покупателей: {await db.Buyers.CountAsync()}; номеров: {await db.CarNumbers.CountAsync()}; заказов: {await db.Orders.CountAsync()}; позиций заказов: {await db.OrderItems.CountAsync()}.");
    }
}
