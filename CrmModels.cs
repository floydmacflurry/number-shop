using System.ComponentModel.DataAnnotations;

// СТАТУСЫ CRM

// Допустимые этапы заказа.
public static class OrderStatuses
{
    // Список статусов.
    public static readonly string[] All =
    {
        "Новый", "Ожидает оплаты", "Оплачен",
        "В обработке", "Завершён", "Отменён"
    };
}

// МОДЕЛЬ ЗАКАЗА

// Заказ хранит клиента и позиции.
public class Order
{
    // Первичный ключ.
    [Key]
    public int Id { get; set; }

    // Связанный клиент.
    [Range(1, int.MaxValue)]
    public int ClientId { get; set; }

    // Данные клиента.
    public Buyer? Client { get; set; }

    // Дата создания.
    public DateTime OrderDate { get; set; } = DateTime.Now;

    // Текущий статус.
    [Required, MaxLength(30)]
    public string Status { get; set; } = "Новый";

    // Общая сумма.
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal TotalPrice { get; set; }

    // Список позиций.
    public List<OrderItem> Items { get; set; } = new();

    public Payment? Payment { get; set; }
}

// МОДЕЛЬ ПОЗИЦИИ

// Позиция содержит номер заказа.
public class OrderItem
{
    // Первичный ключ.
    [Key]
    public int Id { get; set; }

    // Ссылка на заказ.
    public int OrderId { get; set; }

    // Загруженный заказ.
    public Order? Order { get; set; }

    // Ссылка на номер.
    public int LicensePlateId { get; set; }

    // Загруженный номер.
    public CarNumber? LicensePlate { get; set; }

    // Цена при покупке.
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal Price { get; set; }
}

// Запись демонстрационного платежа хранит только результат и сумму.
public class Payment
{
    [Key]
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order? Order { get; set; }

    [Required, MaxLength(20)]
    public string Status { get; set; } = "Успешно";

    [Range(typeof(decimal), "0", "1000000000")]
    public decimal Amount { get; set; }

    public DateTime PaidAt { get; set; } = DateTime.Now;
}
