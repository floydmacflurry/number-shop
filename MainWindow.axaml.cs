using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.EntityFrameworkCore;

namespace CarShop;

public partial class MainWindow : Window
{
    private readonly ShopAccount currentAccount;
    private int? featuredNumberId;
    private string currentPage = "home";
    private string currentProfileTab = "overview";
    private bool detailsFromProfile;
    private bool suppressFilterRefresh;
    private int cardRefreshVersion;
    private bool isPaymentFlowActive;
    private CancellationTokenSource? searchDebounce;
    private readonly Stack<string> pageHistory = new();

    public event Action? LogoutRequested;

    public MainWindow() : this(null!) { }

    public MainWindow(ShopAccount account)
    {
        currentAccount = account;
        InitializeComponent();
        ConfigureAccessibility();
        if (account == null)
        {
            ShopPanel.IsVisible = false;
            ProfilePanel.IsVisible = false;
            return;
        }
        ProfileButtonName.Text = account.DisplayName;
        AvatarInitial.Text = account.DisplayName[..1].ToUpperInvariant();
        ProfileAvatar.Text = account.DisplayName[..1].ToUpperInvariant();
        _ = LoadStoreAsync();
    }

    private void ConfigureAccessibility()
    {
        Avalonia.Automation.AutomationProperties.SetName(SearchBox, "Поиск объявлений");
        Avalonia.Automation.AutomationProperties.SetName(HomeNav, "Главная витрина");
        Avalonia.Automation.AutomationProperties.SetName(RegionFilter, "Фильтр по региону");
        Avalonia.Automation.AutomationProperties.SetName(MinPriceBox, "Минимальная цена");
        Avalonia.Automation.AutomationProperties.SetName(MaxPriceBox, "Максимальная цена");
        Avalonia.Automation.AutomationProperties.SetName(CategoryFilter, "Фильтр по категории");
        Avalonia.Automation.AutomationProperties.SetName(StatusFilter, "Фильтр по статусу");
        Avalonia.Automation.AutomationProperties.SetName(SortFilter, "Сортировка объявлений");
        Avalonia.Automation.AutomationProperties.SetName(PlateInput, "Регистрационный номер, обязательное поле");
        Avalonia.Automation.AutomationProperties.SetName(RegionInput, "Код региона, обязательное поле");
        Avalonia.Automation.AutomationProperties.SetName(PriceInput, "Цена в рублях, обязательное поле");
        Avalonia.Automation.AutomationProperties.SetName(TitleInput, "Заголовок объявления");
        Avalonia.Automation.AutomationProperties.SetName(CategoryInput, "Категория объявления");
        Avalonia.Automation.AutomationProperties.SetName(DescriptionInput, "Описание объявления");
        Avalonia.Automation.AutomationProperties.SetName(StoreHeroImage, "Иллюстрация автомобиля на дороге");
        Avalonia.Automation.AutomationProperties.SetLiveSetting(ListingCount, Avalonia.Automation.AutomationLiveSetting.Polite);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(EmptyMessage, Avalonia.Automation.AutomationLiveSetting.Polite);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(FilterError, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(PlateError, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(RegionError, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(PriceError, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(DescriptionError, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(PublishStatus, Avalonia.Automation.AutomationLiveSetting.Polite);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(ProfileEmptyMessage, Avalonia.Automation.AutomationLiveSetting.Polite);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(StoreErrorMessage, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(BusyOverlay, Avalonia.Automation.AutomationLiveSetting.Polite);
    }

    private async Task EnsureDatabase()
    {
        await using var db = new AppDbContext();
        await db.Database.MigrateAsync();
    }

    private async Task LoadStoreAsync()
    {
        StoreErrorPanel.IsVisible = false;
        BusyOverlay.IsVisible = true;
        try
        {
            await EnsureDatabase();
            await OpenPage("home");
        }
        catch (Exception error)
        {
            AppLog.Write(error);
            ShopPanel.IsVisible = false;
            ProfilePanel.IsVisible = false;
            DetailsPanel.IsVisible = false;
            StoreErrorMessage.Text = "Не удалось прочитать локальную базу. Проверьте доступ к файлу и повторите попытку.";
            StoreErrorPanel.IsVisible = true;
        }
        finally { BusyOverlay.IsVisible = false; }
    }

    private async Task LoadFeaturedAsync()
    {
        try
        {
            await using var db = new AppDbContext();
            var featured = await db.CarNumbers.Where(n => !n.IsSold && n.Status == "Свободен")
                .OrderByDescending(n => db.FavoriteNumbers.Count(f => f.CarNumberId == n.Id))
                .ThenByDescending(n => n.CreatedAt).FirstOrDefaultAsync();
            if (featured == null)
            {
                featuredNumberId = null;
                FeaturedPanel.IsVisible = false;
                return;
            }
            featuredNumberId = featured.Id;
            FeaturedPanel.IsVisible = currentPage == "home";
            FeaturedTitle.Text = string.IsNullOrWhiteSpace(featured.ListingTitle) ? "Номер, который запомнят" : featured.ListingTitle;
            FeaturedDescription.Text = string.IsNullOrWhiteSpace(featured.Description)
                ? $"Регион {featured.Region} · {MarketplaceService.GetCategory(featured)}. Посмотрите подробности предложения."
                : featured.Description;
            var (main, region) = SplitPlateNumber(featured.Number, featured.Region);
            FeaturedPlate.Text = main;
            FeaturedRegion.Text = region;
            FeaturedPrice.Text = $"{featured.Price:N0} ₽";
        }
        catch (Exception error)
        {
            AppLog.Write(error);
            featuredNumberId = null;
            FeaturedPanel.IsVisible = false;
        }
    }

    private async Task LoadPopularHomeAsync()
    {
        HomePopularCards.Children.Clear();
        HomePopularPanel.IsVisible = false;
        try
        {
            await using var db = new AppDbContext();
            var favoriteCounts = await db.FavoriteNumbers.GroupBy(item => item.CarNumberId)
                .Select(group => new { NumberId = group.Key, Favorites = group.Count() })
                .ToDictionaryAsync(item => item.NumberId, item => item.Favorites);
            if (favoriteCounts.Count == 0) return;
            var numbers = await db.CarNumbers.Where(number => favoriteCounts.Keys.Contains(number.Id)
                    && !number.IsSold && number.Status == "Свободен")
                .ToListAsync();
            var popular = numbers.OrderByDescending(number => favoriteCounts.GetValueOrDefault(number.Id))
                .ThenByDescending(number => number.CreatedAt).Take(3).ToList();
            foreach (var number in popular) HomePopularCards.Children.Add(await CreateNumberCardAsync(db, number));
            HomePopularPanel.IsVisible = HomePopularCards.Children.Count > 0;
        }
        catch (Exception error)
        {
            AppLog.Write(error);
            HomePopularPanel.IsVisible = false;
        }
    }

    private async Task OpenPage(string page, bool remember = true)
    {
        if (remember && currentPage != page) pageHistory.Push(currentPage);
        currentPage = page;
        SearchFilterPanel.IsVisible = IsStoreBrowsePage(page);
        ShopPanel.IsVisible = true;
        ProfilePanel.IsVisible = false;
        DetailsPanel.IsVisible = false;
        SellForm.IsVisible = page == "sell";
        FeaturedPanel.IsVisible = page == "home" && featuredNumberId.HasValue;
        HomePopularPanel.IsVisible = page == "home";
        SetNavigationState(page);
        EmptyMessage.IsVisible = false;
        (SectionTitle.Text, SectionCaption.Text) = page switch
        {
            "sell" => ("Продать номер", "Разместите объявление с данными, описанием и ценой."),
            "favorites" => ("Ваше избранное", "Сохранённые объявления из каталога."),
            "listings" => ("Мои объявления", "Управляйте ценой, описанием и статусом публикации."),
            "purchases" => ("Мои покупки", "Заказы, оформленные из этого аккаунта."),
            "sales" => ("Мои продажи", "Номера, проданные через ваши объявления."),
            "history" => ("История сделок", "Покупки и продажи, связанные с аккаунтом."),
            "popular" => ("Популярные номера", "Предложения, которые чаще добавляют в избранное."),
            "mirror" => ("Зеркальные номера", "Объявления с зеркальными сочетаниями."),
            "digits" => ("Одинаковые цифры", "Номера с повторяющимися цифрами."),
            "letters" => ("Одинаковые буквы", "Номера с повторяющимися буквами."),
            "premium" => ("Премиальные номера", "Выразительные сочетания из каталога."),
            "catalog" => ("Каталог номеров", "Ищите по региону, сочетанию символов и цене."),
            _ => ("Рекомендуемые предложения", "Подобрали номера, которые могут вам понравиться.")
        };
        if (page == "home")
        {
            await LoadFeaturedAsync();
            await LoadPopularHomeAsync();
        }
        await RefreshCardsAsync();
    }

    private async Task RefreshCardsAsync()
    {
        if (CardsPanel == null || ProfilePanel.IsVisible) return;
        var refreshVersion = ++cardRefreshVersion;
        CardsPanel.Children.Clear();
        EmptyMessage.IsVisible = false;
        RetryButton.IsVisible = false;
        if (!TryReadFilters(out var region, out var minPrice, out var maxPrice))
        {
            BusyOverlay.IsVisible = false;
            ListingCount.Text = "Проверьте фильтры";
            EmptyMessage.Text = "Исправьте параметры фильтрации, чтобы увидеть подходящие объявления.";
            EmptyMessage.IsVisible = true;
            return;
        }
        BusyOverlay.IsVisible = true;
        try
        {
            await using var db = new AppDbContext();
            if (currentPage == "purchases")
            {
                var orders = await db.Orders.Include(order => order.Items).ThenInclude(item => item.LicensePlate)
                    .Where(order => order.ClientId == currentAccount.BuyerId)
                    .OrderByDescending(order => order.OrderDate).ToListAsync();
                var orderSearch = MarketplaceService.NormalizeSearch(SearchBox.Text ?? "");
                orders = orders.Where(order => string.IsNullOrEmpty(orderSearch)
                    || order.Items.Any(item => item.LicensePlate != null && MarketplaceService.MatchesSearch(item.LicensePlate, orderSearch)))
                    .Take(60).ToList();
                ListingCount.Text = $"{orders.Count} заказов";
                foreach (var order in orders) CardsPanel.Children.Add(CreateOrderCard(order));
                EmptyMessage.IsVisible = orders.Count == 0;
                return;
            }
            IQueryable<CarNumber> query = db.CarNumbers;
            if (currentPage == "favorites")
            {
                var ids = db.FavoriteNumbers.Where(f => f.AccountId == currentAccount.Id).Select(f => f.CarNumberId);
                query = query.Where(n => ids.Contains(n.Id));
            }
            else if (currentPage == "listings") query = query.Where(n => n.SellerAccountId == currentAccount.Id);
            else if (currentPage == "sales") query = query.Where(n => n.SellerAccountId == currentAccount.Id && n.IsSold);
            else if (currentPage == "history")
            {
                var bought = db.OrderItems.Where(i => i.Order!.ClientId == currentAccount.BuyerId).Select(i => i.LicensePlateId);
                var sold = db.CarNumbers.Where(n => n.SellerAccountId == currentAccount.Id && n.IsSold).Select(n => n.Id);
                var ids = bought.Union(sold);
                query = query.Where(n => ids.Contains(n.Id));
            }
            else
            {
                query = query.Where(n => n.Status != "Архивировано");
                if (StatusFilter.SelectedIndex == 1) query = query.Where(n => n.IsSold || n.Status == "Продан");
                else if (StatusFilter.SelectedIndex != 2) query = query.Where(n => !n.IsSold && n.Status == "Свободен");
            }

            if (region.HasValue) query = query.Where(n => n.Region == region.Value);
            if (minPrice.HasValue) query = query.Where(n => n.Price >= minPrice.Value);
            if (maxPrice.HasValue) query = query.Where(n => n.Price <= maxPrice.Value);

            var search = MarketplaceService.NormalizeSearch(SearchBox.Text ?? "");
            var requestedCategory = CategoryFilter.SelectedIndex > 0
                ? ((ComboBoxItem)CategoryFilter.SelectedItem!).Content?.ToString()
                : null;
            var pageCategory = currentPage switch
            {
                "mirror" => "Зеркальные", "digits" => "Одинаковые цифры",
                "letters" => "Одинаковые буквы", "premium" => "Премиальные", _ => null
            };
            var numbers = await query.ToListAsync();
            numbers = numbers.Where(number => MarketplaceService.MatchesSearch(number, search)).ToList();
            if (!string.IsNullOrEmpty(requestedCategory))
                numbers = numbers.Where(number => MarketplaceService.IsInCategory(number, requestedCategory)).ToList();
            if (!string.IsNullOrEmpty(pageCategory))
                numbers = numbers.Where(number => MarketplaceService.IsInCategory(number, pageCategory)).ToList();

            var totalCount = numbers.Count;
            if (currentPage == "popular" || SortFilter.SelectedIndex == 3)
            {
                var favoriteCounts = await db.FavoriteNumbers.GroupBy(item => item.CarNumberId)
                    .Select(group => new { NumberId = group.Key, Count = group.Count() })
                    .ToDictionaryAsync(item => item.NumberId, item => item.Count);
                numbers = numbers.OrderByDescending(number => favoriteCounts.GetValueOrDefault(number.Id))
                    .ThenByDescending(number => number.CreatedAt).Take(60).ToList();
            }
            else numbers = (SortFilter.SelectedIndex switch
            {
                1 => numbers.OrderBy(number => number.Price),
                2 => numbers.OrderByDescending(number => number.Price),
                _ => numbers.OrderByDescending(number => number.CreatedAt)
            }).Take(60).ToList();
            if (refreshVersion != cardRefreshVersion) return;
            ListingCount.Text = totalCount > numbers.Count
                ? $"Показано {numbers.Count} из {totalCount}"
                : $"{totalCount} предложений";
            foreach (var number in numbers)
            {
                var card = await CreateNumberCardAsync(db, number);
                if (refreshVersion != cardRefreshVersion) return;
                CardsPanel.Children.Add(card);
            }
            if (numbers.Count == 0)
                EmptyMessage.Text = currentPage == "favorites"
                    ? "В избранном пока пусто. Сохраните интересные номера, чтобы вернуться к ним позже."
                    : "По заданным условиям предложений не найдено. Измените поиск или очистите фильтры.";
            EmptyMessage.IsVisible = numbers.Count == 0;
        }
        catch (Exception error)
        {
            if (refreshVersion == cardRefreshVersion)
            {
                AppLog.Write(error);
                ShowEmpty("Не удалось загрузить каталог. Проверьте соединение и повторите попытку.");
                RetryButton.IsVisible = true;
            }
        }
        finally
        {
            if (refreshVersion == cardRefreshVersion) BusyOverlay.IsVisible = false;
        }
    }

    private async Task<Border> CreateNumberCardAsync(AppDbContext db, CarNumber number)
    {
        var seller = number.SellerAccountId.HasValue ? await db.ShopAccounts.FindAsync(number.SellerAccountId.Value) : null;
        var favorite = await db.FavoriteNumbers.AnyAsync(f => f.AccountId == currentAccount.Id && f.CarNumberId == number.Id);
        var content = new StackPanel { Spacing = 11 };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new TextBlock { Text = MarketplaceService.GetCategory(number).ToUpperInvariant(), FontSize = 10, FontWeight = FontWeight.Bold, Foreground = Brush("#66C0F4"), VerticalAlignment = VerticalAlignment.Center });
        var favoriteButton = new Button { Content = favorite ? "♥" : "♡", Foreground = Brush(favorite ? "#FF8B9A" : "#A7B3C2"), Padding = new Avalonia.Thickness(9, 3), Background = Brush("#1B2838"), MinWidth = 42 };
        ToolTip.SetTip(favoriteButton, favorite ? "Убрать из избранного" : "Добавить в избранное");
        Avalonia.Automation.AutomationProperties.SetName(favoriteButton, favorite ? "Убрать из избранного" : "Добавить в избранное");
        favoriteButton.Click += async (_, _) =>
        {
            favoriteButton.IsEnabled = false;
            var changed = await ToggleFavoriteAsync(number.Id);
            if (changed)
            {
                favoriteButton.Content = favorite ? "♡" : "♥";
                favoriteButton.Foreground = Brush(favorite ? "#A7B3C2" : "#FF8B9A");
                ToolTip.SetTip(favoriteButton, favorite ? "Добавить в избранное" : "Убрать из избранного");
                favorite = !favorite;
                Avalonia.Automation.AutomationProperties.SetName(favoriteButton, favorite ? "Убрать из избранного" : "Добавить в избранное");
            }
            favoriteButton.IsEnabled = true;
        };
        Grid.SetColumn(favoriteButton, 1); header.Children.Add(favoriteButton); content.Children.Add(header);
        content.Children.Add(BuildPlate(number.Number, 27, number.Region));
        content.Children.Add(new TextBlock { Text = string.IsNullOrWhiteSpace(number.ListingTitle) ? $"Регион {number.Region}" : number.ListingTitle, FontSize = 15, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        content.Children.Add(new TextBlock { Text = $"Регион {number.Region}  ·  {seller?.DisplayName ?? "Каталог"}", FontSize = 11, Foreground = Brush("#A7B3C2") });
        var status = number.Status == "Свободен" ? "В продаже" : number.Status;
        content.Children.Add(new TextBlock { Text = status, FontSize = 11, Foreground = Brush(number.Status == "Свободен" ? "#8FD8AE" : "#F4C66A"), FontWeight = FontWeight.SemiBold });
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), VerticalAlignment = VerticalAlignment.Center };
        footer.Children.Add(new TextBlock { Text = $"{number.Price:N0} ₽", FontSize = 18, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center });
        var details = new Button { Content = "Подробнее", Background = Brush("#0073B7"), BorderBrush = Brush("#0073B7"), Padding = new Avalonia.Thickness(11, 7) };
        details.Click += async (_, _) => await ShowDetailsAsync(number.Id);
        Grid.SetColumn(details, 1); footer.Children.Add(details); content.Children.Add(footer);
        if (number.SellerAccountId == currentAccount.Id && !number.IsSold && number.Status == "Свободен")
        {
            var manage = new Button { Content = "Управлять объявлением", Background = Brush("#1B2838"), HorizontalAlignment = HorizontalAlignment.Stretch };
            manage.Click += async (_, _) => await EditListingAsync(number.Id);
            content.Children.Add(manage);
        }
        if (ProfilePanel.IsVisible && currentProfileTab == "listings" && number.SellerAccountId == currentAccount.Id)
        {
            var delete = new Button { Content = "Удалить объявление", Background = Brush("#7B3038") };
            delete.Click += async (_, _) => await DeleteListingClickAsync(number.Id);
            content.Children.Add(delete);
        }
        var card = new Border { Width = 292, MinHeight = 250, Margin = new Avalonia.Thickness(0, 0, 14, 14), Padding = new Avalonia.Thickness(16), CornerRadius = new Avalonia.CornerRadius(9), Background = Brush("#243447"), BorderBrush = Brush("#33485F"), BorderThickness = new Avalonia.Thickness(1), Child = content };
        card.Classes.Add("listing-card");
        card.PointerEntered += (_, _) => { card.Background = Brush("#2A3D52"); card.BorderBrush = Brush("#1A9FFF"); };
        card.PointerExited += (_, _) => { card.Background = Brush("#243447"); card.BorderBrush = Brush("#33485F"); };
        return card;
    }

    private static Border BuildPlate(string number, double fontSize, int? regionCode = null)
    {
        var body = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Spacing = 3 };
        var (main, region) = SplitPlateNumber(number, regionCode);
        body.Children.Add(new TextBlock { Text = main, FontSize = fontSize, FontWeight = FontWeight.Bold, Foreground = Brush("#17212C"), VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = -2, Children = { new TextBlock { Text = region, FontSize = fontSize * 0.48, FontWeight = FontWeight.Bold, Foreground = Brush("#17212C"), HorizontalAlignment = HorizontalAlignment.Center }, new TextBlock { Text = "RUS", FontSize = 8, Foreground = Brush("#17212C") } } });
        return new Border { Background = Brush("#F1F3F4"), CornerRadius = new Avalonia.CornerRadius(5), BorderBrush = Brush("#C8D0D8"), BorderThickness = new Avalonia.Thickness(1), Padding = new Avalonia.Thickness(6), Child = body };
    }

    private static (string Main, string Region) SplitPlateNumber(string number, int? regionCode = null)
    {
        // The model stores region 02 as the integer 2, so the region length
        // cannot be used to split the plate. Read its original two/three digits.
        var regionMatch = Regex.Match(number, @"\d{2,3}$");
        var region = regionMatch.Success ? regionMatch.Value : regionCode?.ToString() ?? "";
        var main = regionMatch.Success ? number[..regionMatch.Index] : number;
        return (main, region);
    }

    private async Task ShowDetailsAsync(int id)
    {
        if (!DetailsPanel.IsVisible) detailsFromProfile = ProfilePanel.IsVisible;
        SearchFilterPanel.IsVisible = false;
        ShopPanel.IsVisible = false;
        ProfilePanel.IsVisible = false;
        DetailsPanel.IsVisible = true;
        DetailsHeading.Focus();
        DetailsContent.Children.Clear();
        DetailsContent.Children.Add(new TextBlock { Text = "Загружаем объявление…", Foreground = Brush("#B3BFCC") });
        try
        {
            await using var db = new AppDbContext();
            var number = await db.CarNumbers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
            DetailsContent.Children.Clear();
            if (number == null)
            {
                DetailsContent.Children.Add(new TextBlock { Text = "Это объявление больше недоступно.", Foreground = Brush("#B3BFCC"), FontSize = 16 });
                return;
            }

            var seller = number.SellerAccountId.HasValue
                ? await db.ShopAccounts.AsNoTracking().FirstOrDefaultAsync(item => item.Id == number.SellerAccountId.Value)
                : null;
            var isFavorite = await db.FavoriteNumbers.AnyAsync(item => item.AccountId == currentAccount.Id && item.CarNumberId == id);
            var available = !number.IsSold && number.Status == "Свободен";
            var isOwner = number.SellerAccountId == currentAccount.Id;
            var plate = BuildPlate(number.Number, 52, number.Region);
            plate.HorizontalAlignment = HorizontalAlignment.Left;
            plate.Padding = new Avalonia.Thickness(18, 12);
            DetailsContent.Children.Add(plate);
            DetailsContent.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(number.ListingTitle) ? "Регистрационный номер" : number.ListingTitle,
                FontSize = 25, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap
            });
            DetailsContent.Children.Add(new TextBlock
            {
                Text = $"{number.Price:N0} ₽",
                FontSize = 28, FontWeight = FontWeight.Bold, Foreground = Brush("#FFFFFF")
            });
            DetailsContent.Children.Add(new TextBlock
            {
                Text = $"Категория: {MarketplaceService.GetCategory(number)}   ·   Регион: {number.Region}",
                FontSize = 14, Foreground = Brush("#D1DCE7"), TextWrapping = TextWrapping.Wrap
            });
            var statusText = number.Status == "Свободен" ? "В продаже" : number.Status;
            DetailsContent.Children.Add(new Border
            {
                Background = Brush(available ? "#1F3B32" : "#493B26"),
                CornerRadius = new Avalonia.CornerRadius(5),
                Padding = new Avalonia.Thickness(10, 6),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock { Text = statusText, Foreground = Brush(available ? "#A5E2BE" : "#F4D18A"), FontWeight = FontWeight.SemiBold }
            });
            DetailsContent.Children.Add(new Border
            {
                Background = Brush("#1B2838"), BorderBrush = Brush("#33485F"), BorderThickness = new Avalonia.Thickness(1),
                CornerRadius = new Avalonia.CornerRadius(7), Padding = new Avalonia.Thickness(16),
                Child = new StackPanel { Spacing = 8, Children =
                {
                    new TextBlock { Text = "Продавец", FontSize = 12, Foreground = Brush("#B3BFCC") },
                    new TextBlock { Text = seller?.DisplayName ?? "Каталог", FontSize = 16, FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = $"Размещено {number.CreatedAt:dd.MM.yyyy}", FontSize = 12, Foreground = Brush("#B3BFCC") }
                } }
            });
            DetailsContent.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(number.Description) ? "Продавец не добавил описание." : number.Description,
                TextWrapping = TextWrapping.Wrap, FontSize = 14, Foreground = Brush("#D1DCE7"), MaxWidth = 720
            });

            var actions = new WrapPanel { Orientation = Orientation.Horizontal };
            var favorite = new Button { Content = isFavorite ? "Убрать из избранного" : "Добавить в избранное" };
            favorite.Click += async (_, _) =>
            {
                favorite.IsEnabled = false;
                if (await ToggleFavoriteAsync(id))
                {
                    isFavorite = !isFavorite;
                    favorite.Content = isFavorite ? "Убрать из избранного" : "Добавить в избранное";
                }
                favorite.IsEnabled = true;
            };
            actions.Children.Add(favorite);
            if (isOwner && available)
            {
                var edit = new Button { Content = "Изменить объявление", Margin = new Avalonia.Thickness(8, 0) };
                edit.Click += async (_, _) => await EditListingAsync(id);
                actions.Children.Add(edit);
                var remove = new Button { Content = "Снять с продажи" };
                remove.Click += async (_, _) =>
                {
                    if (await RemoveListingAsync(id)) await ShowDetailsAsync(id);
                };
                actions.Children.Add(remove);
            }
            else if (!isOwner && available)
            {
                var buy = new Button { Content = "Оформить заказ", Margin = new Avalonia.Thickness(8, 0) };
                buy.Classes.Add("primary");
                buy.Click += async (_, _) =>
                {
                    buy.IsEnabled = false;
                    var created = await BuyNumberAsync(id);
                    if (!created) buy.IsEnabled = true;
                };
                actions.Children.Add(buy);
            }
            DetailsContent.Children.Add(actions);
        }
        catch (Exception error)
        {
            AppLog.Write(error);
            DetailsContent.Children.Clear();
            DetailsContent.Children.Add(new TextBlock { Text = "Не удалось загрузить объявление. Вернитесь в каталог и повторите попытку.", Foreground = Brush("#FF9A9A"), TextWrapping = TextWrapping.Wrap });
        }
    }

