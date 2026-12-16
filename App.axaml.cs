using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace CarShop;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var login = new LoginWindow();
            desktop.MainWindow = login;
            login.Authenticated += account =>
            {
                var store = new MainWindow(account);
                store.LogoutRequested += () =>
                {
                    var nextLogin = new LoginWindow();
                    desktop.MainWindow = nextLogin;
                    nextLogin.Authenticated += signedIn => OpenStore(desktop, nextLogin, signedIn);
                    nextLogin.Show();
                    store.Close();
                };
                desktop.MainWindow = store;
                store.Show();
                login.Close();
            };
        }
        base.OnFrameworkInitializationCompleted();
    }

    private static void OpenStore(IClassicDesktopStyleApplicationLifetime desktop, LoginWindow login, ShopAccount account)
    {
        var store = new MainWindow(account);
        store.LogoutRequested += () =>
        {
            var nextLogin = new LoginWindow();
            desktop.MainWindow = nextLogin;
            nextLogin.Authenticated += signedIn => OpenStore(desktop, nextLogin, signedIn);
            nextLogin.Show();
            store.Close();
        };
        desktop.MainWindow = store;
        store.Show();
        login.Close();
    }
}
