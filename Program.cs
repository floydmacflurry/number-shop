using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Avalonia;

// ГЛАВНОЕ МЕНЮ И CRUD

// Основная часть приложения содержит меню, операции и проверки.
public static partial class Program
{
    // Количество номеров на одной странице.
    private const int PageSize = 5;

    // Разрешённые буквы и цифры российского гражданского номера.
    private static readonly Regex NumberFormat = new("^[АВЕКМНОРСТУХ][0-9]{3}[АВЕКМНОРСТУХ]{2}[0-9]{2,3}$");

    // БЛОК 1. Запуск и меню

    // Точка входа выбирает меню или встроенные проверки.
    public static async Task Main(string[] args)
    {
        // Демонстрационные данные добавляются отдельной командой.
        if (args.Contains("--seed-demo")) await DemoDataSeeder.SeedAsync();
        // Проверки запускаются отдельно и используют временную базу.
        else if (args.Contains("--self-test")) await RunChecksAsync();
        // Старое меню остаётся доступно для CRM-команд.
        else if (args.Contains("--cli")) await RunMenuAsync();
        // Обычный запуск открывает консольное меню.
        else AppBuilder.Configure<CarShop.App>().UsePlatformDetect().WithInterFont().LogToTrace().StartWithClassicDesktopLifetime(args);
    }

    // Запускает обычное меню и применяет уже созданные миграции.
    public static async Task RunMenuAsync()
    {
        // Контекст не удаляет базу и накатывает только недостающие миграции.
        await using var db = new AppDbContext();
        await db.Database.MigrateAsync();
        await db.CarNumbers.Where(number => number.Status == "")
            .ExecuteUpdateAsync(change => change.SetProperty(number => number.Status, number => number.IsSold ? "Продан" : "Свободен"));
        await db.Buyers.Where(buyer => buyer.CreatedAt == DateTime.MinValue)
            .ExecuteUpdateAsync(change => change.SetProperty(buyer => buyer.CreatedAt, DateTime.Now));

        // Меню повторяется, пока пользователь не выберет выход.
        while (true)
        {
            Console.WriteLine("\n=== МАГАЗИН АВТОМОБИЛЬНЫХ НОМЕРОВ ===");
            Console.WriteLine("1. Показать все номера");
            Console.WriteLine("2. Добавить номер");
            Console.WriteLine("3. Найти номер по ID");
            Console.WriteLine("4. Изменить номер");
            Console.WriteLine("5. Удалить номер");
            Console.WriteLine("6. Поиск по номеру");
            Console.WriteLine("7. Фильтр по региону и цене");
            Console.WriteLine("8. Показать проданные номера");
            Console.WriteLine("9. Показать свободные номера");
            Console.WriteLine("10. Добавить покупателя");
            Console.WriteLine("11. Показать покупателей");
            Console.WriteLine("12. Продать номер покупателю");
            Console.WriteLine("13. Выход");
            Console.WriteLine("14. Просмотр заказов CRM");
            Console.WriteLine("15. Создать заказ CRM");
            Console.WriteLine("16. Изменить статус заказа");
            Console.WriteLine("17. Удалить заказ");
            Console.WriteLine("18. Загрузить заказы в очередь");
            Console.WriteLine("19. Запустить Worker очереди");
            Console.WriteLine("20. Статистика очереди");
            Console.WriteLine("21. Экспорт / импорт / логи / файлы");
            Console.WriteLine("22. Изменить клиента");
            Console.WriteLine("23. Удалить клиента");

            // Неверный ввод не завершает программу.
            var choice = ReadInt("Выберите действие: ");
            switch (choice)
            {
                case 1: await ShowNumbersAsync(db, db.CarNumbers); break;
                case 2: await AddNumberAsync(db); break;
                case 3: await FindNumberAsync(db); break;
                case 4: await EditNumberAsync(db); break;
                case 5: await DeleteNumberAsync(db); break;
                case 6: await SearchNumberAsync(db); break;
                case 7: await FilterNumbersAsync(db); break;
                case 8: await ShowNumbersAsync(db, db.CarNumbers.Where(number => number.IsSold || number.Status == "Продан")); break;
                case 9: await ShowNumbersAsync(db, db.CarNumbers.Where(number => !number.IsSold && number.Status == "Свободен")); break;
                case 10: await AddBuyerAsync(db); break;
                case 11: await ShowBuyersAsync(db); break;
                case 12: await SellNumberAsync(db); break;
                case 13: return;
                case 14: await ShowOrdersAsync(); break;
                case 15: await CreateOrderAsync(); break;
                case 16: await ChangeOrderStatusAsync(); break;
                case 17: await DeleteOrderAsync(); break;
                case 18: await LoadOrdersQueueAsync(); break;
                case 19:
                    using (var source = new CancellationTokenSource())
                    {
                        Console.WriteLine("Нажмите Enter для остановки Worker.");
                        var worker = ProcessQueueAsync(source.Token);
                        Console.ReadLine(); source.Cancel(); await worker;
                    }
                    break;
                case 20: PrintQueueStats(); break;
                case 21:
                    Console.WriteLine("1 экспорт, 2 импорт, 3 запуск логов, 4 папка JSON, 5 показать логи");
                    var action = ReadInt("Действие: ");
                    if (action == 1) await ExportOrdersAsync();
                    else if (action == 2) await ImportOrdersAsync();
                    else if (action == 3)
                    {
                        using var source = new CancellationTokenSource();
                        var worker = LogWorkerAsync(source.Token);
                        Console.WriteLine("Логи работают. Нажмите Enter для остановки.");
                        Console.ReadLine(); source.Cancel(); await worker;
                    }
                    else if (action == 4) await ProcessJsonFolderAsync();
                    else if (action == 5)
                    {
                        if (File.Exists("crm_log.txt"))
                            foreach (var line in (await File.ReadAllLinesAsync("crm_log.txt")).TakeLast(20)) Console.WriteLine(line);
                        else Console.WriteLine("Файл логов пока не создан.");
                    }
                    else Console.WriteLine("Неизвестное действие.");
                    break;
                case 22: await EditBuyerAsync(db); break;
                case 23: await DeleteBuyerAsync(db); break;
                default: Console.WriteLine("Такого пункта меню нет."); break;
            }
        }
    }