    private async void PublishClick(object? sender, RoutedEventArgs e)
    {
        if (PublishButton.IsEnabled == false) return;
        PublishButton.IsEnabled = false;
        ClearPublishErrors();
        PublishStatus.IsVisible = true;
        try
        {
            var plate = MarketplaceService.NormalizePlateNumber(PlateInput.Text ?? "");
            if (!Regex.IsMatch(plate, "^[АВЕКМНОРСТУХ][0-9]{3}[АВЕКМНОРСТУХ]{2}[0-9]{2,3}$"))
            { PlateError.Text = "Введите российский номер, например Е999ЕЕ99."; PlateError.IsVisible = true; PlateInput.Focus(); return; }
            if (!int.TryParse(RegionInput.Text, out var region) || region is < 1 or > 999)
            { RegionError.Text = "Укажите код региона от 1 до 999."; RegionError.IsVisible = true; RegionInput.Focus(); return; }
            if (!int.TryParse(Regex.Match(plate, @"\d{2,3}$").Value, out var plateRegion) || plateRegion != region)
            { RegionError.Text = "Код региона должен совпадать с окончанием номера."; RegionError.IsVisible = true; RegionInput.Focus(); return; }
            if (!decimal.TryParse(PriceInput.Text, out var price) || price <= 0 || price > 1_000_000_000)
            { PriceError.Text = "Укажите цену больше 0 и не выше 1 000 000 000 ₽."; PriceError.IsVisible = true; PriceInput.Focus(); return; }
            if ((DescriptionInput.Text?.Length ?? 0) > 2000)
            { DescriptionError.Text = "Описание должно содержать не более 2000 символов."; DescriptionError.IsVisible = true; DescriptionInput.Focus(); return; }
            var category = ((ComboBoxItem)CategoryInput.SelectedItem!).Content?.ToString() ?? "Обычный";
            try
            {
                await MarketplaceService.CreateListingAsync(currentAccount.Id, plate, region, price,
                    category, TitleInput.Text ?? "", DescriptionInput.Text ?? "");
            }
            catch (InvalidOperationException error) { PlateError.Text = error.Message; PlateError.IsVisible = true; PlateInput.Focus(); return; }
            PlateInput.Text = RegionInput.Text = PriceInput.Text = TitleInput.Text = DescriptionInput.Text = "";
            await ShowProfileAsync();
            await OpenProfileTabAsync("listings");
            await Notice("Объявление опубликовано и появилось в ваших объявлениях.");
        }
        catch (Exception error) { await ShowWriteError(error, "Не удалось опубликовать объявление."); }
        finally
        {
            PublishButton.IsEnabled = true;
            PublishStatus.IsVisible = false;
        }
    }

