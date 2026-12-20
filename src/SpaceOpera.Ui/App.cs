namespace SpaceOpera.Ui;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using SpaceOpera.Ai;

public sealed class App : Application
{
    /// <summary>Bataille à rejouer, fixée par Program avant le démarrage.</summary>
    public static BattleReplay? Replay { get; set; }
    /// <summary>Mode MJ (n° 852) : vérité, les deux camps, journal complet et chronique de l'IA.</summary>
    public static bool GameMaster { get; set; }
    /// <summary>Camp du joueur hors mode MJ.</summary>
    public static int PlayerSide { get; set; }
    /// <summary>Définitions en jeu pour les infobulles (n° 882).</summary>
    public static IReadOnlyDictionary<string, Core.Definitions.GlossaryTerm> Glossary { get; set; } =
        new Dictionary<string, Core.Definitions.GlossaryTerm>();

    /// <summary>Atelier des modules à ouvrir au lieu du rejeu (--atelier).</summary>
    public static Func<Window>? Workshop { get; set; }

    public override void Initialize()
    {
        RequestedThemeVariant = DisplayOptions.Light ? ThemeVariant.Light : ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime shop && Workshop is not null)
            shop.MainWindow = Workshop();
        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop && Replay is not null)
            desktop.MainWindow = new MainWindow(Replay, GameMaster, new Core.Battle.SideId(PlayerSide));
        base.OnFrameworkInitializationCompleted();
    }
}