    // БЛОК 2. Номера и поиск

    // Добавляет новый номер после проверки полей и уникальности.
    private static async Task AddNumberAsync(AppDbContext db)
    {
        // Пользователь вводит знак, цену и код региона.
        var number = new CarNumber
        {
            Number = NormalizeNumber(ReadText("Введите номер: ")),
            Price = ReadDecimal("Введите цену: "),
            Region = ReadInt("Введите код региона: "),
            Status = "Свободен"
        };

        // Data Annotations и дополнительные правила проверяются вместе.
        var errors = ValidateNumber(number);
        if (errors.Count > 0) { PrintErrors(errors); return; }

        // Дополнительная проверка даёт понятное сообщение до сохранения.
        if (await db.CarNumbers.AnyAsync(item => item.Number == number.Number))
        { Console.WriteLine("Такой номер уже есть в магазине."); return; }

        // AddAsync и SaveChangesAsync добавляют запись через EF Core.
        await db.CarNumbers.AddAsync(number);
        await db.SaveChangesAsync();
        Console.WriteLine($"Номер добавлен. Его ID: {number.Id}");
    }

    // Показывает одну запись по её первичному ключу.
    private static async Task FindNumberAsync(AppDbContext db)
    {
        // FindAsync ищет запись именно по первичному ключу.
        var number = await db.CarNumbers.FindAsync(ReadInt("Введите ID номера: "));
        if (number == null) { Console.WriteLine("Номер с таким ID не найден."); return; }

        // Для одной записи загружается связанный покупатель.
        if (number.BuyerId != null) await db.Entry(number).Reference(item => item.Buyer).LoadAsync();
        PrintNumber(ToDto(number));
    }

