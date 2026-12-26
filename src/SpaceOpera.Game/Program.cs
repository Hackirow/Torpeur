// SpaceOpera.Game : application centrale (n° 1792). Elle charge une situation et joue la boucle stratégique
// complète, tous les systèmes de cycle dans l'ordre du n° 1818, sur un nombre de shifts donné.
//
//   SpaceOpera.Game [--situation id] [--data dossier] [--shifts N] [--war nation:nation]... [--engage force:règle]... [--order force:système]...
//                   [--exercises nation]... [--synthetic nation:tempérament]... [--reports nation] [--save fichier]
//
//   --situation   situation de data/situations (défaut : tranche2)
//   --shifts      durée jouée, en shifts de 10 cycles (défaut : 4, une phase)
//   --war         met deux nations en guerre avant le premier cycle, pour l'essai (la déclaration de guerre n'est pas codée) ; l'option se répète
//   --synthetic   confie une nation à un Synthétique : prudent, balanced ou aggressive (n° 1926) ; l'option se répète
//   --engage      règle d'engagement d'une force envers les neutres : never, returnFire ou free (n° 1930) ; l'option se répète
//   --exercises   la nation paie des exercices en condensat à ses équipages à quai (n° 1938) ; l'option se répète
//   --order       ordre de mouvement donné avant le premier cycle ; l'option se répète
//   --reports     affiche les rapports du dernier shift reçus par cette nation (n° 1869)
//   --save        écrit l'état de partie final, au format d'une situation (n° 1789)
//
// Les scènes suivent data/scenes.json : un contact appelle la scène navale, qui livre bataille entre nations en guerre.
// Une nation confiée à un Synthétique décide au départ, à chaque shift et sur interruption (n° 1926). Les autres
// suivent les ordres donnés au départ : une interruption est affichée, puis la boucle reprend.

using System.Globalization;
using SpaceOpera.Ai;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Diplomacy;
using SpaceOpera.Core.Generation;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

string data = Option(args, "--data") ?? "data";
string situation = Option(args, "--situation") ?? "tranche2";
int shifts = int.Parse(Option(args, "--shifts") ?? "4", CultureInfo.InvariantCulture);

World world;
Orchestrator loop;
Synthetics synthetics;
try
{
    world = SituationLoader.Load(Path.Combine(data, "situations", situation + ".json"));
    var generation = GenerationLoader.Load(Path.Combine(data, "generation.json"));
    var catalog = CatalogLoader.LoadFromDirectory(data);
    synthetics = new Synthetics(catalog);
    var naval = new NavalScene(new NavalEngine(catalog));
    loop = StrategicLoop.Create(world, BuildingLoader.Load(Path.Combine(data, "buildings.json")),
        MarketRulesLoader.Load(Path.Combine(data, "market.json")), generation: generation,
        routes: SceneRoutesLoader.Load(Path.Combine(data, "scenes.json")), scenes: [naval]);
    // Les systèmes que la situation n'écrit pas sont tirés au départ, avec la graine de la partie (n° 183, 1844).
    SystemGenerator.Fill(world, generation, loop.Journal);
}
catch (CatalogException e)
{
    foreach (string error in e.Errors) Console.Error.WriteLine(error);
    return 1;
}

Console.WriteLine($"{world.Id} : départ au cycle {world.Cycle}, {shifts} shifts à jouer");
foreach (string war in Options(args, "--war"))
{
    string[] parts = war.Split(':');
    if (parts.Length != 2 || parts[0] == parts[1] || parts.Any(id => world.Nations.All(n => n.Id != id)))
    {
        Console.Error.WriteLine($"guerre illisible : {war} (attendu nation:nation)");
        return 1;
    }
    var relation = world.RelationOf(parts[0], parts[1]);
    if (relation is null) world.Relations.Add(relation = new Relation { A = parts[0], B = parts[1] });
    relation.War = true;
    Console.WriteLine($"guerre : {parts[0]} contre {parts[1]}");
}
foreach (string synthetic in Options(args, "--synthetic"))
{
    string[] parts = synthetic.Split(':');
    if (parts.Length != 2 || world.Nations.All(n => n.Id != parts[0])
        || !Enum.TryParse<NationTemper>(parts[1], ignoreCase: true, out var temper))
    {
        Console.Error.WriteLine($"Synthétique illisible : {synthetic} (attendu nation:prudent, balanced ou aggressive)");
        return 1;
    }
    world.Nation(parts[0]).Temper = temper;
    Console.WriteLine($"Synthétique : {parts[0]}, {temper}");
}
foreach (string nation in Options(args, "--exercises"))
{
    if (world.Nations.All(n => n.Id != nation))
    {
        Console.Error.WriteLine($"nation inconnue : {nation}");
        return 1;
    }
    StrategicLoop.OrderExercises(loop, nation, true);
    Console.WriteLine($"exercices : {nation}");
}
foreach (string engage in Options(args, "--engage"))
{
    string[] parts = engage.Split(':');
    if (parts.Length != 2 || world.Forces.All(f => f.Id != parts[0]) || !Enum.TryParse<Engagement>(parts[1], ignoreCase: true, out var rule))
    {
        Console.Error.WriteLine($"règle d'engagement illisible : {engage} (attendu force:never, force:returnFire ou force:free)");
        return 1;
    }
    StrategicLoop.OrderEngagement(loop, parts[0], rule);
    Console.WriteLine($"engagement : {parts[0]} en {rule}");
}
foreach (string order in Options(args, "--order"))
{
    string[] parts = order.Split(':');
    if (parts.Length != 2 || world.Forces.All(f => f.Id != parts[0]) || world.Systems.All(s => s.Id != parts[1]))
    {
        Console.Error.WriteLine($"ordre illisible : {order} (attendu force:système)");
        return 1;
    }
    bool accepted = StrategicLoop.OrderMove(loop, parts[0], parts[1]);
    Console.WriteLine($"ordre : {parts[0]} vers {parts[1]}, {(accepted ? "accepté" : "refusé")}");
}

