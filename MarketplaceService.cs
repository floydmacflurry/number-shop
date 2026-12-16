using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using System.Text.RegularExpressions;

namespace CarShop;

public enum ListingDeleteResult
{
    Deleted,
    KeptForHistory,
    PendingOrder,
    NotFound
}

public enum OrderCreateResult
{
    Created,
    OwnListing,
    Unavailable
}

public static class OrderService
{
    public static async Task<bool> CompleteDemoPaymentAsync(
        int accountId, int buyerId, int orderId, string? databasePath = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = databasePath == null ? new AppDbContext() : new AppDbContext(databasePath);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var order = await db.Orders.Include(item => item.Items)
            .FirstOrDefaultAsync(item => item.Id == orderId && item.ClientId == buyerId, cancellationToken);
        if (order == null || order.Status != "Ожидает оплаты"
            || !await db.ShopAccounts.AnyAsync(item => item.Id == accountId && item.BuyerId == buyerId, cancellationToken)
            || await db.Payments.AnyAsync(item => item.OrderId == orderId, cancellationToken))
            return false;

        var plateIds = order.Items.Select(item => item.LicensePlateId).ToArray();
        if (plateIds.Length == 0) return false;

        var updated = await db.Orders.Where(item => item.Id == orderId && item.ClientId == buyerId && item.Status == "Ожидает оплаты")
            .ExecuteUpdateAsync(update => update.SetProperty(item => item.Status, "Оплачен"), cancellationToken);
        if (updated != 1) return false;

        foreach (var item in order.Items)
        {
            var sold = await db.CarNumbers.Where(number => number.Id == item.LicensePlateId
                    && !number.IsSold && number.Status == "Забронирован" && number.BuyerId == buyerId)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(number => number.Status, "Продан")
                    .SetProperty(number => number.IsSold, true), cancellationToken);
            if (sold != 1)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }
        }

        db.Payments.Add(new Payment { OrderId = order.Id, Amount = order.TotalPrice, Status = "Успешно" });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public static async Task<bool> StartProcessingAsync(
        int orderId, string? databasePath = null, CancellationToken cancellationToken = default)
    {
        await using var db = databasePath == null ? new AppDbContext() : new AppDbContext(databasePath);
        var changed = await db.Orders
            .Where(order => order.Id == orderId && order.Status == "Оплачен")
            .ExecuteUpdateAsync(update => update.SetProperty(order => order.Status, "В обработке"), cancellationToken);
        return changed == 1;
    }

    public static async Task<bool> CancelPendingOrderAsync(
        int accountId, int buyerId, int orderId, string? databasePath = null)
    {
        await using var db = databasePath == null ? new AppDbContext() : new AppDbContext(databasePath);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var order = await db.Orders.Include(item => item.Items)
            .FirstOrDefaultAsync(item => item.Id == orderId && item.ClientId == buyerId);
        if (order == null || order.Status != "Ожидает оплаты") return false;
        if (!await db.ShopAccounts.AnyAsync(item => item.Id == accountId && item.BuyerId == buyerId)) return false;

        order.Status = "Отменён";
        foreach (var item in order.Items)
        {
            await db.CarNumbers.Where(number => number.Id == item.LicensePlateId
                    && !number.IsSold && number.Status == "Забронирован" && number.BuyerId == buyerId)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(number => number.Status, "Свободен")
                    .SetProperty(number => number.BuyerId, (int?)null));
        }
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return true;
    }
}

public static class ProfileService
{
    public static async Task UpdateAsync(int accountId, string name, string phone, string? databasePath = null)
    {
        name = name.Trim();
        phone = phone.Trim();
        if (name.Length is < 2 or > 100) throw new ArgumentException("Имя должно содержать 2–100 символов.");
        if (!Regex.IsMatch(phone, "^[+0-9 ()-]{7,20}$")) throw new ArgumentException("Проверьте номер телефона.");
        await using var db = databasePath == null ? new AppDbContext() : new AppDbContext(databasePath);
        var account = await db.ShopAccounts.FirstOrDefaultAsync(item => item.Id == accountId);
        if (account == null) throw new InvalidOperationException("Аккаунт не найден.");
        var buyer = await db.Buyers.FindAsync(account.BuyerId);
        if (buyer == null) throw new InvalidOperationException("Профиль не найден.");
        account.DisplayName = name;
        buyer.FullName = name;
        buyer.Phone = phone;
        await db.SaveChangesAsync();
    }
}

