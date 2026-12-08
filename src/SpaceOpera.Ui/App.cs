namespace SpaceOpera.Ui;

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using SpaceOpera.Ai;

public sealed class App : Application
{
    /// <summary>Bataille à rejouer, fixée par Program avant le démarrage.</summary>
    public static BattleReplay? Replay { get; set; }

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && Replay is not null)
            desktop.MainWindow = new MainWindow(Replay);
        base.OnFrameworkInitializationCompleted();
    }
}
