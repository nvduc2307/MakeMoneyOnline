using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ManageLoginMac.ViewModels;
using ManageLoginMac.Views;

namespace ManageLoginMac;

public class App : Application
{
    public static MainWindow? MainWindow { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            MainWindow = new MainWindow { DataContext = new MainViewModel() };
            desktop.MainWindow = MainWindow;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