    private void ClearPublishErrors()
    {
        PlateError.IsVisible = false;
        RegionError.IsVisible = false;
        PriceError.IsVisible = false;
        DescriptionError.IsVisible = false;
    }

    private void PlateInputChanged(object? sender, TextChangedEventArgs e)
    {
        PlateError.IsVisible = false;
        RegionError.IsVisible = false;
    }

    private void RegionInputChanged(object? sender, TextChangedEventArgs e) => RegionError.IsVisible = false;
    private void PriceInputChanged(object? sender, TextChangedEventArgs e) => PriceError.IsVisible = false;
    private void DescriptionInputChanged(object? sender, TextChangedEventArgs e) => DescriptionError.IsVisible = false;

    private async Task<bool> BuyNumberAsync(int id)
    {
        if (isPaymentFlowActive) return false;
        try
        {
            await using var db = new AppDbContext();
            var number = await db.CarNumbers.AsNoTracking().FirstOrDefaultAsync(item => item.Id == id);
            if (number == null) { await Notice("Это объявление уже недоступно."); return false; }
            if (number.SellerAccountId == currentAccount.Id) { await Notice("Нельзя заказать собственное объявление."); return false; }
            if (number.IsSold || number.Status != "Свободен") { await Notice("Это объявление уже недоступно."); return false; }
            var details = new StackPanel { Margin = new Avalonia.Thickness(22), Spacing = 11, Children =
            {
                new TextBlock { Text = string.IsNullOrWhiteSpace(number.ListingTitle) ? "Автомобильный номер" : number.ListingTitle, FontSize = 17, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap },
                BuildPlate(number.Number, 31, number.Region),
                new TextBlock { Text = $"Регион {number.Region}", Foreground = Brush("#B3BFCC") },
                new TextBlock { Text = $"Итого: {number.Price:N0} ₽", FontSize = 20, FontWeight = FontWeight.Bold },
                new TextBlock { Text = "После подтверждения заказа откроется демонстрационная оплата.", FontSize = 12, Foreground = Brush("#B3BFCC"), TextWrapping = TextWrapping.Wrap }
            } };
            if (!await ShowDialogAsync("Подтвердите покупку", details, 470, 340, "Перейти к оплате")) return false;

            var result = await MarketplaceService.CreatePendingOrderAsync(currentAccount.Id, currentAccount.BuyerId, id);
            if (result == OrderCreateResult.OwnListing) { await Notice("Нельзя заказать собственное объявление."); return false; }
            if (result == OrderCreateResult.Unavailable) { await Notice("Номер уже недоступен. Обновите каталог."); return false; }
            await RunPaymentFlowAsync(await FindOrderIdAsync(id), number.Number, number.Region, number.Price);
            return true;
        }
        catch (Exception error) { await ShowWriteError(error, "Не удалось создать заказ."); return false; }
    }