    // Изменяет знак, цену и регион существующего свободного номера.
    private static async Task EditNumberAsync(AppDbContext db)
    {
        // Существующий объект загружается и его ID не меняется.
        var number = await db.CarNumbers.FindAsync(ReadInt("Введите ID номера: "));
        if (number == null) { Console.WriteLine("Номер с таким ID не найден."); return; }
        if (number.IsSold) { Console.WriteLine("Проданный номер нельзя редактировать."); return; }
        if (await db.OrderItems.AnyAsync(item => item.LicensePlateId == number.Id))
        { Console.WriteLine("Номер связан с заказом, редактирование запрещено."); return; }

        // Для простоты все три поля вводятся заново.
        number.Number = NormalizeNumber(ReadText("Новый номер: "));
        number.Price = ReadDecimal("Новая цена: ");
        number.Region = ReadInt("Новый код региона: ");
        number.Status = ReadText("Статус (Свободен/Забронирован): ");
        if (number.Status != "Свободен" && number.Status != "Забронирован")
        { Console.WriteLine("Номер можно редактировать только как свободный или забронированный."); return; }
        var errors = ValidateNumber(number);
        if (errors.Count > 0) { PrintErrors(errors); return; }

        // Проверяем, что такой знак не принадлежит другой записи.
        if (await db.CarNumbers.AnyAsync(item => item.Number == number.Number && item.Id != number.Id))
        { Console.WriteLine("Такой номер уже есть в магазине."); return; }

        // EF Core сохранит изменения загруженного объекта.
        await db.SaveChangesAsync();
        Console.WriteLine("Изменения сохранены.");
    }

    // Удаляет запись только после проверки, что она существует.
    private static async Task DeleteNumberAsync(AppDbContext db)
    {
        // FindAsync возвращает запись или null.
        var number = await db.CarNumbers.FindAsync(ReadInt("Введите ID номера: "));
        if (number == null) { Console.WriteLine("Номер с таким ID не найден."); return; }
        if (number.IsSold) { Console.WriteLine("Проданный номер нельзя удалить."); return; }
        if (number.Status == "Забронирован" || await db.OrderItems.AnyAsync(item => item.LicensePlateId == number.Id))
        { Console.WriteLine("Номер связан с заказом или забронирован, удаление запрещено."); return; }
        if (ReadText("Подтвердить удаление (да/нет): ").ToLowerInvariant() != "да") { Console.WriteLine("Удаление отменено."); return; }

        // Remove и SaveChangesAsync выполняют удаление через EF Core.
        db.CarNumbers.Remove(number);
        try { await db.SaveChangesAsync(); Console.WriteLine("Номер удалён."); }
        catch (DbUpdateException) { Console.WriteLine("Удаление запрещено связями базы данных."); }
    }

    // Ищет номера, в которых встречается введённая строка.
    private static async Task SearchNumberAsync(AppDbContext db)
    {
        // Пробелы убираются, а буквы приводятся к верхнему регистру.
        var search = NormalizeNumber(ReadText("Введите часть номера: "));
        await ShowNumbersAsync(db, db.CarNumbers.Where(number => number.Number.Contains(search)));
    }

    // Фильтрует номера по региону и заданному диапазону цены.
    private static async Task FilterNumbersAsync(AppDbContext db)
    {
        // Запрос остаётся IQueryable, поэтому фильтрация выполняется в SQLite.
        IQueryable<CarNumber> query = db.CarNumbers;
        var regionText = ReadText("Код региона (Enter — любой): ");
        if (int.TryParse(regionText, out var region)) query = query.Where(number => number.Region == region);
        var minText = ReadText("Минимальная цена (Enter — без ограничения): ");
        if (decimal.TryParse(minText, out var minPrice)) query = query.Where(number => number.Price >= minPrice);
        var maxText = ReadText("Максимальная цена (Enter — без ограничения): ");
        if (decimal.TryParse(maxText, out var maxPrice)) query = query.Where(number => number.Price <= maxPrice);
        await ShowNumbersAsync(db, query);
    }

