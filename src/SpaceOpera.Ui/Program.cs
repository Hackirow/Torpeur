// IHM de base de Torpeur (n° 441, Avalonia). Usage :
//   SpaceOpera.Ui [graine] [doctrine attaquant] [doctrine défenseur] [--camp N] [--mj]
//   SpaceOpera.Ui --screenshot fichier.png [graine] [impulse] [vue 0|1|2] [vaisseau] [--scenario id]   rendu sans écran
//   Options d'affichage (n° 1424), partout : --clair, --contraste, --confortable
//   SpaceOpera.Ui --atelier [famille] [plan|conception] [taille] [curseur=cran (−2 à +2) …] [dimension=valeur …] [responsable=… lieu=… date=…] [ressource=munitions|ordonnance|rations|kits|civil] [--screenshot fichier.png]
//     atelier des modules : plan d'ingénierie et conception par famille revue (consigne JB du 13/12)
// Mode MJ (n° 852) : --mj (ou --debug, --triche), ou TORPEUR_MJ=1 dans l'environnement. Il ouvre la vérité, les deux
// camps, le journal complet et la chronique de l'IA ; sans lui, le joueur (camp 0, ou --camp N) ne voit que ce que son
// camp sait. Le rendu sans écran est un outil de mise au point : il est en mode MJ, sauf avec --camp sans --mj.
using System.Globalization;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;
using SpaceOpera.Ui;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
var catalog = CatalogLoader.LoadFromDirectory(Path.Combine(AppContext.BaseDirectory, "data"));
App.Glossary = catalog.Glossary;
Pictos.Load(Path.Combine(AppContext.BaseDirectory, "data", "ui-pictos.json"));
args = DisplayOptions.Parse(args);
(App.GameMaster, args) = GameMasterMode.Parse(args, Environment.GetEnvironmentVariable(GameMasterMode.EnvironmentVariable));
int campAt = Array.IndexOf(args, "--camp");
bool campGiven = campAt >= 0;
if (campAt >= 0 && campAt + 1 < args.Length)
{
    App.PlayerSide = int.Parse(args[campAt + 1], CultureInfo.InvariantCulture);
    args = [.. args[..campAt], .. args[(campAt + 2)..]];
}

if (args.Length > 0 && args[0] == "--atelier")
{
    int shotAt = Array.IndexOf(args, "--screenshot");
    string? shot = shotAt > 0 && shotAt + 1 < args.Length ? args[shotAt + 1] : null;
    var rest = (shotAt > 0 ? args[1..shotAt].Concat(args[(shotAt + 2)..]) : args[1..]).ToArray();
    string? family = rest.Length > 0 && !rest[0].Contains('=') ? rest[0] : null;
    int tab = rest.Contains("conception") ? 1 : 0;
    int size = rest.Select(a => int.TryParse(a, CultureInfo.InvariantCulture, out int n) ? n : 0).FirstOrDefault(n => n > 0, 0);
    string[] texts = ["portee=", "responsable=", "lieu=", "date=", "ressource="];
    var sliders = rest.Where(a => a.Contains('=') && !texts.Any(t => a.StartsWith(t, StringComparison.Ordinal)))
        .ToDictionary(a => a.Split('=')[0], a => int.Parse(a.Split('=')[1], CultureInfo.InvariantCulture));
    string? rangeArg = rest.FirstOrDefault(a => a.StartsWith("portee=", StringComparison.Ordinal));
    double? range = rangeArg is null ? null : double.Parse(rangeArg[7..], CultureInfo.InvariantCulture);
    ModuleWorkshop Open()
    {
        var w = new ModuleWorkshop(catalog.ModuleFamilies, family);
        if (size > 0 || sliders.Count > 0 || range is not null) w.Apply(size, sliders, range);
        string? Arg(string key) => rest.FirstOrDefault(a => a.StartsWith(key + "=", StringComparison.Ordinal))?[(key.Length + 1)..];
        w.Sign(Arg("responsable"), Arg("lieu"), Arg("date"));
        if (Arg("ressource") is { } resource) w.ChooseResource(resource);
        w.SetTab(tab);
        return w;
    }
    if (shot is not null)
    {
        AppBuilder.Configure<App>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .SetupWithoutStarting();
        var w = Open();
        w.Show();
        Dispatcher.UIThread.RunJobs();
        var frame = w.CaptureRenderedFrame() ?? throw new InvalidOperationException("Aucune image rendue.");
        frame.Save(shot, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        Console.WriteLine(shot);
        return 0;
    }
    App.Workshop = Open;
    return AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args);
}

if (args.Length > 0 && args[0] == "--screenshot")
{
    // --scenario id en dernière position : autre scénario que le duel de démonstration.
    int at = Array.IndexOf(args, "--scenario");
    string? scenarioId = at > 0 && at + 1 < args.Length ? args[at + 1] : null;
    if (at > 0) args = args[..at];
    string path = args[1];
    ulong seed = args.Length > 2 ? ulong.Parse(args[2], CultureInfo.InvariantCulture) : 1UL;
    App.Replay = scenarioId is null ? DemoBattle.Record(seed, catalog) : BattleRunner.Play(catalog, catalog.Scenario(scenarioId), seed);
    AppBuilder.Configure<App>().UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
        .SetupWithoutStarting();
    var window = new MainWindow(App.Replay, App.GameMaster || !campGiven, new SideId(App.PlayerSide));
    if (args.Length > 3) window.Impulse = int.Parse(args[3], CultureInfo.InvariantCulture);
    if (args.Length > 4) window.SetView(int.Parse(args[4], CultureInfo.InvariantCulture));
    if (args.Length > 5) window.Select(new ShipId(int.Parse(args[5], CultureInfo.InvariantCulture)));
    window.Show();
    Dispatcher.UIThread.RunJobs();
    var frame = window.CaptureRenderedFrame() ?? throw new InvalidOperationException("Aucune image rendue.");
    frame.Save(path, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    Console.WriteLine($"{path} : impulse {window.Impulse}, issue {App.Replay.Outcome.Reason}");
    return 0;
}

{
    ulong seed = args.Length > 0 ? ulong.Parse(args[0], CultureInfo.InvariantCulture) : 1UL;
    string att = args.Length > 1 ? args[1] : "standard";
    string def = args.Length > 2 ? args[2] : "standard";
    App.Replay = DemoBattle.Record(seed, catalog, attackerDoctrine: att, defenderDoctrine: def);
    return AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args);
}
