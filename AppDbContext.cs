using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

// Контекст и связи SQLite

// Контекст EF Core задаёт таблицы, связи и SQLite.
public class AppDbContext : DbContext
{
    // Путь можно переопределить для встроенных проверок.
    private readonly string? _databasePath;

    // Конструктор без параметров нужен командам EF Core.
    public AppDbContext() { }

    // Этот конструктор задаёт отдельную базу для проверок.
    public AppDbContext(string databasePath) => _databasePath = databasePath;

    // Таблица автомобильных номеров.
    public DbSet<CarNumber> CarNumbers => Set<CarNumber>();

    // Таблица покупателей.
    public DbSet<Buyer> Buyers => Set<Buyer>();

    // Таблица заказов.
    public DbSet<Order> Orders => Set<Order>();

    // Таблица позиций заказов.
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ShopAccount> ShopAccounts => Set<ShopAccount>();
    public DbSet<FavoriteNumber> FavoriteNumbers => Set<FavoriteNumber>();

    // Пользовательская база имеет единый путь; проверки передают отдельный файл.
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        var path = _databasePath ?? CarShop.DatabaseLocation.GetPath();
        optionsBuilder.UseSqlite(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            ForeignKeys = true
        }.ToString());
    }

    // Здесь задаются уникальность активных объявлений и связи покупателей с номерами.
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Историю перепродаж сохраняем, но активный номер нельзя выставить дважды.
        modelBuilder.Entity<CarNumber>().HasIndex(number => number.Number).IsUnique()
            .HasFilter("\"IsSold\" = 0 AND \"Status\" IN ('Свободен', 'Забронирован')");
        modelBuilder.Entity<ShopAccount>().HasIndex(account => account.Email).IsUnique();
        modelBuilder.Entity<ShopAccount>().HasOne(account => account.Buyer).WithMany().HasForeignKey(account => account.BuyerId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CarNumber>().HasOne(number => number.SellerAccount).WithMany().HasForeignKey(number => number.SellerAccountId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<FavoriteNumber>().HasIndex(favorite => new { favorite.AccountId, favorite.CarNumberId }).IsUnique();
        modelBuilder.Entity<FavoriteNumber>().HasOne<ShopAccount>().WithMany().HasForeignKey(favorite => favorite.AccountId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<FavoriteNumber>().HasOne<CarNumber>().WithMany().HasForeignKey(favorite => favorite.CarNumberId).OnDelete(DeleteBehavior.Cascade);

        // EF не обнуляет связь, а SQLite запрещает удалить покупателя с номерами.
        modelBuilder.Entity<CarNumber>()
            .HasOne(number => number.Buyer)
            .WithMany(buyer => buyer.CarNumbers)
            .HasForeignKey(number => number.BuyerId)
            .OnDelete(DeleteBehavior.ClientNoAction);

        // Позиции удаляются вместе с заказом.
        modelBuilder.Entity<Order>().HasMany(order => order.Items).WithOne(item => item.Order).HasForeignKey(item => item.OrderId).OnDelete(DeleteBehavior.Cascade);

        // Номер нельзя удалить из существующей позиции.
        modelBuilder.Entity<OrderItem>().HasOne(item => item.LicensePlate).WithMany().HasForeignKey(item => item.LicensePlateId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<Payment>().HasIndex(payment => payment.OrderId).IsUnique();
        modelBuilder.Entity<Payment>().HasOne(payment => payment.Order).WithOne(order => order.Payment).HasForeignKey<Payment>(payment => payment.OrderId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<OrderItem>().HasIndex(item => new { item.OrderId, item.LicensePlateId }).IsUnique();

        modelBuilder.Entity<CarNumber>().ToTable(table =>
        {
            table.HasCheckConstraint("CK_CarNumbers_Region", "\"Region\" BETWEEN 1 AND 999");
            table.HasCheckConstraint("CK_CarNumbers_Price", "CAST(\"Price\" AS NUMERIC) BETWEEN 0 AND 1000000000");
            table.HasCheckConstraint("CK_CarNumbers_Category", "\"Category\" IN ('Обычный', 'Зеркальные', 'Одинаковые цифры', 'Одинаковые буквы', 'Премиальные')");
            table.HasCheckConstraint("CK_CarNumbers_Status", "\"Status\" IN ('Свободен', 'Забронирован', 'Продан', 'Снят с продажи', 'Архивировано')");
            table.HasCheckConstraint("CK_CarNumbers_SoldStatus", "(\"IsSold\" = 1 AND \"Status\" IN ('Продан', 'Архивировано')) OR (\"IsSold\" = 0 AND \"Status\" IN ('Свободен', 'Забронирован', 'Снят с продажи', 'Архивировано'))");
            table.HasCheckConstraint("CK_CarNumbers_ReservationBuyer", "\"Status\" != 'Забронирован' OR \"BuyerId\" IS NOT NULL");
        });
        modelBuilder.Entity<Order>().ToTable(table =>
        {
            table.HasCheckConstraint("CK_Orders_Status", "\"Status\" IN ('Новый', 'Ожидает оплаты', 'Оплачен', 'В обработке', 'Завершён', 'Отменён')");
            table.HasCheckConstraint("CK_Orders_TotalPrice", "CAST(\"TotalPrice\" AS NUMERIC) BETWEEN 0 AND 1000000000");
        });
        modelBuilder.Entity<OrderItem>().ToTable(table =>
            table.HasCheckConstraint("CK_OrderItems_Price", "CAST(\"Price\" AS NUMERIC) BETWEEN 0 AND 1000000000"));
        modelBuilder.Entity<Payment>().ToTable(table =>
        {
            table.HasCheckConstraint("CK_Payments_Status", "\"Status\" IN ('Успешно', 'Ошибка', 'Отменён', 'Возврат')");
            table.HasCheckConstraint("CK_Payments_Amount", "CAST(\"Amount\" AS NUMERIC) BETWEEN 0 AND 1000000000");
        });

        // История заказа защищает клиента.
        modelBuilder.Entity<Order>().HasOne(order => order.Client).WithMany().HasForeignKey(order => order.ClientId).OnDelete(DeleteBehavior.ClientNoAction);
    }
}