    // Выводит страницу результатов, не загружая весь список.
    private static async Task ShowNumbersAsync(AppDbContext db, IQueryable<CarNumber> query)
    {
        // Сначала считаем число результатов в базе.
        var count = await query.CountAsync();
        if (count == 0) { Console.WriteLine("Записей не найдено."); return; }
        var pages = (int)Math.Ceiling(count / (double)PageSize);
        var page = ReadInt($"Страница от 1 до {pages}: ");
        if (page < 1 || page > pages) { Console.WriteLine("Такой страницы нет."); return; }

        // Include загружает покупателей, а Skip и Take выполняют пагинацию в БД.
        var numbers = await query.Include(number => number.Buyer)
            .OrderBy(number => number.Id)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync();

        // DTO отделяет данные вывода от сущности базы.
        foreach (var number in numbers) PrintNumber(ToDto(number));
        Console.WriteLine($"Страница {page} из {pages}; всего записей: {count}.");
    }

    // БЛОК 3. Клиенты

    // Добавляет покупателя после проверки обязательных полей.
    private static async Task AddBuyerAsync(AppDbContext db)
    {
        // Имя и телефон сохраняются в отдельной таблице.
        var buyer = new Buyer { FullName = ReadText("Имя покупателя: "), Phone = ReadText("Телефон: "), Email = ReadText("Email: ") };
        if (string.IsNullOrWhiteSpace(buyer.Email)) buyer.Email = null;
        var errors = ValidateObject(buyer);
        if (errors.Count > 0) { PrintErrors(errors); return; }
        if (await db.Buyers.AnyAsync(item => item.Phone == buyer.Phone)) { Console.WriteLine("Клиент с таким телефоном уже есть."); return; }
        await db.Buyers.AddAsync(buyer);
        await db.SaveChangesAsync();
        Console.WriteLine($"Покупатель добавлен. Его ID: {buyer.Id}");
    }

    // Изменяет карточку клиента.
    private static async Task EditBuyerAsync(AppDbContext db)
    {
        var buyer = await db.Buyers.FindAsync(ReadInt("ID клиента: "));
        if (buyer == null) { Console.WriteLine("Клиент не найден."); return; }
        buyer.FullName = ReadText("Новое ФИО: ");
        buyer.Phone = ReadText("Новый телефон: ");
        buyer.Email = ReadText("Новый email: ");
        if (string.IsNullOrWhiteSpace(buyer.Email)) buyer.Email = null;
        var errors = ValidateObject(buyer);
        if (errors.Count > 0) { PrintErrors(errors); return; }
        await db.SaveChangesAsync();
        Console.WriteLine("Карточка клиента изменена.");
    }

    // Удаляет клиента без истории заказов.
    private static async Task DeleteBuyerAsync(AppDbContext db)
    {
        var buyer = await db.Buyers.FindAsync(ReadInt("ID клиента: "));
        if (buyer == null) { Console.WriteLine("Клиент не найден."); return; }
        if (await db.Orders.AnyAsync(order => order.ClientId == buyer.Id))
        { Console.WriteLine("Нельзя удалить клиента с историей заказов."); return; }
        if (await db.CarNumbers.AnyAsync(number => number.BuyerId == buyer.Id))
        { Console.WriteLine("Нельзя удалить клиента, связанного с проданным номером."); return; }
        if (ReadText("Подтвердить удаление (да/нет): ").ToLowerInvariant() != "да") { Console.WriteLine("Удаление отменено."); return; }
        db.Buyers.Remove(buyer);
        try { await db.SaveChangesAsync(); Console.WriteLine("Клиент удалён."); }
        catch (DbUpdateException) { Console.WriteLine("Клиента нельзя удалить из-за связей."); }
    }

    // Показывает покупателей и количество связанных с ними номеров.
    private static async Task ShowBuyersAsync(AppDbContext db)
    {
        // Include загружает связанные номера одним запросом.
        var buyers = await db.Buyers.Include(buyer => buyer.CarNumbers).OrderBy(buyer => buyer.Id).ToListAsync();
        if (buyers.Count == 0) { Console.WriteLine("Покупателей пока нет."); return; }
        foreach (var buyer in buyers)
        {
            var numbers = string.Join(", ", buyer.CarNumbers.Select(number => number.Number));
            Console.WriteLine($"ID {buyer.Id}: {buyer.FullName}, {buyer.Phone}, {buyer.Email ?? "нет email"}; номеров: {buyer.CarNumbers.Count}; {numbers}");
        }
    }

