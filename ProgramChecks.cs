using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using CarShop;

// САМОПРОВЕРКА НА ВРЕМЕННОЙ БД

public static partial class Program
{
    // БЛОК 6. Самопроверка

    // Проверяет основные операции на отдельном временном файле SQLite.
    public static async Task RunChecksAsync()
    {
        // Временная папка нужна, чтобы не затронуть рабочую базу.
        var directory = Path.Combine(Path.GetTempPath(), "carshop-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "check.db");
        var passed = 0;
        var total = 0;
        try
        {
            // Миграции создают тестовую базу так же, как при обычном запуске.
            await using var db = new AppDbContext(databasePath);
            await db.Database.MigrateAsync();
            Check("Создание базы миграцией", await db.Database.CanConnectAsync(), ref passed, ref total);
            Check("Миграция каталога", await db.ShopAccounts.CountAsync() == 0 && await db.FavoriteNumbers.CountAsync() == 0, ref passed, ref total);
            await db.Database.OpenConnectionAsync();
            await using (var foreignKeysCommand = db.Database.GetDbConnection().CreateCommand())
            {
                foreignKeysCommand.CommandText = "PRAGMA foreign_keys;";
                Check("SQLite включает внешние ключи", Convert.ToInt32(await foreignKeysCommand.ExecuteScalarAsync()) == 1, ref passed, ref total);
            }
            await db.Database.CloseConnectionAsync();
            var validationDate = new DateTime(2026, 12, 16);
            Check("Проверка демонстрационных данных карты", DemoPaymentValidation.IsCardNumberValid("1234 5678 9012 3456")
                && !DemoPaymentValidation.IsCardNumberValid("1234")
                && DemoPaymentValidation.IsExpiryValid("12/26", validationDate)
                && !DemoPaymentValidation.IsExpiryValid("13/26", validationDate)
                && !DemoPaymentValidation.IsExpiryValid("11/26", validationDate)
                && DemoPaymentValidation.IsSecurityCodeValid("123")
                && !DemoPaymentValidation.IsSecurityCodeValid("12")
                && DemoPaymentValidation.IsConfirmationCodeValid("0000")
                && DemoPaymentValidation.IsConfirmationCodeValid("1234")
                && !DemoPaymentValidation.IsConfirmationCodeValid("123"), ref passed, ref total);

            // Проверяется отказ валидации цены и неправильного номера.
            var badPrice = ValidateNumber(new CarNumber { Number = "А123ВС77", Price = -1, Region = 77 });
            var badFormat = ValidateNumber(new CarNumber { Number = "Я123БВ77", Price = 10, Region = 77 });
            var badRegion = ValidateNumber(new CarNumber { Number = "А123ВС77", Price = 10, Region = 7 });
            var badRegionCode = ValidateNumber(new CarNumber { Number = "А123ВС77", Price = 10, Region = 1000 });
            Check("Валидация отрицательной цены", badPrice.Any(error => error.Contains("Цена")), ref passed, ref total);
            Check("Валидация формата номера", badFormat.Count > 0, ref passed, ref total);
            Check("Совпадение кода региона", badRegion.Any(error => error.Contains("совпадать")), ref passed, ref total);
            Check("Допустимый диапазон региона", badRegionCode.Any(error => error.Contains("Код региона")), ref passed, ref total);

            // Новая запись добавляется через EF Core.
            var carNumber = new CarNumber { Number = "А123ВС77", Price = 150000, Region = 77 };
            await db.CarNumbers.AddAsync(carNumber);
            await db.SaveChangesAsync();
            Check("Добавление номера", carNumber.Id > 0, ref passed, ref total);

            // Запись находится и отображается через LINQ.
            var found = await db.CarNumbers.FirstOrDefaultAsync(item => item.Number == "А123ВС77");
            Check("Поиск и просмотр номера", found?.Id == carNumber.Id, ref passed, ref total);
            Check("Поиск отсутствующего ID", await db.CarNumbers.FindAsync(9999) == null, ref passed, ref total);

            // Цена обновляется обычным изменением загруженной сущности.
            found!.Price = 170000;
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            Check("Изменение и сохранение", (await db.CarNumbers.FindAsync(carNumber.Id))?.Price == 170000, ref passed, ref total);

            // Покупатель добавляется и привязывается к продаже.
            var buyer = new Buyer { FullName = "Иван Иванов", Phone = "+79990000000" };
            await db.Buyers.AddAsync(buyer);
            await db.SaveChangesAsync();
            var saleNumber = await db.CarNumbers.FindAsync(carNumber.Id);
            saleNumber!.BuyerId = buyer.Id;
            saleNumber.IsSold = true;
            saleNumber.Status = "Продан";
            await db.SaveChangesAsync();

            // Include загружает имя покупателя вместе с номером.
            var soldNumber = await db.CarNumbers.Include(item => item.Buyer).FirstOrDefaultAsync(item => item.Id == carNumber.Id);
            Check("Добавление покупателя и продажа", soldNumber?.BuyerId == buyer.Id && soldNumber.IsSold, ref passed, ref total);
            Check("Связанная загрузка Include", soldNumber?.Buyer?.FullName == "Иван Иванов", ref passed, ref total);

            // Один профиль одновременно публикует и покупает номера.
            var account = await AccountAuth.RegisterAsync("Мария Петрова", "maria@example.test", "+79991112233", "securepass123", databasePath);
            var signedIn = await AccountAuth.LoginAsync("maria@example.test", "securepass123", databasePath);
            var wrongPassword = await AccountAuth.LoginAsync("maria@example.test", "wrong-password", databasePath);
            var duplicateAccount = await AccountAuth.RegisterAsync("Другой пользователь", "maria@example.test", "+79990001122", "securepass123", databasePath);
            Check("Регистрация и проверка пароля", account != null && signedIn?.Id == account.Id && wrongPassword == null && duplicateAccount == null, ref passed, ref total);
            if (account == null) throw new InvalidOperationException("Не удалось создать тестовый аккаунт.");
            await ProfileService.UpdateAsync(account.Id, "Мария Обновлённая", "+79991112244", databasePath);
            var updatedAccount = await db.ShopAccounts.AsNoTracking().FirstAsync(item => item.Id == account.Id);
            var updatedBuyer = await db.Buyers.AsNoTracking().FirstAsync(item => item.Id == account.BuyerId);
            Check("Редактирование профиля и чтение", updatedAccount.DisplayName == "Мария Обновлённая"
                && updatedBuyer.FullName == "Мария Обновлённая" && updatedBuyer.Phone == "+79991112244", ref passed, ref total);
            var listing = new CarNumber { Number = "К321КА77", Price = 250000, Region = 77, SellerAccountId = account.Id, Category = "Премиальные", ListingTitle = "Номер Марии", Description = "Объявление" };
            var purchased = new CarNumber { Number = "Н654МН77", Price = 300000, Region = 77, Status = "Свободен" };
            db.CarNumbers.AddRange(listing, purchased);
            await db.SaveChangesAsync();
            Check("Профиль с покупателем и продавцом", account.Id > 0 && listing.SellerAccountId == account.Id, ref passed, ref total);

            db.FavoriteNumbers.Add(new FavoriteNumber { AccountId = account.Id, CarNumberId = listing.Id });
            await db.SaveChangesAsync();
            Check("Сохранение избранного", await db.FavoriteNumbers.AnyAsync(f => f.AccountId == account.Id && f.CarNumberId == listing.Id), ref passed, ref total);

            purchased.IsSold = true;
            purchased.Status = "Продан";
            purchased.BuyerId = account.BuyerId;
            db.Orders.Add(new Order { ClientId = account.BuyerId, Status = "Оплачен", TotalPrice = purchased.Price, Items = { new OrderItem { LicensePlateId = purchased.Id, Price = purchased.Price } } });
            await db.SaveChangesAsync();
            Check("Покупка создаёт сделку", await db.Orders.AnyAsync(o => o.ClientId == account.BuyerId && o.Status == "Оплачен") && purchased.IsSold, ref passed, ref total);
            listing.Price = 260000;
            listing.Status = "Снят с продажи";
            await db.SaveChangesAsync();
            Check("Изменение и снятие объявления", await db.CarNumbers.AnyAsync(n => n.Id == listing.Id && n.Price == 260000 && n.Status == "Снят с продажи"), ref passed, ref total);

            // Сервис объявления проверяет владельца и поля.
            var serviceListingId = await MarketplaceService.CreateListingAsync(account.Id, "Р123ВС77", 77,
                90000, "Обычный", "Тестовая публикация MyCar", "Описание", databasePath);
            var serviceListing = await db.CarNumbers.AsNoTracking().FirstAsync(n => n.Id == serviceListingId);
            Check("Создание объявления с владельцем", serviceListing.SellerAccountId == account.Id, ref passed, ref total);
            var zeroRegionRejected = false;
            try
            {
                await MarketplaceService.CreateListingAsync(account.Id, "А123ВС00", 0,
                    90000, "Обычный", "", "", databasePath);
            }
            catch (ArgumentOutOfRangeException) { zeroRegionRejected = true; }
            Check("Отказ кода региона вне диапазона в сервисе", zeroRegionRejected
                && !await db.CarNumbers.AnyAsync(n => n.Number == "А123ВС00"), ref passed, ref total);
            var zeroSuffixMismatchRejected = false;
            try
            {
                await MarketplaceService.CreateListingAsync(account.Id, "А123ВС00", 1,
                    90000, "Обычный", "", "", databasePath);
            }
            catch (ArgumentException) { zeroSuffixMismatchRejected = true; }
            Check("Отказ несовпадения допустимого региона и суффикса", zeroSuffixMismatchRejected
                && !await db.CarNumbers.AnyAsync(n => n.Number == "А123ВС00"), ref passed, ref total);
            Check("Поиск без учёта регистра", MarketplaceService.MatchesSearch(serviceListing, "тЕсТОвая")
                && MarketplaceService.MatchesSearch(serviceListing, "р123")
                && MarketplaceService.MatchesSearch(serviceListing, "mYcAr")
                && MarketplaceService.MatchesSearch(serviceListing, "77"), ref passed, ref total);
            var validFilters = MarketplaceService.TryParseFilters("77", "100", "200", out var filterRegion,
                out var filterMin, out var filterMax, out _);
            var badRegionFilter = MarketplaceService.TryParseFilters("XX", "", "", out _, out _, out _, out _);
            var negativeFilter = MarketplaceService.TryParseFilters("", "-1", "", out _, out _, out _, out _);
            var reversedRange = MarketplaceService.TryParseFilters("", "200", "100", out _, out _, out _, out _);
            Check("Проверка значений фильтров", validFilters && filterRegion == 77 && filterMin == 100
                && filterMax == 200 && !badRegionFilter && !negativeFilter && !reversedRange, ref passed, ref total);
            var mirror = new CarNumber { Number = "А121ВС77", Price = 10000, Region = 77 };
            var triple = new CarNumber { Number = "А111ВС77", Price = 10000, Region = 77 };
            var sameLetters = new CarNumber { Number = "А123СС77", Price = 10000, Region = 77 };
            var premium = new CarNumber { Number = "А234ВС77", Price = 200000, Region = 77 };
            Check("Единая классификация категорий",
                MarketplaceService.GetCategory(mirror) == "Зеркальные"
                && MarketplaceService.IsInCategory(mirror, "Зеркальные")
                && MarketplaceService.GetCategory(triple) == "Одинаковые цифры"
                && MarketplaceService.IsInCategory(triple, "Одинаковые цифры")
                && MarketplaceService.GetCategory(sameLetters) == "Одинаковые буквы"
                && MarketplaceService.IsInCategory(sameLetters, "Одинаковые буквы")
                && MarketplaceService.GetCategory(premium) == "Премиальные"
                && MarketplaceService.IsInCategory(premium, "Премиальные")
                && MarketplaceService.GetCategory(serviceListing) == "Обычный", ref passed, ref total);

            var updated = await MarketplaceService.UpdateListingAsync(account.Id, serviceListingId, 95000,
                "Новое описание", databasePath);
            var rereadListing = await db.CarNumbers.AsNoTracking().FirstAsync(n => n.Id == serviceListingId);
            Check("Редактирование и повторное чтение", updated && rereadListing.Price == 95000
                && rereadListing.Description == "Новое описание", ref passed, ref total);
            var unauthorizedUpdate = await MarketplaceService.UpdateListingAsync(9999, serviceListingId, 1,
                "Чужое", databasePath);
            Check("Запрет изменения чужого объявления", !unauthorizedUpdate, ref passed, ref total);
            var invalidPriceRejected = false;
            try { await MarketplaceService.UpdateListingAsync(account.Id, serviceListingId, -5, "", databasePath); }
            catch (ArgumentOutOfRangeException) { invalidPriceRejected = true; }
            Check("Отказ отрицательной цены", invalidPriceRejected, ref passed, ref total);

            var favoriteAdded = await MarketplaceService.ToggleFavoriteAsync(account.Id, serviceListingId, databasePath);
            var favoriteRemoved = await MarketplaceService.ToggleFavoriteAsync(account.Id, serviceListingId, databasePath);
            Check("Добавление и удаление избранного", favoriteAdded && !favoriteRemoved
                && !await db.FavoriteNumbers.AnyAsync(f => f.AccountId == account.Id && f.CarNumberId == serviceListingId), ref passed, ref total);
            await MarketplaceService.ToggleFavoriteAsync(account.Id, serviceListingId, databasePath);
            var deleteListing = await MarketplaceService.DeleteListingAsync(account.Id, serviceListingId, databasePath);
            Check("Удаление объявления и избранного", deleteListing == ListingDeleteResult.Deleted
                && !await db.CarNumbers.AnyAsync(n => n.Id == serviceListingId)
                && !await db.FavoriteNumbers.AnyAsync(f => f.CarNumberId == serviceListingId), ref passed, ref total);
            Check("Запрет удаления чужого объявления",
                await MarketplaceService.DeleteListingAsync(9999, listing.Id, databasePath) == ListingDeleteResult.NotFound, ref passed, ref total);

            var archivedId = await MarketplaceService.CreateListingAsync(account.Id, "Т222ТТ77", 77,
                50000, "Обычный", "Историческое объявление", "", databasePath);
            db.Orders.Add(new Order { ClientId = account.BuyerId, Status = "Ожидает оплаты", TotalPrice = 50000,
                Items = { new OrderItem { LicensePlateId = archivedId, Price = 50000 } } });
            await db.SaveChangesAsync();
            var archiveResult = await MarketplaceService.DeleteListingAsync(account.Id, archivedId, databasePath);
            Check("Сохранение объявления с историей", archiveResult == ListingDeleteResult.KeptForHistory
                && await db.CarNumbers.AnyAsync(n => n.Id == archivedId)
                && await db.OrderItems.AnyAsync(i => i.LicensePlateId == archivedId), ref passed, ref total);

            var secondAccount = await AccountAuth.RegisterAsync("Тестовый покупатель", "buyer2@example.test",
                "+79993334455", "securepass123", databasePath);
            if (secondAccount == null) throw new InvalidOperationException("Не удалось создать второго тестового аккаунта.");
            var thirdAccount = await AccountAuth.RegisterAsync("Ещё один покупатель", "buyer3@example.test",
                "+79996667788", "securepass123", databasePath);
            if (thirdAccount == null) throw new InvalidOperationException("Не удалось создать третьего тестового аккаунта.");
            var importedNumberId = await MarketplaceService.CreateListingAsync(account.Id, "С123СС77", 77,
                25000, "Обычный", "Импортируемый номер", "", databasePath);
            var importPath = Path.Combine(directory, "pending-order.json");
            await File.WriteAllTextAsync(importPath, JsonSerializer.Serialize(new[]
            {
                new
                {
                    ClientId = secondAccount.BuyerId,
                    OrderDate = DateTime.Now,
                    Status = "Ожидает оплаты",
                    TotalPrice = 25000m,
                    Items = new[] { new { LicensePlateId = importedNumberId, Price = 25000m } }
                }
            }));
            await ImportOrdersAsync(importPath, databasePath);
            var importedOrder = await db.Orders.Include(order => order.Items)
                .FirstAsync(order => order.Items.Any(item => item.LicensePlateId == importedNumberId));
            var importedNumber = await db.CarNumbers.AsNoTracking().FirstAsync(number => number.Id == importedNumberId);
            var importedOrderCancelled = await OrderService.CancelPendingOrderAsync(secondAccount.Id,
                secondAccount.BuyerId, importedOrder.Id, databasePath);
            var releasedImportedNumber = await db.CarNumbers.AsNoTracking().FirstAsync(number => number.Id == importedNumberId);
            Check("Отмена импортированного резерва", importedNumber.Status == "Забронирован"
                && importedNumber.BuyerId == secondAccount.BuyerId && importedOrderCancelled
                && releasedImportedNumber.Status == "Свободен" && releasedImportedNumber.BuyerId == null,
                ref passed, ref total);
            var contestedId = await MarketplaceService.CreateListingAsync(account.Id, "К333КК77", 77,
                77000, "Обычный", "Проверка покупки", "", databasePath);
            Check("Запрет покупки собственного объявления", await MarketplaceService.CreatePendingOrderAsync(
                account.Id, account.BuyerId, contestedId, databasePath) == OrderCreateResult.OwnListing, ref passed, ref total);
            var concurrentResults = await Task.WhenAll(
                MarketplaceService.CreatePendingOrderAsync(secondAccount.Id, secondAccount.BuyerId, contestedId, databasePath),
                MarketplaceService.CreatePendingOrderAsync(thirdAccount.Id, thirdAccount.BuyerId, contestedId, databasePath));
            var winningOrders = await db.Orders.CountAsync(o => o.Items.Any(i => i.LicensePlateId == contestedId));
            var pendingOrder = await db.Orders.AsNoTracking().FirstAsync(o => o.Items.Any(i => i.LicensePlateId == contestedId));
            var contestedNumber = await db.CarNumbers.AsNoTracking().FirstAsync(n => n.Id == contestedId);
            Check("Одновременная покупка из двух контекстов", concurrentResults.Count(result => result == OrderCreateResult.Created) == 1
                && concurrentResults.Count(result => result == OrderCreateResult.Unavailable) == 1 && winningOrders == 1
                && contestedNumber.Status == "Забронирован" && !contestedNumber.IsSold
                && pendingOrder.Status == "Ожидает оплаты", ref passed, ref total);
            Check("Повторный заказ недоступен", await MarketplaceService.CreatePendingOrderAsync(
                account.Id, account.BuyerId, contestedId, databasePath) == OrderCreateResult.Unavailable
                && await db.Orders.CountAsync(o => o.Items.Any(i => i.LicensePlateId == contestedId)) == 1, ref passed, ref total);
            Check("Проданный и снятый номера нельзя заказать",
                await MarketplaceService.CreatePendingOrderAsync(secondAccount.Id, secondAccount.BuyerId, carNumber.Id, databasePath) == OrderCreateResult.Unavailable
                && await MarketplaceService.CreatePendingOrderAsync(secondAccount.Id, secondAccount.BuyerId, archivedId, databasePath) == OrderCreateResult.Unavailable,
                ref passed, ref total);
            var winner = concurrentResults[0] == OrderCreateResult.Created ? secondAccount : thirdAccount;
            var cancelled = await OrderService.CancelPendingOrderAsync(winner.Id, winner.BuyerId, pendingOrder.Id, databasePath);
            var releasedNumber = await db.CarNumbers.AsNoTracking().FirstAsync(n => n.Id == contestedId);
            var cancelledOrder = await db.Orders.AsNoTracking().FirstAsync(o => o.Id == pendingOrder.Id);
            Check("Отмена заказа снимает резерв", cancelled && cancelledOrder.Status == "Отменён"
                && releasedNumber.Status == "Свободен" && releasedNumber.BuyerId == null, ref passed, ref total);

            var paidListingId = await MarketplaceService.CreateListingAsync(account.Id, "М444ММ77", 77,
                44000, "Обычный", "Демонстрационная оплата", "", databasePath);
            Check("Заказ доступен для демонстрационной оплаты", await MarketplaceService.CreatePendingOrderAsync(
                secondAccount.Id, secondAccount.BuyerId, paidListingId, databasePath) == OrderCreateResult.Created, ref passed, ref total);
            var paidDemoOrder = await db.Orders.Include(order => order.Items)
                .FirstAsync(order => order.Items.Any(item => item.LicensePlateId == paidListingId));
            Check("Демонстрационная оплата запрещена чужому аккаунту", !await OrderService.CompleteDemoPaymentAsync(
                thirdAccount.Id, thirdAccount.BuyerId, paidDemoOrder.Id, databasePath), ref passed, ref total);
            var paidSuccessfully = await OrderService.CompleteDemoPaymentAsync(secondAccount.Id,
                secondAccount.BuyerId, paidDemoOrder.Id, databasePath);
            var paidListing = await db.CarNumbers.AsNoTracking().FirstAsync(number => number.Id == paidListingId);
            var savedPayment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(payment => payment.OrderId == paidDemoOrder.Id);
            var savedPaidOrder = await db.Orders.AsNoTracking().FirstAsync(order => order.Id == paidDemoOrder.Id);
            Check("Успешная оплата согласованно завершает заказ и продажу", paidSuccessfully
                && savedPaidOrder.Status == "Оплачен" && paidListing.IsSold && paidListing.Status == "Продан"
                && paidListing.BuyerId == secondAccount.BuyerId && savedPayment?.Status == "Успешно"
                && savedPayment.Amount == paidDemoOrder.TotalPrice, ref passed, ref total);
            Check("Повторная оплата и покупка проданного номера запрещены",
                !await OrderService.CompleteDemoPaymentAsync(secondAccount.Id, secondAccount.BuyerId, paidDemoOrder.Id, databasePath)
                && await MarketplaceService.CreatePendingOrderAsync(thirdAccount.Id, thirdAccount.BuyerId, paidListingId, databasePath) == OrderCreateResult.Unavailable
                && await db.Payments.CountAsync(payment => payment.OrderId == paidDemoOrder.Id) == 1, ref passed, ref total);
            var reopenedPayment = await OrderService.CompleteDemoPaymentAsync(secondAccount.Id, secondAccount.BuyerId,
                paidDemoOrder.Id, databasePath);
            Check("Демонстрационная оплата сохранена после переподключения к БД", !reopenedPayment
                && await db.Payments.AsNoTracking().AnyAsync(payment => payment.OrderId == paidDemoOrder.Id && payment.Status == "Успешно"), ref passed, ref total);
            var paidOrderDeletionBlocked = false;
            await using (var paymentDeletionDb = new AppDbContext(databasePath))
            {
                var paidOrderForDeletion = await paymentDeletionDb.Orders.FirstAsync(order => order.Id == paidDemoOrder.Id);
                paymentDeletionDb.Orders.Remove(paidOrderForDeletion);
                try { await paymentDeletionDb.SaveChangesAsync(); }
                catch (DbUpdateException) { paidOrderDeletionBlocked = true; }
            }
            Check("Платёж защищает историю заказа от удаления", paidOrderDeletionBlocked
                && await db.Payments.AnyAsync(payment => payment.OrderId == paidDemoOrder.Id), ref passed, ref total);

            var unpaidOrder = new Order { ClientId = secondAccount.BuyerId, Status = "Ожидает оплаты", TotalPrice = 1000 };
            var paidOrder = new Order { ClientId = secondAccount.BuyerId, Status = "Оплачен", TotalPrice = 1000 };
            var staleQueueOrder = new Order { ClientId = secondAccount.BuyerId, Status = "Оплачен", TotalPrice = 1000 };
            db.Orders.AddRange(unpaidOrder, paidOrder, staleQueueOrder);
            await db.SaveChangesAsync();
            await db.Orders.Where(order => order.Id == staleQueueOrder.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(order => order.Status, "Отменён"));
            var paidStarted = await OrderService.StartProcessingAsync(paidOrder.Id, databasePath);
            var unpaidStarted = await OrderService.StartProcessingAsync(unpaidOrder.Id, databasePath);
            var staleQueueStarted = await OrderService.StartProcessingAsync(staleQueueOrder.Id, databasePath);
            var processingStatuses = await db.Orders.AsNoTracking()
                .Where(order => order.Id == unpaidOrder.Id || order.Id == paidOrder.Id || order.Id == staleQueueOrder.Id)
                .ToDictionaryAsync(order => order.Id, order => order.Status);
            Check("Worker обрабатывает только оплаченные заказы", paidStarted && !unpaidStarted
                && !staleQueueStarted && processingStatuses[paidOrder.Id] == "В обработке"
                && processingStatuses[unpaidOrder.Id] == "Ожидает оплаты"
                && processingStatuses[staleQueueOrder.Id] == "Отменён", ref passed, ref total);

            var foreignKeyRejected = false;
            db.CarNumbers.Add(new CarNumber { Number = "В444ВВ77", Price = 1000, Region = 77,
                SellerAccountId = 999999, Status = "Свободен" });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { foreignKeyRejected = true; db.ChangeTracker.Clear(); }
            Check("Внешний ключ продавца", foreignKeyRejected, ref passed, ref total);

            var invalidCategoryRejected = false;
            db.CarNumbers.Add(new CarNumber { Number = "Р777КК77", Price = 1000, Region = 77,
                SellerAccountId = account.Id, Category = "Несуществующая категория", Status = "Свободен" });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { invalidCategoryRejected = true; db.ChangeTracker.Clear(); }
            Check("Ограничение допустимых категорий", invalidCategoryRejected, ref passed, ref total);

            var reservationBuyerRequired = false;
            db.CarNumbers.Add(new CarNumber { Number = "Н888КК77", Price = 1000, Region = 77,
                Status = "Забронирован" });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { reservationBuyerRequired = true; db.ChangeTracker.Clear(); }
            Check("У резерва обязательно задан покупатель", reservationBuyerRequired, ref passed, ref total);

            var invalidStatusRejected = false;
            db.Orders.Add(new Order { ClientId = account.BuyerId, Status = "Неизвестный статус", TotalPrice = 1 });
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { invalidStatusRejected = true; db.ChangeTracker.Clear(); }
            Check("Ограничение допустимых статусов заказа", invalidStatusRejected, ref passed, ref total);

            var saveErrorCaught = false;
            try { await MarketplaceService.CreateListingAsync(999999, "Е555ЕЕ77", 77, 1000,
                "Обычный", "Проверка владельца", "", databasePath); }
            catch (InvalidOperationException) { saveErrorCaught = true; }
            Check("Обработка ошибки владельца", saveErrorCaught, ref passed, ref total);

            // База не разрешает удалять покупателя, у которого есть проданный номер.
            db.Buyers.Remove(buyer);
            var buyerDeleteBlocked = false;
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { buyerDeleteBlocked = true; db.ChangeTracker.Clear(); }
            var buyerStillExists = await db.Buyers.AnyAsync(item => item.Id == buyer.Id);
            var saleLinkStillExists = await db.CarNumbers.AnyAsync(item => item.Id == carNumber.Id && item.BuyerId == buyer.Id);
            Check("Защита сведений о покупателе", buyerDeleteBlocked && buyerStillExists && saleLinkStillExists, ref passed, ref total);

            // Вторая запись нужна, чтобы проверить переход к следующей странице.
            await db.CarNumbers.AddAsync(new CarNumber { Number = "Е777КХ77", Price = 120000, Region = 77 });
            await db.SaveChangesAsync();

            // Фильтрация и Skip/Take выполняются запросами к SQLite.
            var filtered = await db.CarNumbers.Where(item => item.Region == 77 && item.Price >= 100000).ToListAsync();
            var secondPage = await db.CarNumbers.Where(item => item.Region == 77 && item.Price >= 100000)
                .OrderBy(item => item.Id).Skip(3).Take(1).ToListAsync();
            Check("Фильтрация по региону и цене", filtered.Count == 4, ref passed, ref total);
            Check("Пагинация второй страницы", secondPage.Count == 1 && secondPage[0].Number == "Е777КХ77", ref passed, ref total);

            // Уникальный индекс не позволяет сохранить повторный знак.
            await db.CarNumbers.AddAsync(new CarNumber { Number = "Е777КХ77", Price = 2, Region = 77 });
            var duplicateRejected = false;
            try { await db.SaveChangesAsync(); }
            catch (DbUpdateException) { duplicateRejected = true; db.ChangeTracker.Clear(); }
            Check("Уникальность номера", duplicateRejected, ref passed, ref total);

            // После продажи удалять номер нельзя через рабочую операцию, а удаление свободного проверяется отдельно.
            var available = new CarNumber { Number = "В001АА197", Price = 1000, Region = 197 };
            await db.CarNumbers.AddAsync(available);
            await db.SaveChangesAsync();
            db.CarNumbers.Remove(available);
            await db.SaveChangesAsync();
            Check("Удаление номера", await db.CarNumbers.FindAsync(available.Id) == null, ref passed, ref total);
        }
        finally
        {
            // Закрываем SQLite-пул, чтобы Windows освободил тестовый файл перед удалением.
            SqliteConnection.ClearAllPools();
            // Тестовая папка удаляется, основная база остаётся нетронутой.
            Directory.Delete(directory, recursive: true);
        }

        // Итог показывает число пройденных проверок.
        Console.WriteLine($"Проверки завершены: {passed}/{total} пройдено.");
        if (passed != total) Environment.ExitCode = 1;
    }

    // Считает успешную проверку или печатает её название как ошибку.
    private static void Check(string name, bool result, ref int passed, ref int total)
    {
        total++;
        if (result) { passed++; Console.WriteLine($"[OK] {name}"); }
        else Console.WriteLine($"[ОШИБКА] {name}");
    }
}
