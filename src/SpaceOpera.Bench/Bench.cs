namespace SpaceOpera.Bench;

using System.Globalization;
using SpaceOpera.Ai;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>
/// Bancs d'essai (n° 1792) : une scène est un moteur chargé avec un contexte (n° 1789). Le banc charge une situation,
/// y pose le contexte demandé, ouvre la scène seule et affiche ce qui en sort. Avec <c>--save</c>, il applique la
/// sortie et écrit l'état de partie obtenu, au format d'une situation.
/// <code>
/// SpaceOpera.Bench list
/// SpaceOpera.Bench naval    --place système [--move force:système]... [--war nation:nation]... [--engage force:règle]... [--events]
/// SpaceOpera.Bench strategy --system nom[,nom]... [--cycles N] [--order force:système]...
/// SpaceOpera.Bench tournament [--trial equal|half|extra|nine] [--seeds N] [--shifts N]   (situation par défaut : tranche2-synthetics)
/// options communes : [--situation id] [--data dossier] [--save fichier]
/// </code>
/// </summary>
public static class Bench
{
    /// <summary>Les scènes que le banc sait ouvrir, avec ce qu'elles jouent.</summary>
    public static readonly IReadOnlyList<(string Name, string Summary)> Scenes =
    [
        ("naval", "une bataille dans un système, jouée par le moteur naval (n° 1795)"),
        ("strategy", "un ou plusieurs systèmes de cycle, seuls, sur quelques cycles (n° 1818)"),
        ("tournament", "parties automatiques entre Synthétiques, jugées sur les critères du n° 1933"),
    ];

    public static int Run(string[] args, TextWriter output, TextWriter errors)
    {
        string scene = args.Length > 0 ? args[0] : "list";
        try
        {
            switch (scene)
            {
                case "list":
                    foreach (var (name, summary) in Scenes) output.WriteLine($"{name,-10} {summary}");
                    output.WriteLine("atelier    l'atelier des modules est un écran : SpaceOpera.Ui --atelier");
                    return 0;
                case "naval":
                    return Naval(args, output, errors);
                case "strategy":
                    return Strategy(args, output, errors);
                case "tournament":
                    return PlayTournament(args, output, errors);
                default:
                    errors.WriteLine($"scène inconnue : {scene} (voir « list »)");
                    return 1;
            }
        }
        catch (CatalogException e)
        {
            foreach (string error in e.Errors) errors.WriteLine(error);
            return 1;
        }
    }