public static class MarketplaceService
{
    public static readonly string[] Categories =
        { "Обычный", "Зеркальные", "Одинаковые цифры", "Одинаковые буквы", "Премиальные" };

    public static string NormalizePlateNumber(string value) => new string((value ?? "")
        .Where(character => !char.IsWhiteSpace(character))
        .Select(character => char.ToUpperInvariant(character) switch
        {
            'A' => 'А', 'B' => 'В', 'E' => 'Е', 'K' => 'К', 'M' => 'М', 'H' => 'Н',
            'O' => 'О', 'P' => 'Р', 'C' => 'С', 'T' => 'Т', 'Y' => 'У', 'X' => 'Х',
            var normalized => normalized
        }).ToArray());

    public static async Task<int> CreateListingAsync(int accountId, string plate, int region,
        decimal price, string category, string title, string description, string? databasePath = null)
    {
        plate = NormalizePlateNumber(plate);
        if (!Regex.IsMatch(plate, "^[АВЕКМНОРСТУХ][0-9]{3}[АВЕКМНОРСТУХ]{2}[0-9]{2,3}$"))
            throw new ArgumentException("Проверьте формат номера.");
        if (region is < 1 or > 999) throw new ArgumentOutOfRangeException(nameof(region));
        if (!int.TryParse(Regex.Match(plate, @"\d{2,3}$").Value, out var plateRegion) || plateRegion != region)
            throw new ArgumentException("Регион не совпадает с номером.");
        if (price <= 0 || price > 1_000_000_000) throw new ArgumentOutOfRangeException(nameof(price));
        category = (category ?? "").Trim();
        if (!Categories.Contains(category, StringComparer.Ordinal))
            throw new ArgumentException("Выберите категорию из списка.");
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 120)
            throw new ArgumentException("Заголовок должен содержать от 1 до 120 символов.");
        if (description.Length > 2000) throw new ArgumentException("Описание должно быть не длиннее 2000 символов.");

        await using var db = CreateContext(databasePath);
        var sellerBuyerId = await db.ShopAccounts.Where(item => item.Id == accountId)
            .Select(item => (int?)item.BuyerId).FirstOrDefaultAsync();
        if (!sellerBuyerId.HasValue)
            throw new InvalidOperationException("Не удалось подтвердить владельца аккаунта.");

        if (await db.CarNumbers.AnyAsync(item => item.Number == plate
                && !item.IsSold && (item.Status == "Свободен" || item.Status == "Забронирован")))
            throw new InvalidOperationException("Это объявление уже выставлено или зарезервировано.");

        var numberExists = await db.CarNumbers.AnyAsync(item => item.Number == plate);
        if (numberExists)
        {
            var latestSale = await db.OrderItems
                .Where(item => item.LicensePlate!.Number == plate
                    && (item.Order!.Status == "Оплачен" || item.Order.Status == "В обработке" || item.Order.Status == "Завершён"))
                .OrderByDescending(item => item.Order!.OrderDate)
                .ThenByDescending(item => item.OrderId)
                .Select(item => new
                {
                    BuyerId = item.Order!.ClientId,
                    CurrentBuyerId = item.LicensePlate!.BuyerId,
                    item.LicensePlate.IsSold,
                    item.LicensePlate.Status
                })
                .FirstOrDefaultAsync();

            if (latestSale == null || latestSale.BuyerId != sellerBuyerId.Value
                || latestSale.CurrentBuyerId != sellerBuyerId.Value
                || !latestSale.IsSold || latestSale.Status != "Продан")
                throw new InvalidOperationException("Повторно выставить можно только номер, купленный в этом аккаунте.");
        }

