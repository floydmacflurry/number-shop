using System.Collections.Concurrent;
using System.Text.Json;
using CarShop;
using Microsoft.EntityFrameworkCore;

// Дополнительные операции CRM.
public static partial class Program
{
    // БЛОК 1. Очереди CRM

    private static readonly ConcurrentQueue<int> OrderQueue = new();
    private static readonly ConcurrentQueue<string> LogQueue = new();
    private static int loadedOrders;
    private static int processedOrders;

    // БЛОК 2. Заказы

    private static async Task ShowOrdersAsync()
    {
        await using var db = new AppDbContext();
        var orders = await db.Orders.Include(order => order.Client).Include(order => order.Items).ThenInclude(item => item.LicensePlate)
            .OrderByDescending(order => order.OrderDate).Take(50).ToListAsync();
        foreach (var order in orders)
            Console.WriteLine($"#{order.Id} {order.Client?.FullName}; {order.Status}; {order.TotalPrice:C}; {string.Join(", ", order.Items.Select(item => item.LicensePlate?.Number))}");
        if (orders.Count == 0) Console.WriteLine("Заказов пока нет.");
    }

    private static async Task CreateOrderAsync()
    {
        await using var db = new AppDbContext();
        Console.Write("ID клиента: ");
        if (!int.TryParse(Console.ReadLine(), out var clientId) || await db.Buyers.FindAsync(clientId) is not { } client)
        { Console.WriteLine("Клиент не найден."); return; }
        Console.Write("ID номеров через пробел: ");
        var ids = (Console.ReadLine() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => int.TryParse(x, out var id) ? id : 0).Distinct().ToList();
        if (ids.Count == 0) { Console.WriteLine("Добавьте хотя бы один номер."); return; }
        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var plates = await db.CarNumbers.Where(p => ids.Contains(p.Id) && !p.IsSold && p.Status == "Свободен").ToListAsync();
            if (plates.Count != ids.Count) { Console.WriteLine("Некоторые номера отсутствуют или заняты."); return; }
            var order = new Order { ClientId = client.Id, Status = "Новый" };
            foreach (var plate in plates)
            {
                order.Items.Add(new OrderItem { LicensePlateId = plate.Id, Price = plate.Price });
                plate.Status = "Забронирован";
                plate.BuyerId = client.Id;
            }
            order.TotalPrice = order.Items.Sum(item => item.Price);
            await db.Orders.AddAsync(order);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            LogQueue.Enqueue($"Заказ создан: {order.Id}");
            Console.WriteLine($"Создан заказ #{order.Id}, сумма {order.TotalPrice:C}.");
        }
        catch (Exception error) { await transaction.RollbackAsync(); LogQueue.Enqueue($"Ошибка БД: {error.Message}"); Console.WriteLine("Не удалось создать заказ."); }
    }

    private static async Task ChangeOrderStatusAsync()
    {
        Console.Write("ID заказа: ");
        if (!int.TryParse(Console.ReadLine(), out var id)) { Console.WriteLine("Неверный ID."); return; }
        Console.WriteLine(string.Join(" / ", OrderStatuses.All));
        Console.Write("Новый статус: ");
        var status = Console.ReadLine() ?? "";
        if (!OrderStatuses.All.Contains(status)) { Console.WriteLine("Неизвестный статус."); return; }
        await using var db = new AppDbContext();
        var order = await db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id);
        if (order == null) { Console.WriteLine("Заказ не найден."); return; }
        if (order.Status == "Завершён" || order.Status == "Отменён") { Console.WriteLine("Заказ уже завершён или отменён."); return; }
        if (order.Status == "Новый" && status != "Ожидает оплаты" && status != "Отменён") { Console.WriteLine("Для нового заказа выберите оплату или отмену."); return; }
        if (order.Status == "Ожидает оплаты" && status == "Оплачен")
        { Console.WriteLine("Оплату нужно завершить через демонстрационное окно магазина."); return; }
        if (order.Status == "Ожидает оплаты" && status != "Отменён") { Console.WriteLine("Заказ ожидает оплаты."); return; }
        if (order.Status == "Оплачен" && status != "В обработке") { Console.WriteLine("После оплаты заказ передаётся в обработку."); return; }
        if (order.Status == "В обработке" && status != "Завершён") { Console.WriteLine("Заказ в обработке можно завершить."); return; }
        order.Status = status;
        if (status == "Оплачен" || status == "В обработке" || status == "Завершён")
            foreach (var item in order.Items) { var plate = await db.CarNumbers.FindAsync(item.LicensePlateId); if (plate != null) { plate.IsSold = true; plate.Status = "Продан"; } }
        if (status == "Отменён")
            foreach (var item in order.Items)
            {
                var plate = await db.CarNumbers.FindAsync(item.LicensePlateId);
                if (plate != null && !plate.IsSold) { plate.Status = "Свободен"; plate.BuyerId = null; }
            }
        await db.SaveChangesAsync();
        LogQueue.Enqueue($"Статус заказа {id}: {status}");
        Console.WriteLine("Статус сохранён.");
    }

    private static async Task DeleteOrderAsync()
    {
        Console.Write("ID заказа: ");
        if (!int.TryParse(Console.ReadLine(), out var id)) { Console.WriteLine("Неверный ID."); return; }
        await using var db = new AppDbContext();
        var order = await db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id);
        if (order == null) { Console.WriteLine("Заказ не найден."); return; }
        if (order.Status != "Новый" && order.Status != "Отменён") { Console.WriteLine("Удалять можно только новый или отменённый заказ."); return; }
        Console.Write("Подтвердить удаление (да/нет): ");
        if ((Console.ReadLine() ?? "").Trim().ToLowerInvariant() != "да") { Console.WriteLine("Удаление отменено."); return; }
        foreach (var item in order.Items)
        {
            var plate = await db.CarNumbers.FindAsync(item.LicensePlateId);
            if (plate != null && !plate.IsSold) { plate.Status = "Свободен"; plate.BuyerId = null; }
        }
        db.Orders.Remove(order);
        try
        {
            await db.SaveChangesAsync();
            LogQueue.Enqueue($"Заказ удалён: {id}");
            Console.WriteLine("Заказ удалён.");
        }
        catch (DbUpdateException error) { LogQueue.Enqueue($"Ошибка удаления заказа: {error.Message}"); Console.WriteLine("Удаление не выполнено из-за связей БД."); }
    }

    private static async Task LoadOrdersQueueAsync()
    {
        await using var db = new AppDbContext();
        var ids = await db.Orders.Where(o => o.Status == "Оплачен").OrderBy(o => o.Id).Select(o => o.Id).Take(100).ToListAsync();
        var queued = OrderQueue.ToArray().ToHashSet();
        var added = 0;
        foreach (var id in ids)
        {
            if (queued.Add(id)) { OrderQueue.Enqueue(id); added++; }
        }
        loadedOrders += added;
        Console.WriteLine($"В очередь добавлено: {added}.");
    }

    private static async Task ProcessQueueAsync(CancellationToken token)
    {
        LogQueue.Enqueue("Worker заказов запущен");
        try
        {
            while (!token.IsCancellationRequested)
            {
                if (!OrderQueue.TryDequeue(out var id)) break;
                try { await Task.Delay(250, token); }
                catch (OperationCanceledException) { OrderQueue.Enqueue(id); throw; }
                try
                {
                    if (await OrderService.StartProcessingAsync(id, cancellationToken: token)) processedOrders++;
                }
                catch (OperationCanceledException) { OrderQueue.Enqueue(id); throw; }
                catch (Exception error) { LogQueue.Enqueue($"Ошибка обработки заказа {id}: {error.Message}"); }
            }
        }
        catch (OperationCanceledException) { Console.WriteLine("Worker остановлен."); }
        finally { LogQueue.Enqueue("Worker заказов остановлен"); }
    }

    private static void PrintQueueStats() => Console.WriteLine($"Загружено {loadedOrders}; обработано {processedOrders}; в очереди {OrderQueue.Count}.");

    // БЛОК 3. JSON-файлы

    private static async Task ExportOrdersAsync()
    {
        try
        {
            await using var db = new AppDbContext();
            var orders = await db.Orders.Include(o => o.Client).Include(o => o.Items).ThenInclude(i => i.LicensePlate).Take(500).ToListAsync();
            var json = JsonSerializer.Serialize(orders.Select(o => new { o.Id, o.ClientId, o.OrderDate, o.Status, o.TotalPrice, Items = o.Items.Select(i => new { i.LicensePlateId, i.Price }) }), new JsonSerializerOptions { WriteIndented = true });
            await File.WriteAllTextAsync("orders_export.json", json);
            LogQueue.Enqueue("Экспорт заказов выполнен"); Console.WriteLine("Файл orders_export.json сохранён.");
        }
        catch (Exception error) { LogQueue.Enqueue($"Ошибка экспорта: {error.Message}"); Console.WriteLine("Ошибка экспорта файла."); }
    }

    private static async Task ImportOrdersAsync(string path = "orders_export.json", string? databasePath = null)
    {
        try
        {
            var json = await File.ReadAllTextAsync(path);
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException("Ожидался список заказов.");
            foreach (var element in document.RootElement.EnumerateArray())
            {
                try
                {
                    await using var db = databasePath == null ? new AppDbContext() : new AppDbContext(databasePath);
                    var clientId = element.GetProperty("ClientId").GetInt32();
                    var date = element.GetProperty("OrderDate").GetDateTime();
                    var status = element.GetProperty("Status").GetString() ?? "";
                    if (!OrderStatuses.All.Contains(status) || !await db.Buyers.AnyAsync(c => c.Id == clientId)) continue;

                    var items = element.GetProperty("Items").EnumerateArray().ToList();
                    if (items.Count == 0 || items.Any(item => !item.TryGetProperty("Price", out var price) || !price.TryGetDecimal(out var value) || value < 0 || value > 1000000000)) continue;
                    var plateIds = items.Select(item => item.GetProperty("LicensePlateId").GetInt32()).ToList();
                    if (plateIds.Distinct().Count() != plateIds.Count) continue;

                    var plates = await db.CarNumbers.Where(plate => plateIds.Contains(plate.Id)).ToListAsync();
                    if (plates.Count != plateIds.Count) continue;
                    if (await db.OrderItems.AnyAsync(item => plateIds.Contains(item.LicensePlateId) && item.Order!.Status != "Отменён")) continue;
                    if (status != "Отменён" && plates.Any(plate => plate.IsSold || plate.Status == "Забронирован")) continue;

                    var total = items.Sum(item => item.GetProperty("Price").GetDecimal());
                    if (await db.Orders.AnyAsync(o => o.ClientId == clientId && o.OrderDate == date && o.TotalPrice == total)) continue;
                    var order = new Order { ClientId = clientId, Status = status, OrderDate = date, TotalPrice = total };
                    foreach (var item in items) order.Items.Add(new OrderItem { LicensePlateId = item.GetProperty("LicensePlateId").GetInt32(), Price = item.GetProperty("Price").GetDecimal() });

                    await using var transaction = await db.Database.BeginTransactionAsync();
                    await db.Orders.AddAsync(order);
                    if (status == "Новый" || status == "Ожидает оплаты")
                        foreach (var plate in plates) { plate.Status = "Забронирован"; plate.BuyerId = clientId; }
                    if (status == "Оплачен" || status == "В обработке" || status == "Завершён")
                        foreach (var plate in plates) { plate.Status = "Продан"; plate.IsSold = true; plate.BuyerId = clientId; }
                    await db.SaveChangesAsync();
                    await transaction.CommitAsync();
                }
                catch (Exception error) { LogQueue.Enqueue($"Ошибка записи заказа из JSON: {error.Message}"); }
            }
            LogQueue.Enqueue("Импорт заказов выполнен"); Console.WriteLine("Импорт завершён.");
        }
        catch (Exception error) { LogQueue.Enqueue($"Ошибка импорта: {error.Message}"); Console.WriteLine("Файл повреждён или имеет неверный формат."); }
    }

    // БЛОК 4. Логирование

    private static async Task LogWorkerAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested || !LogQueue.IsEmpty)
            {
                var lines = new List<string>();
                while (lines.Count < 50 && LogQueue.TryDequeue(out var line)) lines.Add($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}");
                if (lines.Count > 0)
                {
                    try { await File.AppendAllLinesAsync("crm_log.txt", lines, CancellationToken.None); }
                    catch (Exception error)
                    {
                        foreach (var line in lines) LogQueue.Enqueue(line);
                        Console.WriteLine($"Ошибка записи лога: {error.Message}");
                        await Task.Delay(1000, token);
                    }
                }
                else await Task.Delay(300, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException error) { Console.WriteLine($"Ошибка лог-файла: {error.Message}"); }
    }

    // БЛОК 5. Несколько файлов

    private static async Task ProcessJsonFolderAsync()
    {
        Directory.CreateDirectory("orders_inbox");
        using var limit = new SemaphoreSlim(4);
        var results = new ConcurrentBag<string>();
        var tasks = Directory.GetFiles("orders_inbox", "*.json").Select(async file =>
        {
            await limit.WaitAsync();
            try { await ImportOrdersAsync(file); results.Add(file); }
            catch (Exception error) { results.Add($"Ошибка {file}: {error.Message}"); }
            finally { limit.Release(); }
        });
        await Task.WhenAll(tasks);
        Console.WriteLine($"Обработано файлов: {results.Count}.");
    }
}
