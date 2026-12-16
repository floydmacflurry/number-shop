using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

// МОДЕЛИ магазина и CRM

// ДАННЫЕ НОМЕРА

// Класс автомобильного номера хранит его характеристики и покупателя.
public class CarNumber
{
    // Id создаётся базой данных автоматически.
    [Key]
    public int Id { get; set; }

    // В номере разрешён стандартный российский формат.
    [Required(ErrorMessage = "Номер обязателен.")]
    [MinLength(8, ErrorMessage = "В номере должно быть не меньше 8 символов.")]
    [MaxLength(9, ErrorMessage = "В номере должно быть не больше 9 символов.")]
    [RegularExpression("^[АВЕКМНОРСТУХ][0-9]{3}[АВЕКМНОРСТУХ]{2}[0-9]{2,3}$", ErrorMessage = "Неверный формат автомобильного номера.")]
    public string Number { get; set; } = "";

    // Цена не может быть отрицательной.
    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = "Цена должна быть от 0 до 1 000 000 000.")]
    public decimal Price { get; set; }

    // Код региона записан числом от 1 до 999.
    [Range(1, 999, ErrorMessage = "Код региона должен быть от 1 до 999.")]
    public int Region { get; set; }

    // Этот флаг меняется при продаже номера.
    public bool IsSold { get; set; }

    // Статус номера в CRM.
    [MaxLength(20)]
    public string Status { get; set; } = "Свободен";

    // Дата добавления задаётся при создании записи.
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // Покупатель может отсутствовать, пока номер свободен.
    public int? BuyerId { get; set; }

    public int? SellerAccountId { get; set; }
    public ShopAccount? SellerAccount { get; set; }
    public string Category { get; set; } = "Обычный";
    public string ListingTitle { get; set; } = "";
    public string Description { get; set; } = "";

    // Навигационное свойство помогает EF загрузить покупателя.
    [ForeignKey(nameof(BuyerId))]
    public Buyer? Buyer { get; set; }
}

public class ShopAccount
{
    [Key] public int Id { get; set; }
    [Required, MaxLength(120)] public string Email { get; set; } = "";
    [Required, MaxLength(256)] public string PasswordHash { get; set; } = "";
    [Required, MaxLength(100)] public string DisplayName { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public int BuyerId { get; set; }
    public Buyer? Buyer { get; set; }
}

public class FavoriteNumber
{
    [Key] public int Id { get; set; }
    public int AccountId { get; set; }
    public int CarNumberId { get; set; }
}

// ДАННЫЕ КЛИЕНТА

// Класс покупателя хранит имя, телефон и его номера.
public class Buyer
{
    // Id покупателя — первичный ключ.
    [Key]
    public int Id { get; set; }

    // Имя покупателя обязательно.
    [Required(ErrorMessage = "Имя покупателя обязательно.")]
    [MaxLength(100, ErrorMessage = "Имя не должно быть длиннее 100 символов.")]
    public string FullName { get; set; } = "";

    // Телефон также обязателен и ограничен по длине.
    [Required(ErrorMessage = "Телефон покупателя обязателен.")]
    [MaxLength(20, ErrorMessage = "Телефон не должен быть длиннее 20 символов.")]
    [RegularExpression("^[+0-9 ()-]{7,20}$", ErrorMessage = "Телефон содержит недопустимые символы.")]
    public string Phone { get; set; } = "";

    // Email клиента может отсутствовать.
    [MaxLength(120)]
    [EmailAddress(ErrorMessage = "Некорректный email.")]
    public string? Email { get; set; }

    // Дата создания карточки клиента.
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    // Один покупатель может иметь несколько номеров.
    public List<CarNumber> CarNumbers { get; set; } = new();
}

// ДАННЫЕ ДЛЯ ВЫВОДА

// DTO нужен только для удобного вывода номера и сведений о покупателе.
public class CarNumberDto
{
    // В DTO копируется ключ записи.
    public int Id { get; set; }

    // В DTO копируется сам регистрационный знак.
    public string Number { get; set; } = "";

    // В DTO копируется цена.
    public decimal Price { get; set; }

    // В DTO копируется код региона.
    public int Region { get; set; }

    // Статус для CRM.
    [MaxLength(20)]
    public string Status { get; set; } = "Свободен";

    // Имя и телефон покупателя выводятся, если он есть.
    public string BuyerInfo { get; set; } = "—";
}
