using System.Net.Mail;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.Sqlite;

namespace CarShop;

public partial class LoginWindow : Window
{
    private bool isBusy;
    public event Action<ShopAccount>? Authenticated;

    public LoginWindow()
    {
        InitializeComponent();
        Avalonia.Automation.AutomationProperties.SetName(AuthHeroImage, "Иллюстрация автомобиля на дороге");
        Avalonia.Automation.AutomationProperties.SetName(LoginEmail, "Электронная почта");
        Avalonia.Automation.AutomationProperties.SetName(LoginPassword, "Пароль");
        Avalonia.Automation.AutomationProperties.SetName(RegisterName, "Имя пользователя, обязательное поле");
        Avalonia.Automation.AutomationProperties.SetName(RegisterEmail, "Электронная почта, обязательное поле");
        Avalonia.Automation.AutomationProperties.SetName(RegisterPhone, "Телефон, обязательное поле");
        Avalonia.Automation.AutomationProperties.SetName(RegisterPassword, "Пароль, обязательное поле");
        Avalonia.Automation.AutomationProperties.SetName(RegisterRepeatPassword, "Повтор пароля, обязательное поле");
        Avalonia.Automation.AutomationProperties.SetLiveSetting(LoginError, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(RegisterError, Avalonia.Automation.AutomationLiveSetting.Assertive);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(LoginStatus, Avalonia.Automation.AutomationLiveSetting.Polite);
        Avalonia.Automation.AutomationProperties.SetLiveSetting(RegisterStatus, Avalonia.Automation.AutomationLiveSetting.Polite);
    }

    private async void LoginClick(object? sender, RoutedEventArgs e) => await TryLoginAsync();

    private async Task TryLoginAsync()
    {
        if (isBusy) return;
        var email = (LoginEmail.Text ?? "").Trim().ToLowerInvariant();
        var password = LoginPassword.Text ?? "";
        if (!MailAddress.TryCreate(email, out _) || password.Length == 0)
        {
            if (!MailAddress.TryCreate(email, out _)) LoginEmail.Focus(); else LoginPassword.Focus();
            ShowLoginError("Введите корректную почту и пароль.");
            return;
        }
        LoginError.IsVisible = false;
        SetBusy(false, true);
        try
        {
            await EnsureDatabase();
            var account = await AccountAuth.LoginAsync(email, password);
            if (account == null) { ShowLoginError("Почта или пароль не подошли."); return; }
            Authenticated?.Invoke(account);
        }
        catch (Exception error)
        {
            AppLog.Write(error);
            ShowLoginError("Не удалось выполнить вход. Проверьте соединение и повторите попытку.");
        }
        finally { SetBusy(false, false); }
    }

    private async void RegisterClick(object? sender, RoutedEventArgs e) => await TryRegisterAsync();

    private async Task TryRegisterAsync()
    {
        if (isBusy) return;
        var name = (RegisterName.Text ?? "").Trim();
        var email = (RegisterEmail.Text ?? "").Trim().ToLowerInvariant();
        var phone = Regex.Replace((RegisterPhone.Text ?? "").Trim(), "\\s", "");
        var password = RegisterPassword.Text ?? "";
        if (name.Length is < 2 or > 100) { RegisterName.Focus(); ShowRegisterError("Имя должно содержать от 2 до 100 символов."); return; }
        if (!MailAddress.TryCreate(email, out _)) { RegisterEmail.Focus(); ShowRegisterError("Введите корректный адрес электронной почты."); return; }
        if (!Regex.IsMatch(phone, "^[+0-9 ()-]{7,20}$")) { RegisterPhone.Focus(); ShowRegisterError("Введите телефон длиной от 7 до 20 символов."); return; }
        if (password.Length < 8) { RegisterPassword.Focus(); ShowRegisterError("Пароль должен содержать не менее 8 символов."); return; }
        if (password != RegisterRepeatPassword.Text) { RegisterRepeatPassword.Focus(); ShowRegisterError("Пароли не совпадают."); return; }
        RegisterError.IsVisible = false;
        SetBusy(true, true);
        try
        {
            await EnsureDatabase();
            var account = await AccountAuth.RegisterAsync(name, email, phone, password);
            if (account == null) { ShowRegisterError("Аккаунт с такой почтой уже существует."); return; }
            Authenticated?.Invoke(account);
        }
        catch (Exception error)
        {
            AppLog.Write(error);
            ShowRegisterError(IsDuplicateEmail(error)
                ? "Аккаунт с такой почтой уже существует."
                : "Не удалось создать аккаунт. Проверьте соединение и повторите попытку.");
        }
        finally { SetBusy(true, false); }
    }

    private static bool IsDuplicateEmail(Exception error)
    {
        for (Exception? current = error; current != null; current = current.InnerException)
        {
            if (current is SqliteException sqlite && sqlite.SqliteErrorCode == 19
                && sqlite.Message.Contains("ShopAccounts.Email", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private async Task EnsureDatabase()
    {
        await using var db = new AppDbContext();
        await db.Database.MigrateAsync();
    }

    private void ShowRegisterClick(object? sender, RoutedEventArgs e)
    {
        LoginForm.IsVisible = false;
        RegisterForm.IsVisible = true;
        RegisterError.IsVisible = false;
        RegisterName.Focus();
    }

    private void ShowLoginClick(object? sender, RoutedEventArgs e)
    {
        RegisterForm.IsVisible = false;
        LoginForm.IsVisible = true;
        LoginError.IsVisible = false;
        LoginEmail.Focus();
    }

    private async void LoginKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await LoginClickAsync();
    }

    private async void RegisterKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) await RegisterClickAsync();
    }

    private async Task LoginClickAsync() => await TryLoginAsync();
    private async Task RegisterClickAsync() => await TryRegisterAsync();

    private void ShowLoginError(string message) { LoginError.Text = message; LoginError.IsVisible = true; }
    private void ShowRegisterError(string message) { RegisterError.Text = message; RegisterError.IsVisible = true; }

    private void SetBusy(bool isRegistration, bool isBusy)
    {
        this.isBusy = isBusy;
        if (isRegistration)
        {
            RegisterSubmitButton.IsEnabled = !isBusy;
            RegisterStatus.IsVisible = isBusy;
            RegisterStatus.Text = "Создаём аккаунт…";
        }
        else
        {
            LoginSubmitButton.IsEnabled = !isBusy;
            LoginStatus.IsVisible = isBusy;
            LoginStatus.Text = "Проверяем данные…";
        }
    }
}