    /// <summary>
    /// Scène navale seule. Contexte : <c>--move</c> pose une force dans un système sans jouer son trajet (elle vient
    /// d'arriver), <c>--war</c> met deux nations en guerre, <c>--engage</c> fixe la règle d'engagement d'une force. Le banc affiche la demande de bataille, puis l'issue.
    /// </summary>
    private static int Naval(string[] args, TextWriter output, TextWriter errors)
    {
        string data = Option(args, "--data") ?? "data";
        var world = Load(args, data);
        if (Option(args, "--place") is not { } place || world.Systems.All(s => s.Id != place))
        {
            errors.WriteLine("naval : --place doit nommer un système de la situation");
            return 1;
        }
        foreach (string move in Options(args, "--move"))
        {
            string[] parts = move.Split(':');
            if (parts.Length != 2 || world.Forces.All(f => f.Id != parts[0]) || world.Systems.All(s => s.Id != parts[1]))
            {
                errors.WriteLine($"déplacement illisible : {move} (attendu force:système)");
                return 1;
            }
            var force = world.Force(parts[0]);
            force.Route.Clear();
            force.Location = parts[1];
            force.ArrivedAt = world.Cycle;
            foreach (var ship in world.ShipsOf(force)) ship.Location = parts[1];
        }
        foreach (string war in Options(args, "--war"))
        {
            string[] parts = war.Split(':');
            if (parts.Length != 2 || parts[0] == parts[1] || parts.Any(id => world.Nations.All(n => n.Id != id)))
            {
                errors.WriteLine($"guerre illisible : {war} (attendu nation:nation)");
                return 1;
            }
            var relation = world.RelationOf(parts[0], parts[1]);
            if (relation is null) world.Relations.Add(relation = new Relation { A = parts[0], B = parts[1] });
            relation.War = true;
        }

        foreach (string engage in Options(args, "--engage"))
        {
            string[] parts = engage.Split(':');
            if (parts.Length != 2 || world.Forces.All(f => f.Id != parts[0]) || !Enum.TryParse<Engagement>(parts[1], ignoreCase: true, out var rule))
            {
                errors.WriteLine($"règle d'engagement illisible : {engage} (attendu force:never, force:returnFire ou force:free)");
                return 1;
            }
            world.Force(parts[0]).Engagement = rule;
        }

        var engine = new NavalEngine(CatalogLoader.LoadFromDirectory(data));
        var scene = new NavalScene(engine);
        var call = new SceneCall(NavalScene.SceneName, InterruptKind.Contact, world.Cycle, place, []);
        var request = (BattleRequest)scene.Prepare(world, call);

        // Entrée de la boîte noire.
        output.WriteLine($"demande : {place}, cycle {world.Cycle}, graine {request.Seed}, défenseur {Name(world, request.Defender)}");
        foreach (var force in request.Forces)
            output.WriteLine($"  {force.Id,-10} {Name(world, force.Side),-10} {(force.Arrived ? "arrive" : "sur place"),-9} {force.Rule,-10} " +
                string.Join(", ", force.Ships.Select(s => $"{s.Id}:{s.Design} (exp. {s.Crew.Experience})")));
        foreach (var posture in request.Postures)
            output.WriteLine($"  posture {Name(world, posture.SideA)} / {Name(world, posture.SideB)} : {posture.Posture}");
        if (!request.Fights)
        {
            output.WriteLine("issue : pas de bataille, ni nations ennemies ni force en feu libre face à un neutre");
            return 0;
        }

        // Sortie de la boîte noire.
        var (result, replay) = engine.Record(request);
        output.WriteLine($"issue : {result.Reason} en {result.Impulses} impulses, {replay.Journal.Events.Count} événements");
        foreach (var side in result.Sides)
            output.WriteLine($"  {Name(world, side.Side.Value),-10} {side.Role,-9} inflige {side.Inflicted,5}, subit {side.Suffered,5}, plan tactique {side.Tactical}");
        foreach (var ship in result.Ships)
            output.WriteLine($"  vaisseau {ship.ShipId,3} {ship.Report.Status,-9} cases perdues {ship.Report.CellsLost,3}, stocks consommés {ship.Report.StocksUsed,4}, " +
                $"équipage perdu {ship.Report.CrewLost,3}, intensité {ship.Report.Intensity,2}");
        foreach (var incident in result.Incidents)
            output.WriteLine($"  incident : {Name(world, incident.Shooter)} a tiré sur {Name(world, incident.Target)}");
        if (args.Contains("--events")) Count(replay.Journal, 0, output);

        if (Option(args, "--save") is { } path)
        {
            scene.Apply(world, result, new BattleJournal());
            File.WriteAllText(path, SituationLoader.Save(world));
            output.WriteLine($"issue appliquée, état de partie écrit dans {path}");
        }
        return 0;
    }