        var number = new CarNumber
        {
            Number = plate, Region = region, Price = price, Status = "Свободен",
            SellerAccountId = accountId, Category = category, ListingTitle = title.Trim(),
            Description = description.Trim()
        };
        db.CarNumbers.Add(number);
        await db.SaveChangesAsync();
        return number.Id;
    }

    public static string GetCategory(CarNumber number)
    {
        if (number.Category != "Обычный") return number.Category;
        if (!TryReadPlate(number.Number, out var digits, out var letters)) return "Обычный";

        if (digits[0] == digits[1] && digits[1] == digits[2]) return "Одинаковые цифры";
        if (letters[0] == letters[1]) return "Одинаковые буквы";
        if (digits[0] == digits[2]) return "Зеркальные";
        if (number.Price >= 150000) return "Премиальные";
        return "Обычный";
    }

    public static bool IsInCategory(CarNumber number, string category) => GetCategory(number) == category;

    public static string NormalizeSearch(string value) => (value ?? "").Trim();

    public static bool TryParseFilters(string regionText, string minText, string maxText,
        out int? region, out decimal? minPrice, out decimal? maxPrice, out string error)
    {
        region = null;
        minPrice = null;
        maxPrice = null;
        error = "";
        if (!string.IsNullOrWhiteSpace(regionText))
        {
            if (!int.TryParse(regionText.Trim(), out var value) || value is < 1 or > 999)
                error = "Регион должен быть числом от 1 до 999.";
            else region = value;
        }
        if (error.Length == 0 && !string.IsNullOrWhiteSpace(minText))
        {
            if (!decimal.TryParse(minText.Trim(), out var value) || value < 0 || value > 1_000_000_000)
                error = "Минимальная цена должна быть от 0 до 1 000 000 000 ₽.";
            else minPrice = value;
        }
        if (error.Length == 0 && !string.IsNullOrWhiteSpace(maxText))
        {
            if (!decimal.TryParse(maxText.Trim(), out var value) || value < 0 || value > 1_000_000_000)
                error = "Максимальная цена должна быть от 0 до 1 000 000 000 ₽.";
            else maxPrice = value;
        }
        if (error.Length == 0 && minPrice.HasValue && maxPrice.HasValue && minPrice > maxPrice)
            error = "Минимальная цена не может быть выше максимальной.";
        return error.Length == 0;
    }

    public static bool MatchesSearch(CarNumber number, string search)
    {
        if (string.IsNullOrWhiteSpace(search)) return true;
        var term = NormalizeSearch(search);
        var numberTerm = string.Concat(term.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();
        return number.Number.Contains(numberTerm, StringComparison.OrdinalIgnoreCase)
            || number.Region.ToString().Contains(term, StringComparison.OrdinalIgnoreCase)
            || number.ListingTitle.Contains(term, StringComparison.OrdinalIgnoreCase)
            || number.Description.Contains(term, StringComparison.OrdinalIgnoreCase)
            || GetCategory(number).Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    public static async Task<OrderCreateResult> CreatePendingOrderAsync(
        int accountId, int buyerId, int numberId, string? databasePath = null)
    {
        await using var db = CreateContext(databasePath);
        var accountIsValid = await db.ShopAccounts.AnyAsync(account =>
            account.Id == accountId && account.BuyerId == buyerId);
        if (!accountIsValid) return OrderCreateResult.Unavailable;

        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var changed = await db.CarNumbers
                .Where(number => number.Id == numberId
                    && !number.IsSold
                    && number.Status == "Свободен"
                    && (number.SellerAccountId == null || number.SellerAccountId != accountId))
                .ExecuteUpdateAsync(update => update
                    .SetProperty(number => number.Status, "Забронирован")
                    .SetProperty(number => number.BuyerId, buyerId));

            if (changed != 1)
            {
                var existing = await db.CarNumbers.AsNoTracking()
                    .FirstOrDefaultAsync(number => number.Id == numberId);
                await transaction.RollbackAsync();
                if (existing is { IsSold: false, Status: "Свободен" } && existing.SellerAccountId == accountId)
                    return OrderCreateResult.OwnListing;
                return OrderCreateResult.Unavailable;
            }

            var number = await db.CarNumbers.AsNoTracking().FirstAsync(item => item.Id == numberId);
            db.Orders.Add(new Order
            {
                ClientId = buyerId,
                Status = "Ожидает оплаты",
                TotalPrice = number.Price,
                Items = { new OrderItem { LicensePlateId = numberId, Price = number.Price } }
            });
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return OrderCreateResult.Created;
        }
        catch (SqliteException error) when (error.SqliteErrorCode is 5 or 6)
        {
            await transaction.RollbackAsync();
            return OrderCreateResult.Unavailable;
        }
    }

    public static async Task<bool> UpdateListingAsync(
        int accountId, int numberId, decimal price, string description, string? databasePath = null)
    {
        if (price <= 0 || price > 1_000_000_000) throw new ArgumentOutOfRangeException(nameof(price));
        if (description.Length > 2000) throw new ArgumentException("Описание должно быть не длиннее 2000 символов.");
        await using var db = CreateContext(databasePath);
        var number = await db.CarNumbers.FirstOrDefaultAsync(item => item.Id == numberId
            && item.SellerAccountId == accountId && !item.IsSold && item.Status == "Свободен");
        if (number == null) return false;
        number.Price = price;
        number.Description = description.Trim();
        await db.SaveChangesAsync();
        return true;
    }

    public static async Task<bool> ToggleFavoriteAsync(int accountId, int numberId, string? databasePath = null)
    {
        await using var db = CreateContext(databasePath);
        if (!await db.ShopAccounts.AnyAsync(item => item.Id == accountId)
            || !await db.CarNumbers.AnyAsync(item => item.Id == numberId))
            throw new InvalidOperationException("Аккаунт или объявление не найдено.");
        var favorite = await db.FavoriteNumbers.FirstOrDefaultAsync(item =>
            item.AccountId == accountId && item.CarNumberId == numberId);
        if (favorite == null)
        {
            db.FavoriteNumbers.Add(new FavoriteNumber { AccountId = accountId, CarNumberId = numberId });
            await db.SaveChangesAsync();
            return true;
        }
        db.FavoriteNumbers.Remove(favorite);
        await db.SaveChangesAsync();
        return false;
    }

    public static async Task<ListingDeleteResult> DeleteListingAsync(
        int accountId, int numberId, string? databasePath = null)
    {
        await using var db = CreateContext(databasePath);
        var number = await db.CarNumbers.FirstOrDefaultAsync(item =>
            item.Id == numberId && item.SellerAccountId == accountId);
        if (number == null) return ListingDeleteResult.NotFound;

        var hasOrders = await db.OrderItems.AnyAsync(item => item.LicensePlateId == numberId);
        if (hasOrders)
        {
            var hasPendingOrder = await db.OrderItems.AnyAsync(item => item.LicensePlateId == numberId
                && item.Order!.Status == "Ожидает оплаты");
            if (hasPendingOrder && number.Status == "Забронирован")
                return ListingDeleteResult.PendingOrder;

            number.Status = "Архивировано";
            if (!number.IsSold)
                number.BuyerId = null;
            db.FavoriteNumbers.RemoveRange(db.FavoriteNumbers.Where(item => item.CarNumberId == numberId));
            await db.SaveChangesAsync();
            return ListingDeleteResult.KeptForHistory;
        }

        var favorites = db.FavoriteNumbers.Where(item => item.CarNumberId == numberId);
        db.FavoriteNumbers.RemoveRange(favorites);
        db.CarNumbers.Remove(number);
        await db.SaveChangesAsync();
        return ListingDeleteResult.Deleted;
    }

    private static AppDbContext CreateContext(string? path) =>
        path == null ? new AppDbContext() : new AppDbContext(path);

    private static bool TryReadPlate(string number, out string digits, out string letters)
    {
        digits = "";
        letters = "";
        if (number.Length < 8) return false;
        digits = number.Substring(1, 3);
        letters = number.Substring(4, 2);
        return true;
    }
}

public static class AppLog
{
    public static void Write(Exception error)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NumberShop", "logs");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "app.log"),
                $"{DateTime.Now:O} {error}\n---\n");
        }
        catch
        {
            // Лог не обязателен.
        }
    }
}
