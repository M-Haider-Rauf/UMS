using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace UniversityManagementSystem;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .LogToTrace();
}

public sealed class App : Application
{
    private UniversityDatabase? _database;

    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
        UiTheme.Install(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _database = new UniversityDatabase();
            desktop.MainWindow = new MainWindow(_database);
            desktop.Exit += (_, _) => _database.Dispose();
        }

        base.OnFrameworkInitializationCompleted();
    }
}