    /// <summary>
    /// Systèmes de cycle seuls : le banc ne joue que ceux que <c>--system</c> nomme, dans l'ordre de la boucle, et
    /// affiche ce qu'ils ont écrit au journal. Aucune scène n'est appelée.
    /// </summary>
    private static int Strategy(string[] args, TextWriter output, TextWriter errors)
    {
        string data = Option(args, "--data") ?? "data";
        var world = Load(args, data);
        var generation = GenerationLoader.Load(Path.Combine(data, "generation.json"));
        var all = StrategicLoop.Systems(world, BuildingLoader.Load(Path.Combine(data, "buildings.json")),
            MarketRulesLoader.Load(Path.Combine(data, "market.json")), generation);
        var wanted = (Option(args, "--system") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var unknown = wanted.Where(w => all.All(s => !s.Name.Equals(w, StringComparison.OrdinalIgnoreCase))).ToList();
        if (wanted.Length == 0 || unknown.Count > 0)
        {
            errors.WriteLine($"strategy : --system attend un ou plusieurs noms parmi {string.Join(", ", all.Select(s => s.Name))}");
            return 1;
        }
        var systems = all.Where(s => wanted.Contains(s.Name, StringComparer.OrdinalIgnoreCase)).ToList();
        int cycles = int.Parse(Option(args, "--cycles") ?? "10", CultureInfo.InvariantCulture);

        var loop = new Orchestrator(world, systems, SceneRoutes.Empty, []);
        Core.Generation.SystemGenerator.Fill(world, generation, loop.Journal);
        int start = loop.Journal.Events.Count;
        foreach (string order in Options(args, "--order"))
        {
            string[] parts = order.Split(':');
            if (parts.Length != 2 || world.Forces.All(f => f.Id != parts[0]) || world.Systems.All(s => s.Id != parts[1]))
            {
                errors.WriteLine($"ordre illisible : {order} (attendu force:système)");
                return 1;
            }
            StrategicLoop.OrderMove(loop, parts[0], parts[1]);
        }
        long end = world.Cycle + cycles;
        while (world.Cycle < end) loop.Advance(TurnStep.Cycle);

        output.WriteLine($"systèmes joués : {string.Join(", ", systems.Select(s => s.Name))} ; {cycles} cycles, fin au cycle {world.Cycle}");
        Count(loop.Journal, start, output);
        if (Option(args, "--save") is { } path)
        {
            File.WriteAllText(path, SituationLoader.Save(world));
            output.WriteLine($"état de partie écrit dans {path}");
        }
        return 0;
    }

    /// <summary>Nombre d'événements du journal par phase et par type, dans l'ordre alphabétique.</summary>
    private static void Count(BattleJournal journal, int from, TextWriter output)
    {
        var counts = journal.Events.Skip(from)
            .GroupBy(e => e.Phase + " / " + e.Type.Split(':')[0], StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var group in counts) output.WriteLine($"  {group.Key,-34} {group.Count(),6}");
    }

    /// <summary>Parties automatiques (n° 1933) : <c>--trial</c> situation d'essai (moyens égaux par défaut, n° 2007), <c>--seeds</c> graines par couple et par place (20 par défaut, donc 100 parties pour cinq places), <c>--shifts</c> durée (24, n° 1957).</summary>
    private static int PlayTournament(string[] args, TextWriter output, TextWriter errors)
    {
        if (!int.TryParse(Option(args, "--seeds") ?? "20", out int seeds) || seeds < 1
            || !int.TryParse(Option(args, "--shifts") ?? "24", out int shifts) || shifts < 1)
        {
            errors.WriteLine("tournament : --seeds et --shifts attendent un nombre positif");
            return 1;
        }
        string name = Option(args, "--trial") ?? nameof(Trial.Equal);
        if (!Enum.GetNames<Trial>().Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            errors.WriteLine($"tournament : situation d'essai inconnue « {name} » (equal, half, extra ou nine)");
            return 1;
        }
        var trial = Enum.Parse<Trial>(name, ignoreCase: true);
        var tournament = new Tournament(Option(args, "--data") ?? "data", Option(args, "--situation") ?? "tranche2-synthetics");
        Tournament.Print(tournament.Play(seeds, shifts, trial), output, trial);
        return 0;
    }

    private static World Load(string[] args, string data) =>
        SituationLoader.Load(Path.Combine(data, "situations", (Option(args, "--situation") ?? "tranche2") + ".json"));

    private static string Name(World world, int? nation) => nation is { } n && n >= 0 && n < world.Nations.Count ? world.Nations[n].Name : "personne";

    private static string? Option(string[] args, string name) => Options(args, name).LastOrDefault();

    private static IEnumerable<string> Options(string[] args, string name)
    {
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == name) yield return args[i + 1];
    }
}