    private async Task<int> FindOrderIdAsync(int numberId)
    {
        await using var db = new AppDbContext();
        return await db.Orders.Where(order => order.ClientId == currentAccount.BuyerId)
            .Where(order => order.Items.Any(item => item.LicensePlateId == numberId))
            .OrderByDescending(order => order.Id).Select(order => order.Id).FirstAsync();
    }

    private async Task RunPaymentFlowAsync(int orderId, string plate, int region, decimal amount)
    {
        if (isPaymentFlowActive) return;
        isPaymentFlowActive = true;
        try
        {
            var cardNumber = new TextBox { PlaceholderText = "0000 0000 0000 0000", MaxLength = 19 };
            var expiry = new TextBox { PlaceholderText = "MM/YY", MaxLength = 5, Width = 100 };
            var cvv = new TextBox { PlaceholderText = "•••", MaxLength = 4, Width = 100, PasswordChar = '●' };
            Avalonia.Automation.AutomationProperties.SetName(cardNumber, "Номер карты, 16 цифр");
            Avalonia.Automation.AutomationProperties.SetName(expiry, "Срок действия карты, месяц и год");
            Avalonia.Automation.AutomationProperties.SetName(cvv, "CVV или CVC, от 3 до 4 цифр");
            cardNumber.TextChanged += (_, _) => FormatCardNumber(cardNumber);
            expiry.TextChanged += (_, _) => FormatExpiry(expiry);
            cvv.TextChanged += (_, _) => KeepDigits(cvv, 4);
            var errorText = new TextBlock { Foreground = Brush("#FF9A9A"), TextWrapping = TextWrapping.Wrap, IsVisible = false };
            var content = new StackPanel { Margin = new Avalonia.Thickness(22), Spacing = 10, Children =
            {
                new Border { Background = Brush("#1B2838"), CornerRadius = new Avalonia.CornerRadius(8), Padding = new Avalonia.Thickness(15), Child = new StackPanel { Spacing = 5, Children =
                {
                    new TextBlock { Text = "ПОКУПКА", FontSize = 10, FontWeight = FontWeight.Bold, Foreground = Brush("#66C0F4") },
                    new TextBlock { Text = $"{plate} · регион {region}", FontSize = 18, FontWeight = FontWeight.Bold },
                    new TextBlock { Text = $"Заказ #{orderId}  ·  {amount:N0} ₽", Foreground = Brush("#D1DCE7") }
                } } },
                new TextBlock { Text = "Данные карты", FontWeight = FontWeight.Bold, Margin = new Avalonia.Thickness(0, 3, 0, 0) },
                new TextBlock { Text = "Номер карты", Foreground = Brush("#B3BFCC") }, cardNumber,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, Children =
                {
                    new StackPanel { Spacing = 5, Children = { new TextBlock { Text = "Срок действия · MM/YY", Foreground = Brush("#B3BFCC") }, expiry } },
                    new StackPanel { Spacing = 5, Children = { new TextBlock { Text = "CVV/CVC", Foreground = Brush("#B3BFCC") }, cvv } }
                } },
                new TextBlock { Text = "Демонстрационная форма. Данные карты не сохраняются.", FontSize = 11, Foreground = Brush("#A7B3C2"), TextWrapping = TextWrapping.Wrap },
                errorText
            } };
            var accepted = await ShowDialogAsync("Оплата заказа", content, 500, 570, "Оплатить", async () =>
            {
                if (!DemoPaymentValidation.IsCardNumberValid(cardNumber.Text ?? "")) return "Введите номер карты из 16 цифр.";
                if (!DemoPaymentValidation.IsExpiryValid(expiry.Text ?? "")) return "Введите действительный срок в формате MM/YY.";
                if (!DemoPaymentValidation.IsSecurityCodeValid(cvv.Text ?? "")) return "Введите CVV/CVC из 3 или 4 цифр.";
                errorText.Text = "Проверяем данные демонстрационного платежа…";
                errorText.Foreground = Brush("#66C0F4");
                errorText.IsVisible = true;
                await Task.Delay(650);
                return null;
            });
            // Поля карты очищаются сразу после закрытия формы и нигде не сохраняются.
            cardNumber.Text = "";
            expiry.Text = "";
            cvv.Text = "";
            if (!accepted)
            {
                await RefreshPaymentViewsAsync();
                return;
            }

            var code = new TextBox { PlaceholderText = "••••", MaxLength = 4, Width = 120 };
            code.TextChanged += (_, _) => KeepDigits(code, 4);
            var codeError = new TextBlock { Foreground = Brush("#FF9A9A"), TextWrapping = TextWrapping.Wrap, IsVisible = false };
            var verifyContent = new StackPanel { Margin = new Avalonia.Thickness(22), Spacing = 14, Children =
            {
                new Border { Background = Brush("#1B2838"), CornerRadius = new Avalonia.CornerRadius(8), Padding = new Avalonia.Thickness(14), Child = new TextBlock { Text = "Демонстрационное подтверждение. Введите любые четыре цифры", TextWrapping = TextWrapping.Wrap, Foreground = Brush("#D1DCE7") } },
                new TextBlock { Text = "Код подтверждения", Foreground = Brush("#B3BFCC") }, code, codeError
            } };
            var confirmed = await ShowDialogAsync("Подтверждение оплаты", verifyContent, 430, 270, "Подтвердить оплату", async () =>
            {
                if (!DemoPaymentValidation.IsConfirmationCodeValid(code.Text ?? "")) return "Введите ровно четыре цифры.";
                await Task.Delay(250);
                return null;
            });
            if (!confirmed)
            {
                await RefreshPaymentViewsAsync();
                return;
            }

            if (!await OrderService.CompleteDemoPaymentAsync(currentAccount.Id, currentAccount.BuyerId, orderId))
            {
                await Notice("Заказ уже оплачен или больше недоступен. Обновите профиль.");
                await RefreshPaymentViewsAsync();
                return;
            }

            await RefreshPaymentViewsAsync();
            var successContent = new StackPanel { Margin = new Avalonia.Thickness(22), Spacing = 11, Children =
            {
                new TextBlock { Text = "✓  Оплата успешно завершена", FontSize = 20, FontWeight = FontWeight.Bold, Foreground = Brush("#8FD8AE"), TextWrapping = TextWrapping.Wrap },
                BuildPlate(plate, 31, region),
                new TextBlock { Text = $"Стоимость: {amount:N0} ₽\nНомер заказа: #{orderId}", FontSize = 15, TextWrapping = TextWrapping.Wrap }
            } };
            if (await ShowDialogAsync("Покупка завершена", successContent, 460, 310, "Перейти к покупкам"))
            {
                await ShowProfileAsync();
                await OpenProfileTabAsync("purchases");
            }
        }
        finally { isPaymentFlowActive = false; }
    }

    private async Task RefreshPaymentViewsAsync()
    {
        await LoadStoreAsync();
        await ShowProfileAsync();
        await OpenProfileTabAsync("purchases");
    }

    private static void KeepDigits(TextBox box, int maxLength)
    {
        var digits = new string((box.Text ?? "").Where(char.IsDigit).Take(maxLength).ToArray());
        if (box.Text == digits) return;
        var position = box.CaretIndex;
        box.Text = digits;
        box.CaretIndex = Math.Min(position, digits.Length);
    }

    private static void FormatCardNumber(TextBox box)
    {
        var digits = new string((box.Text ?? "").Where(char.IsDigit).Take(16).ToArray());
        var formatted = string.Join(" ", Enumerable.Range(0, (digits.Length + 3) / 4)
            .Select(index => digits.Substring(index * 4, Math.Min(4, digits.Length - index * 4))));
        if (box.Text == formatted) return;
        box.Text = formatted;
        box.CaretIndex = formatted.Length;
    }

    private static void FormatExpiry(TextBox box)
    {
        var digits = new string((box.Text ?? "").Where(char.IsDigit).Take(4).ToArray());
        var formatted = digits.Length > 2 ? digits[..2] + "/" + digits[2..] : digits;
        if (box.Text == formatted) return;
        box.Text = formatted;
        box.CaretIndex = formatted.Length;
    }


    private async Task<bool> ToggleFavoriteAsync(int numberId)
    {
        try
        {
            await MarketplaceService.ToggleFavoriteAsync(currentAccount.Id, numberId);
            if (ProfilePanel.IsVisible || (DetailsPanel.IsVisible && detailsFromProfile))
                await OpenProfileTabAsync(currentProfileTab);
            else
            {
                if (currentPage == "home") await LoadPopularHomeAsync();
                await RefreshCardsAsync();
            }
            return true;
        }
        catch (Exception error) { await ShowWriteError(error, "Не удалось обновить избранное."); return false; }
    }

    private async Task EditListingAsync(int id)
    {
        CarNumber? number;
        try
        {
            await using var db = new AppDbContext();
            number = await db.CarNumbers.FirstOrDefaultAsync(n => n.Id == id && n.SellerAccountId == currentAccount.Id && !n.IsSold && n.Status == "Свободен");
        }
        catch (Exception error) { await ShowWriteError(error, "Не удалось открыть объявление для редактирования."); return; }
        if (number == null) { await Notice("Объявление больше нельзя изменить."); return; }
        var price = new TextBox { Text = number.Price.ToString(), PlaceholderText = "Цена, ₽" };
        var description = new TextBox { Text = number.Description, PlaceholderText = "Описание", Height = 90, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        var content = new StackPanel { Margin = new Avalonia.Thickness(22), Spacing = 9, Children =
        {
            new TextBlock { Text = number.Number, FontSize = 24, FontWeight = FontWeight.Bold, Margin = new Avalonia.Thickness(0, 0, 0, 5) },
            new TextBlock { Text = "Цена, ₽", Foreground = Brush("#D1DCE7") }, price,
            new TextBlock { Text = "Описание", Foreground = Brush("#D1DCE7"), Margin = new Avalonia.Thickness(0, 5, 0, 0) }, description
        } };
        var saved = await ShowDialogAsync("Изменить объявление", content, 460, 360, "Сохранить", async () =>
        {
            if (!decimal.TryParse(price.Text, out var newPrice) || newPrice <= 0 || newPrice > 1_000_000_000)
                return "Укажите цену от 0 до 1 000 000 000 ₽.";
            if ((description.Text?.Length ?? 0) > 2000) return "Описание должно быть не длиннее 2000 символов.";
            try
            {
                if (!await MarketplaceService.UpdateListingAsync(currentAccount.Id, id, newPrice, description.Text ?? ""))
                    return "Объявление больше нельзя изменить.";
                return null;
            }
            catch (Exception error)
            {
                AppLog.Write(error);
                return "Не удалось сохранить объявление. Проверьте соединение и повторите попытку.";
            }
        });
        if (!saved) return;
        await Notice("Объявление сохранено.");
        if (DetailsPanel.IsVisible) await ShowDetailsAsync(id);
        else if (ProfilePanel.IsVisible) await OpenProfileTabAsync(currentProfileTab);
        else await RefreshCardsAsync();
    }

    private async Task DeleteListingClickAsync(int id)
    {
        if (!await ConfirmAsync("Убрать объявление", "Объявление исчезнет из ваших объявлений и каталога. Если по нему есть сделки, они останутся в продажах и истории.")) return;
        try
        {
            var result = await MarketplaceService.DeleteListingAsync(currentAccount.Id, id);
            if (result == ListingDeleteResult.NotFound)
            { await Notice("Объявление не найдено или принадлежит другому аккаунту."); return; }
            if (result == ListingDeleteResult.PendingOrder)
            { await Notice("Номер зарезервирован в ожидающем заказе. Покупатель должен оплатить или отменить заказ."); return; }
            await Notice(result == ListingDeleteResult.Deleted
                ? "Объявление удалено."
                : "Объявление убрано из списка. Продажи и история сделок сохранены.");
            await RefreshProfileStatsAsync();
            await OpenProfileTabAsync("listings");
        }
        catch (Exception error) { await ShowWriteError(error, "Не удалось удалить объявление."); }
    }

    private async Task<bool> RemoveListingAsync(int id)
    {
        try
        {
            if (!await ConfirmAsync("Снять объявление", "Номер перестанет отображаться в активном каталоге.")) return false;
            await using var db = new AppDbContext();
            var number = await db.CarNumbers.FirstOrDefaultAsync(n => n.Id == id && n.SellerAccountId == currentAccount.Id && !n.IsSold && n.Status == "Свободен");
            if (number == null) { await Notice("Объявление уже снято с продажи или недоступно."); return false; }
            number.Status = "Снят с продажи";
            await db.SaveChangesAsync();
            if (ProfilePanel.IsVisible)
            {
                await RefreshProfileStatsAsync();
                await OpenProfileTabAsync("listings");
            }
            else await RefreshCardsAsync();
            return true;
        }
        catch (Exception error) { await ShowWriteError(error, "Не удалось снять объявление с продажи."); return false; }
    }

    private async Task ShowProfileAsync()
    {
        SearchFilterPanel.IsVisible = false;
        ShopPanel.IsVisible = false; ProfilePanel.IsVisible = true;
        DetailsPanel.IsVisible = false;
        SetNavigationState("profile");
        ProfileName.Text = currentAccount.DisplayName;
        ProfileEmail.Text = currentAccount.Email;
        ProfileJoined.Text = $"Профиль с {currentAccount.CreatedAt:dd.MM.yyyy}";
        ProfileAvatar.Text = currentAccount.DisplayName[..1].ToUpperInvariant();
        await RefreshProfileStatsAsync();
        await OpenProfileTabAsync("overview");
    }

    private async Task RefreshProfileStatsAsync()
    {
        try
        {
            await using var db = new AppDbContext();
            var listings = await db.CarNumbers.Where(n => n.SellerAccountId == currentAccount.Id).ToListAsync();
            ActiveListingsStat.Text = listings.Count(n => !n.IsSold && n.Status == "Свободен").ToString();
            SoldListingsStat.Text = listings.Count(n => n.IsSold).ToString();
            var purchasesCount = await db.Orders.CountAsync(order => order.ClientId == currentAccount.BuyerId);
            PurchasesStat.Text = purchasesCount.ToString();
            SalesAmountStat.Text = $"{listings.Where(n => n.IsSold).Sum(n => n.Price):N0} ₽";
        }
        catch (Exception error)
        {
            AppLog.Write(error);
            ActiveListingsStat.Text = SoldListingsStat.Text = PurchasesStat.Text = "—";
            SalesAmountStat.Text = "—";
        }
    }

    private async Task OpenProfileTabAsync(string tab)
    {
        currentProfileTab = tab;
        ProfileCardsPanel.Children.Clear();
        ProfileEmptyMessage.Text = tab switch
        {
            "overview" => "Недавние объявления появятся здесь.",
            "listings" => "Объявлений пока нет. Разместите номер, чтобы начать продавать.",
            "purchases" => "Оформленные заказы появятся здесь.",
            "sales" => "Завершённые продажи появятся здесь.",
            "favorites" => "Сохраняйте понравившиеся объявления, чтобы быстро найти их позже.",
            "history" => "История покупок и продаж появится здесь.",
            _ => "В этом разделе пока нет записей."
        };
        ProfileEmptyMessage.IsVisible = false;
        ProfileRetryButton.IsVisible = false;
        ProfileSectionTitle.Text = tab switch
        {
            "listings" => "Мои объявления", "purchases" => "Покупки", "sales" => "Продажи",
            "favorites" => "Избранное", "history" => "История сделок", "settings" => "Настройки аккаунта", _ => "Недавняя активность"
        };
        try
        {
        await using var db = new AppDbContext();
        if (tab == "overview")
        {
            var recent = await db.CarNumbers.Where(n => n.SellerAccountId == currentAccount.Id && n.Status != "Архивировано").OrderByDescending(n => n.CreatedAt).Take(4).ToListAsync();
            foreach (var item in recent) ProfileCardsPanel.Children.Add(await CreateNumberCardAsync(db, item));
            if (recent.Count == 0) ProfileEmptyMessage.IsVisible = true;
        }
        else if (tab == "listings")
        {
            var numbers = await db.CarNumbers.Where(n => n.SellerAccountId == currentAccount.Id && n.Status != "Архивировано").OrderByDescending(n => n.CreatedAt).ToListAsync();
            foreach (var item in numbers) ProfileCardsPanel.Children.Add(await CreateNumberCardAsync(db, item));
            ProfileEmptyMessage.IsVisible = numbers.Count == 0;
        }
        else if (tab == "purchases")
        {
            var orders = await db.Orders.Include(o => o.Payment).Include(o => o.Items).ThenInclude(i => i.LicensePlate).Where(o => o.ClientId == currentAccount.BuyerId).OrderByDescending(o => o.OrderDate).ToListAsync();
            foreach (var order in orders) ProfileCardsPanel.Children.Add(CreateOrderCard(order));
            ProfileEmptyMessage.IsVisible = orders.Count == 0;
        }
        else if (tab is "sales" or "history")
        {
            var sold = await db.CarNumbers.Include(n => n.Buyer).Where(n => n.SellerAccountId == currentAccount.Id && n.IsSold).OrderByDescending(n => n.CreatedAt).ToListAsync();
            foreach (var number in sold) ProfileCardsPanel.Children.Add(await CreateSaleCardAsync(db, number));
            if (tab == "history")
            {
                var orders = await db.Orders.Include(o => o.Payment).Include(o => o.Items).ThenInclude(i => i.LicensePlate).Where(o => o.ClientId == currentAccount.BuyerId).OrderByDescending(o => o.OrderDate).ToListAsync();
                foreach (var order in orders) ProfileCardsPanel.Children.Add(CreateOrderCard(order));
            }
            ProfileEmptyMessage.IsVisible = ProfileCardsPanel.Children.Count == 0;
        }
        else if (tab == "favorites")
        {
            var ids = db.FavoriteNumbers.Where(f => f.AccountId == currentAccount.Id).Select(f => f.CarNumberId);
            var numbers = await db.CarNumbers.Where(n => ids.Contains(n.Id)).OrderByDescending(n => n.CreatedAt).ToListAsync();
            foreach (var item in numbers) ProfileCardsPanel.Children.Add(await CreateNumberCardAsync(db, item));
            ProfileEmptyMessage.IsVisible = numbers.Count == 0;
        }
        else if (tab == "settings")
        {
            var buyer = await db.Buyers.FindAsync(currentAccount.BuyerId);
            var info = new StackPanel { Spacing = 9, Children =
            {
                new TextBlock { Text = "Информация об аккаунте", FontSize = 18, FontWeight = FontWeight.Bold },
                new TextBlock { Text = $"Имя: {currentAccount.DisplayName}", TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = $"Email: {currentAccount.Email}", TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = $"Телефон: {buyer?.Phone ?? "—"}" },
                new TextBlock { Text = $"Аккаунт создан: {currentAccount.CreatedAt:dd.MM.yyyy}" }
            } };
            ProfileCardsPanel.Children.Add(new Border { Width = 560, Padding = new Avalonia.Thickness(18), CornerRadius = new Avalonia.CornerRadius(7), Background = Brush("#243447"), Child = info });
        }
        }
        catch (Exception error)
        {
            AppLog.Write(error);
            ProfileCardsPanel.Children.Clear();
            ProfileEmptyMessage.Text = "Не удалось загрузить данные профиля. Проверьте подключение к базе и повторите попытку.";
            ProfileEmptyMessage.IsVisible = true;
            ProfileRetryButton.IsVisible = true;
        }
    }

    private Border CreateOrderCard(Order order)
    {
        var names = string.Join(", ", order.Items.Select(i => i.LicensePlate?.Number ?? "Номер"));
        var panel = new StackPanel { Spacing = 8, Children =
        {
            new TextBlock { Text = $"ЗАКАЗ #{order.Id}", FontSize = 10, Foreground = Brush("#66C0F4"), FontWeight = FontWeight.Bold },
            new TextBlock { Text = names, FontSize = 18, FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = $"{order.OrderDate:dd.MM.yyyy}  ·  {order.Status}", FontSize = 12, Foreground = Brush("#A7B3C2") },
            new TextBlock { Text = $"{order.TotalPrice:N0} ₽", FontSize = 18, FontWeight = FontWeight.Bold }
        } };
        if (order.Payment != null)
            panel.Children.Add(new TextBlock { Text = $"Платёж: {order.Payment.Status} · {order.Payment.PaidAt:dd.MM.yyyy HH:mm}", FontSize = 11, Foreground = Brush("#8FD8AE") });
        if (order.Status == "Ожидает оплаты")
        {
            var pay = new Button { Content = "Перейти к оплате", Background = Brush("#0073B7"), HorizontalAlignment = HorizontalAlignment.Stretch };
            var plate = order.Items.FirstOrDefault()?.LicensePlate;
            if (plate != null) pay.Click += async (_, _) => await PayOrderAsync(order.Id, plate.Number, plate.Region, order.TotalPrice);
            var cancel = new Button { Content = "Отменить заказ", Background = Brush("#7B3038"), HorizontalAlignment = HorizontalAlignment.Left };
            cancel.Click += async (_, _) => await CancelOrderAsync(order.Id);
            if (plate != null) panel.Children.Add(pay);
            panel.Children.Add(cancel);
        }
        return new Border { Width = 292, Margin = new Avalonia.Thickness(0, 0, 14, 14), Padding = new Avalonia.Thickness(16), CornerRadius = new Avalonia.CornerRadius(7), Background = Brush("#243447"), Child = panel };
    }

    private async Task PayOrderAsync(int orderId, string plate, int region, decimal amount)
    {
        try
        {
            await using var db = new AppDbContext();
            var status = await db.Orders.AsNoTracking().Where(order => order.Id == orderId && order.ClientId == currentAccount.BuyerId)
                .Select(order => order.Status).FirstOrDefaultAsync();
            if (status != "Ожидает оплаты") { await Notice("Этот заказ уже оплачен или отменён."); await RefreshPaymentViewsAsync(); return; }
            await RunPaymentFlowAsync(orderId, plate, region, amount);
        }
        catch (Exception error) { await ShowWriteError(error, "Не удалось открыть оплату заказа."); }
    }

    private async Task CancelOrderAsync(int orderId)
    {
        if (!await ConfirmAsync("Отменить заказ", "Заказ будет отменён, а номер снова появится в каталоге.")) return;
        try
        {
            if (!await OrderService.CancelPendingOrderAsync(currentAccount.Id, currentAccount.BuyerId, orderId))
            { await Notice("Заказ уже нельзя отменить."); return; }
            await Notice("Заказ отменён.");
            await RefreshProfileStatsAsync();
            await OpenProfileTabAsync(currentProfileTab);
        }
        catch (Exception error) { await ShowWriteError(error, "Не удалось отменить заказ."); }
    }

    private async Task<Border> CreateSaleCardAsync(AppDbContext db, CarNumber number)
    {
        var item = await db.OrderItems.Include(i => i.Order).FirstOrDefaultAsync(i => i.LicensePlateId == number.Id);
        var panel = new StackPanel { Spacing = 9, Children =
        {
            new TextBlock { Text = "ПРОДАЖА", FontSize = 10, Foreground = Brush("#66C0F4"), FontWeight = FontWeight.Bold },
            BuildPlate(number.Number, 27, number.Region),
            new TextBlock { Text = $"Покупатель: {number.Buyer?.FullName ?? "—"}", Foreground = Brush("#A7B3C2"), FontSize = 12 },
            new TextBlock { Text = $"{number.Price:N0} ₽", FontSize = 19, FontWeight = FontWeight.Bold },
            new TextBlock { Text = $"{item?.Order?.OrderDate:dd.MM.yyyy}  ·  {item?.Order?.Status ?? "Продан"}", FontSize = 11, Foreground = Brush("#A7B3C2") }
        } };
        return new Border { Width = 292, Margin = new Avalonia.Thickness(0, 0, 14, 14), Padding = new Avalonia.Thickness(15), CornerRadius = new Avalonia.CornerRadius(7), Background = Brush("#243447"), Child = panel };
    }

    private async void EditProfileClick(object? sender, RoutedEventArgs e)
    {
        var name = new TextBox { Text = currentAccount.DisplayName, PlaceholderText = "Имя" };
        var phone = new TextBox { PlaceholderText = "Телефон" };
        var content = new StackPanel { Margin = new Avalonia.Thickness(22), Spacing = 8, Children =
        {
            new TextBlock { Text = "Имя пользователя", Foreground = Brush("#D1DCE7") }, name,
            new TextBlock { Text = "Телефон", Foreground = Brush("#D1DCE7"), Margin = new Avalonia.Thickness(0, 5, 0, 0) }, phone
        } };
        try
        {
            await using var readDb = new AppDbContext();
            var buyer = await readDb.Buyers.FindAsync(currentAccount.BuyerId);
            if (buyer == null) { await Notice("Профиль не найден."); return; }
            phone.Text = buyer.Phone;
        }
        catch (Exception error) { await ShowWriteError(error, "Не удалось загрузить профиль."); return; }

        var saved = await ShowDialogAsync("Редактировать профиль", content, 430, 250, "Сохранить", async () =>
        {
            var newName = name.Text?.Trim() ?? "";
            var newPhone = phone.Text?.Trim() ?? "";
            if (newName.Length < 2 || newName.Length > 100 || !Regex.IsMatch(newPhone, "^[+0-9 ()-]{7,20}$"))
                return "Проверьте имя (2–100 символов) и телефон.";
            try
            {
                await ProfileService.UpdateAsync(currentAccount.Id, newName, newPhone);
                currentAccount.DisplayName = newName;
                return null;
            }
            catch (Exception error)
            {
                AppLog.Write(error);
                return "Не удалось сохранить профиль. Проверьте соединение и повторите попытку.";
            }
        });
        if (!saved) return;
        ProfileName.Text = currentAccount.DisplayName;
        ProfileAvatar.Text = currentAccount.DisplayName[..1].ToUpperInvariant();
        ProfileButtonName.Text = currentAccount.DisplayName;
        AvatarInitial.Text = currentAccount.DisplayName[..1].ToUpperInvariant();
        await OpenProfileTabAsync(currentProfileTab);
        await Notice("Профиль сохранён.");
    }

    private bool TryReadFilters(out int? region, out decimal? minPrice, out decimal? maxPrice)
    {
        var valid = MarketplaceService.TryParseFilters(RegionFilter.Text ?? "", MinPriceBox.Text ?? "",
            MaxPriceBox.Text ?? "", out region, out minPrice, out maxPrice, out var error);
        FilterError.Text = error;
        FilterError.IsVisible = error.Length > 0;
        if (ListingCount != null && error.Length > 0) ListingCount.Text = "Проверьте фильтры";
        return valid;
    }

    private async void SearchChanged(object? sender, TextChangedEventArgs e)
    {
        if (suppressFilterRefresh) return;
        searchDebounce?.Cancel();
        searchDebounce?.Dispose();
        searchDebounce = new CancellationTokenSource();
        try
        {
            await Task.Delay(250, searchDebounce.Token);
            if (!ProfilePanel.IsVisible) await RefreshCardsAsync();
        }
        catch (OperationCanceledException) { }
    }
    private async void FilterChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (!suppressFilterRefresh) await RefreshCardsAsync();
    }
    private async void HomeClick(object? sender, RoutedEventArgs e) => await OpenPage("home");
    private async void ShopClick(object? sender, RoutedEventArgs e) => await OpenPage("home");
    private async void CatalogClick(object? sender, RoutedEventArgs e)
    {
        SortFilter.SelectedIndex = 0;
        await OpenPage("catalog");
    }
    private async void PopularClick(object? sender, RoutedEventArgs e) => await OpenPage("popular");
    private async void FavoritesClick(object? sender, RoutedEventArgs e) => await OpenPage("favorites");
    private async void SellClick(object? sender, RoutedEventArgs e) => await OpenPage("sell");
    private async void ProfileClick(object? sender, RoutedEventArgs e) => await ShowProfileAsync();
    private async void ProfileSettingsClick(object? sender, RoutedEventArgs e) => await OpenProfileTabAsync("settings");
    private async void ProfileRetryClick(object? sender, RoutedEventArgs e)
    {
        await RefreshProfileStatsAsync();
        await OpenProfileTabAsync(currentProfileTab);
    }
    private async void BackClick(object? sender, RoutedEventArgs e)
    {
        if (DetailsPanel.IsVisible)
        {
            DetailsPanel.IsVisible = false;
            SearchFilterPanel.IsVisible = !detailsFromProfile && IsStoreBrowsePage(currentPage);
            if (detailsFromProfile) ProfilePanel.IsVisible = true;
            else ShopPanel.IsVisible = true;
            return;
        }
        if (ProfilePanel.IsVisible) { await OpenPage(currentPage, remember: false); return; }
        var previous = pageHistory.Count > 0 ? pageHistory.Pop() : "home";
        await OpenPage(previous, remember: false);
    }

    private static bool IsStoreBrowsePage(string page) =>
        page is "home" or "catalog" or "popular" or "mirror" or "digits" or "letters" or "premium" or "favorites";
    private async void FeaturedClick(object? sender, RoutedEventArgs e) { if (featuredNumberId.HasValue) await ShowDetailsAsync(featuredNumberId.Value); }
    private async void RetryClick(object? sender, RoutedEventArgs e)
    {
        await LoadFeaturedAsync();
        await RefreshCardsAsync();
    }
    private async void RetryStoreClick(object? sender, RoutedEventArgs e) => await LoadStoreAsync();
    private async void ResetFiltersClick(object? sender, RoutedEventArgs e)
    {
        suppressFilterRefresh = true;
        SearchBox.Text = "";
        RegionFilter.Text = "";
        MinPriceBox.Text = "";
        MaxPriceBox.Text = "";
        CategoryFilter.SelectedIndex = 0;
        StatusFilter.SelectedIndex = 0;
        SortFilter.SelectedIndex = 0;
        suppressFilterRefresh = false;
        FilterError.IsVisible = false;
        await RefreshCardsAsync();
    }
    private void ResetCategoryFilters(bool resetStatus = false)
    {
        suppressFilterRefresh = true;
        CategoryFilter.SelectedIndex = 0;
        if (resetStatus) StatusFilter.SelectedIndex = 0;
        suppressFilterRefresh = false;
    }
    private void SetNavigationState(string page)
    {
        SetNavigationButton(HomeNav, page == "home");
        SetNavigationButton(SellNav, page == "sell");
        SetNavigationButton(FavoritesNav, page == "favorites");
    }
    private static void SetNavigationButton(Button button, bool isActive)
    {
        button.Foreground = Brush(isActive ? "#66C0F4" : "#C2CCD8");
        button.Background = Brush(isActive ? "#1B2838" : "#00000000");
        button.BorderBrush = Brush(isActive ? "#294963" : "#00000000");
    }
    private async void MirrorsClick(object? sender, RoutedEventArgs e) { ResetCategoryFilters(); await OpenPage("mirror"); }
    private async void DigitsClick(object? sender, RoutedEventArgs e) { ResetCategoryFilters(); await OpenPage("digits"); }
    private async void LettersClick(object? sender, RoutedEventArgs e) { ResetCategoryFilters(); await OpenPage("letters"); }
    private async void PremiumClick(object? sender, RoutedEventArgs e) { ResetCategoryFilters(); await OpenPage("premium"); }
    private async void CategoriesClick(object? sender, RoutedEventArgs e) { ResetCategoryFilters(resetStatus: true); await OpenPage("catalog"); }
    private async void ProfileOverviewClick(object? sender, RoutedEventArgs e) => await OpenProfileTabAsync("overview");
    private async void MyListingsClick(object? sender, RoutedEventArgs e) => await OpenProfileTabAsync("listings");
    private async void MyPurchasesClick(object? sender, RoutedEventArgs e) => await OpenProfileTabAsync("purchases");
    private async void MySalesClick(object? sender, RoutedEventArgs e) => await OpenProfileTabAsync("sales");
    private async void MyFavoritesClick(object? sender, RoutedEventArgs e) => await OpenProfileTabAsync("favorites");
    private async void MyHistoryClick(object? sender, RoutedEventArgs e) => await OpenProfileTabAsync("history");
    private async void LogoutClick(object? sender, RoutedEventArgs e)
    {
        if (await ConfirmAsync("Выйти из аккаунта", "Вы вернётесь к экрану авторизации.")) LogoutRequested?.Invoke();
    }

    private void ShowEmpty(string message) { CardsPanel.Children.Clear(); EmptyMessage.Text = message; EmptyMessage.IsVisible = true; }
    private static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));
    private async Task Notice(string message) => await ShowDialogAsync("Номерной", new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Avalonia.Thickness(22) }, 410, 190, "Понятно");

    private async Task ShowWriteError(Exception error, string message)
    {
        AppLog.Write(error);
        await Notice(message);
    }

    private async Task<bool> ConfirmAsync(string title, string message)
    {
        var result = await ShowDialogAsync(title, new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Margin = new Avalonia.Thickness(22) }, 420, 190, "Продолжить");
        return result;
    }

    private async Task<bool> ShowDialogAsync(string title, Control content, double width, double height, string okText = "Закрыть")
        => await ShowDialogAsync(title, content, width, height, okText, null);

    private async Task<bool> ShowDialogAsync(string title, Control content, double width, double height,
        string okText, Func<Task<string?>>? onAccept)
    {
        var window = new Window { Title = title, Width = width, Height = height, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var layout = new StackPanel { Children = { content } };
        var ok = new Button { Content = okText, Background = Brush("#0073B7"), BorderBrush = Brush("#0073B7"), Margin = new Avalonia.Thickness(8) };
        var errorText = new TextBlock { Foreground = Brush("#FF8A8A"), TextWrapping = TextWrapping.Wrap, Margin = new Avalonia.Thickness(12, 0) };
        Avalonia.Automation.AutomationProperties.SetLiveSetting(errorText, Avalonia.Automation.AutomationLiveSetting.Assertive);
        var cancel = new Button { Content = "Отмена", Margin = new Avalonia.Thickness(8) };
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, ok } };
        layout.Children.Add(errorText); layout.Children.Add(row); window.Content = layout;
        var result = false;
        ok.Click += async (_, _) =>
        {
            if (onAccept == null)
            {
                result = true;
                window.Close();
                return;
            }

            ok.IsEnabled = false;
            cancel.IsEnabled = false;
            ok.Content = "Сохраняем…";
            try
            {
                var error = await onAccept();
                if (error != null)
                {
                    errorText.Text = error;
                    ok.Content = okText;
                    ok.IsEnabled = true;
                    cancel.IsEnabled = true;
                    return;
                }
                result = true;
                window.Close();
            }
            catch (Exception error)
            {
                AppLog.Write(error);
                errorText.Text = "Не удалось сохранить изменения. Проверьте данные и повторите попытку.";
                ok.Content = okText;
                ok.IsEnabled = true;
                cancel.IsEnabled = true;
            }
        };
        cancel.Click += (_, _) => window.Close();
        await window.ShowDialog(this);
        return result;
    }
}
