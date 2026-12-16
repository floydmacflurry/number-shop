using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;

namespace CarShop;

public static class AccountAuth
{
    public static async Task<ShopAccount?> LoginAsync(string email, string password, string? databasePath = null)
    {
        await using var db = databasePath == null ? new AppDbContext() : new AppDbContext(databasePath);
        var account = await db.ShopAccounts.FirstOrDefaultAsync(item => item.Email == email);
        return account != null && VerifyPassword(password, account.PasswordHash) ? account : null;
    }

    public static async Task<ShopAccount?> RegisterAsync(string name, string email, string phone, string password, string? databasePath = null)
    {
        await using var db = databasePath == null ? new AppDbContext() : new AppDbContext(databasePath);
        if (await db.ShopAccounts.AnyAsync(item => item.Email == email)) return null;
        var buyer = new Buyer { FullName = name, Phone = phone, Email = email };
        var account = new ShopAccount
        {
            Email = email,
            PasswordHash = HashPassword(password),
            DisplayName = name,
            Buyer = buyer
        };
        db.ShopAccounts.Add(account);
        await db.SaveChangesAsync();
        return account;
    }

    private static string HashPassword(string value)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(value, salt, 120000, HashAlgorithmName.SHA256, 32);
        return Convert.ToBase64String(salt.Concat(hash).ToArray());
    }

    private static bool VerifyPassword(string value, string saved)
    {
        try
        {
            var bytes = Convert.FromBase64String(saved);
            return bytes.Length > 16 && CryptographicOperations.FixedTimeEquals(
                bytes[16..], Rfc2898DeriveBytes.Pbkdf2(value, bytes[..16], 120000, HashAlgorithmName.SHA256, 32));
        }
        catch { return false; }
    }
}