    // БЛОК 4. Оформление продажи

    // Оформляет продажу и связывает номер с покупателем.
    private static async Task SellNumberAsync(AppDbContext db)
    {
        // Оба идентификатора проверяются до изменения записи.
        var number = await db.CarNumbers.FindAsync(ReadInt("ID свободного номера: "));
        if (number == null) { Console.WriteLine("Номер не найден."); return; }
        if (number.IsSold || number.Status != "Свободен") { Console.WriteLine("Этот номер уже продан или забронирован."); return; }
        var buyer = await db.Buyers.FindAsync(ReadInt("ID покупателя: "));
        if (buyer == null) { Console.WriteLine("Покупатель не найден."); return; }

        // Наличие найденного покупателя требуется для оформления продажи.
        number.IsSold = true;
        number.Status = "Продан";
        number.BuyerId = buyer.Id;
        await db.SaveChangesAsync();
        Console.WriteLine($"Номер {number.Number} продан покупателю {buyer.FullName}.");
    }

    // БЛОК 5. Проверка и ввод

    // Проверяет номер с помощью Data Annotations и дополнительных правил.
    private static List<string> ValidateNumber(CarNumber number)
    {
        // Сначала проверяются атрибуты сущности.
        var errors = ValidateObject(number);
        if (!NumberFormat.IsMatch(number.Number)) errors.Add("Номер должен иметь формат А123ВС77 или А123ВС777 и допустимые буквы.");
        var regionText = Regex.Match(number.Number, "[0-9]{2,3}$").Value;
        if (int.TryParse(regionText, out var numberRegion) && numberRegion != number.Region)
            errors.Add("Код региона в номере и поле региона должны совпадать.");
        return errors;
    }

    // Запускает стандартную проверку атрибутов Data Annotations.
    private static List<string> ValidateObject(object value)
    {
        // Validator собирает все найденные ошибки сразу.
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(value, new ValidationContext(value), results, validateAllProperties: true);
        return results.Select(result => result.ErrorMessage ?? "Некорректное значение.").ToList();
    }

    // Преобразует сущность в небольшой объект для печати.
    private static CarNumberDto ToDto(CarNumber number) => new()
    {
        Id = number.Id,
        Number = number.Number,
        Price = number.Price,
        Region = number.Region,
        Status = number.Status,
        BuyerInfo = number.Buyer == null ? "—" : $"{number.Buyer.FullName}, {number.Buyer.Phone}"
    };

    // Выводит сведения об одном номере.
    private static void PrintNumber(CarNumberDto number)
    {
        var status = number.Status;
        Console.WriteLine($"ID {number.Id}: {number.Number}; регион {number.Region}; {number.Price:C}; {status}; покупатель: {number.BuyerInfo}");
    }

    // Показывает ошибки проверки на русском языке.
    private static void PrintErrors(IEnumerable<string> errors)
    {
        foreach (var error in errors) Console.WriteLine($"Ошибка: {error}");
    }

    // Убирает пробелы и нормализует регистр номера.
    private static string NormalizeNumber(string value) => Regex.Replace(value, @"\s+", "").ToUpperInvariant();

    // Читает текст, не возвращая null.
    private static string ReadText(string prompt)
    {
        Console.Write(prompt);
        return Console.ReadLine()?.Trim() ?? "";
    }

    // Повторяет ввод, пока пользователь не введёт целое число.
    private static int ReadInt(string prompt)
    {
        while (true)
        {
            var value = ReadText(prompt);
            if (int.TryParse(value, out var number)) return number;
            Console.WriteLine("Введите целое число.");
        }
    }

    // Повторяет ввод, пока пользователь не введёт десятичное число.
    private static decimal ReadDecimal(string prompt)
    {
        while (true)
        {
            var value = ReadText(prompt);
            if (decimal.TryParse(value, out var number)) return number;
            Console.WriteLine("Введите цену числом, например 150000.");
        }
    }

}