long end = world.Cycle + (long)shifts * UniversalClock.CyclesPerShift;
foreach (var interrupt in synthetics.Play(loop, end))
    Console.WriteLine($"cycle {interrupt.Cycle,3} : {interrupt.Kind,-16} {interrupt.Detail}{(interrupt.Place is null ? "" : " (" + interrupt.Place + ")")}");

foreach (var e in loop.Journal.Events.Where(e => e.Phase == Synthetics.Phase))
    Console.WriteLine($"cycle {e.Impulse,3} : {world.Nations[e.Source].Name,-9} {e.Type,-26} {world.Systems[e.Target].Id}  {string.Join(" ", e.Values)}");
foreach (var e in loop.Journal.Events.Where(e => e.Phase == NavalScene.Phase))
    Console.WriteLine($"cycle {e.Impulse,3} : {e.Type,-22} {e.Source} / {e.Target}  {string.Join(" ", e.Values)}");
Console.WriteLine($"fin au cycle {world.Cycle}, {loop.Journal.Events.Count} événements au journal");
foreach (var nation in world.Nations)
    Console.WriteLine($"{nation.Name,-10} provinces {world.ProvincesOf(nation.Id).Count()}, trésor {nation.Money}, export {nation.ExportShare} %, import {nation.ImportShare} %");
foreach (var league in world.Leagues)
    Console.WriteLine($"{league.Name} : caisse {league.Treasury}");
for (int i = 0; i < world.Nations.Count; i++)
    for (int j = i + 1; j < world.Nations.Count; j++)
        if (world.RelationOf(world.Nations[i].Id, world.Nations[j].Id) is { } relation)
            Console.WriteLine($"relation {relation.A}/{relation.B} : score {DiplomacyRules.Score(world, relation.A, relation.B)}, traités {string.Join(", ", relation.Treaties)}{(relation.War ? ", en guerre" : "")}");
foreach (var force in world.Forces)
    Console.WriteLine($"{force.Name,-10} {force.Location ?? "en route vers " + force.Route[^1].Target}, expérience {string.Join(", ", world.ShipsOf(force).Select(s => s.Crew.Experience))}");
foreach (var planet in world.Planets)
    Console.WriteLine($"{planet.Name,-14} repas {planet.Stock("meal")} (prix {planet.Prices.GetValueOrDefault("meal")}), biens {planet.Stock("goods")} (prix {planet.Prices.GetValueOrDefault("goods")})");
Console.WriteLine($"colonies en cours {world.Colonies.Count}, cargaisons en route {world.Shipments.Count}");
// Rapports du dernier shift (n° 1869), pour la nation demandée par --reports.
if (Option(args, "--reports") is { } reader)
    foreach (var report in world.Reports.Where(r => r.Nation == reader))
    {
        Console.WriteLine($"rapport {report.Domain} de {report.Source} : faits depuis le cycle {report.Facts}, rédigé au cycle {report.Written}, reçu au cycle {report.Received}");
        foreach (var (key, value) in report.Lines) Console.WriteLine($"  {key,-22} {value,10}");
    }

if (Option(args, "--save") is { } path)
{
    File.WriteAllText(path, SituationLoader.Save(world));
    Console.WriteLine($"état de partie écrit dans {path}");
}
return 0;

static string? Option(string[] args, string name) => Options(args, name).LastOrDefault();

static IEnumerable<string> Options(string[] args, string name)
{
    for (int i = 0; i + 1 < args.Length; i++)
        if (args[i] == name) yield return args[i + 1];
}
