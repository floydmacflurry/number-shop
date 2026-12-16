using System.Text.RegularExpressions;

namespace CarShop;

public static class DemoPaymentValidation
{
    public static bool IsCardNumberValid(string value) => Digits(value).Length == 16;

    public static bool IsExpiryValid(string value, DateTime? today = null)
    {
        if (!Regex.IsMatch(value, "^(0[1-9]|1[0-2])/\\d{2}$")) return false;
        var month = int.Parse(value[..2]);
        var year = 2000 + int.Parse(value[3..]);
        var expiryEnd = new DateTime(year, month, 1).AddMonths(1);
        return expiryEnd > (today ?? DateTime.Now).Date;
    }

    public static bool IsSecurityCodeValid(string value) =>
        value.Length is 3 or 4 && value.All(char.IsDigit);

    public static bool IsConfirmationCodeValid(string value) =>
        value.Length == 4 && value.All(char.IsDigit);

    private static string Digits(string value) => new(value.Where(char.IsDigit).ToArray());
}
