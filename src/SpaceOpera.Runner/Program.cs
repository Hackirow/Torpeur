// Lanceur en console. Commandes :
//   designs [dossier]          valeurs dérivées des modèles (remplace calc.py)
//   weapons [--data dossier]   trois valeurs de dégâts des armes (n° 783), écarts au n° 779
//   profiles                   profils de valeur des classes sur 100 (n° 730), en CSV
//   autonomie                  autonomie des plans : impulses de canon, salves, sorties, steps de générateur
//   scenarios                  liste des scénarios de scenarios.json
//   run [scénario] [graine]    une bataille, empreinte du journal et décompte des événements ; avec --nation,
//                              les évaluations de la couche nation (cause, avantage perçu, plan retenu, rivaux)
//   duels [scénario] [--n N] [--doctrine camp=id]... [--db fichier.sqlite] [--full] [--layouts N] [--spread cases]
//                              lot de N duels à graines 1..N (défaut : seeds du scénario) : taux de victoire
//                              du défenseur avec intervalle de Wilson, issues, durée ; export SQLite avec --db
//                              (battles ; --full ajoute events, snapshots et contacts)
//                              --cycles C (1 à 3), --impulses N : durée de l'engagement (n° 1223)
//                              --nation 0,1 : ces camps jouent avec la couche nation (n° 732), les autres avec
//                              l'IA de référence
//   chronicle [scénario] [graine] [--nation 0,1]
//                              chronique en français des intentions de l'IA (n° 735) : évaluations, plan retenu
//                              et rivaux, étapes, abandons, replis, vaisseaux retirés
//   journal [scénario] [graine] [--camp N] [--mj] [--nation 0,1]
//                              journal d'une bataille : complet (mode MJ, n° 852) par défaut ; avec --camp N sans
//                              --mj, seulement ce que le camp N connaît (vue du joueur)
//   tournament [scénario...] [--n N]
//                              tournoi IA contre IA (n° 751) : IA de référence, couche nation chez chaque camp,
//                              puis chez les deux, sur les mêmes graines ; CSV sur la sortie standard
//   doctrines [scénario...] [--n N] [--doctrines a,b,c]
//                              matrice des doctrines (n° 720, outil du fil TEST) : chaque couple (attaquant,
//                              défenseur) joué sur N graines ; CSV sur la sortie standard
//   situation [id]             carte d'une situation de data/situations (défaut : tranche2), validée au chargement :
//                              constellations, systèmes et propriétaires, tunnels, nations, régions, ligues
//   systems [id]               tire l'étoile et les éléments des systèmes d'une situation (défaut : tranche2) avec sa
//                              graine, et les affiche : rang, zone, type, taille, richesse, gravité, atmosphère,
//                              qualité, soleil, vent et part des biomes (n° 1844 à 1850, 1856)
//   route <de> <vers> [--situation id] [--speed N]
//                              trajet entre deux systèmes : étapes (plongée, saut) et durée en cycles (n° 1830)
//   diplomacy [--situation id]
//                              score de chaque paire de nations, traités en vigueur et traités ouverts (n° 1744)
//   colonise <force> <système> [--situation id]
//                              envoie une force fonder une colonie dans un système sauvage, jusqu'à la province
//                              (n° 1851)
//   market [--situation id] [--shifts N]
//                              production et marché sur N shifts (défaut 4) : prix par planète, échanges, trésors
//                              (n° 1838 à 1840, 1967)
//   economy [--situation id] [--shifts N]
//                              production des édifices sur N shifts (défaut 4) : stocks de chaque planète avant
//                              et après, pénuries et épuisements levés (n° 1528)
// Option commune : --data dossier (défaut : data).
using System.Globalization;
using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

string command = args.Length > 0 ? args[0] : "designs";
switch (command)
{
    case "designs":
    {
        var catalog = CatalogLoader.LoadFromDirectory(args.Length > 1 ? args[1] : "data");
        Console.WriteLine("design            cells  mass  accel  prod  dem  1flank  crew/cap  hyper  points  upkeep  bays  redondance");
        foreach (var d in catalog.Designs.Values)
        {
            var s = DesignStats.Compute(d, catalog);
            Console.WriteLine($"{s.DesignId,-17} {s.Cells,5} {s.Mass,5:0} {s.Acceleration,6:0.00} {s.EnergyProduced,5} {s.EnergyDemand,4} {s.EnergyDemandOneFlank,7} {s.Crew,4}/{s.CommandCapacity,-4} {(s.HyperMaxMass?.ToString("0") ?? "local"),6} {s.Points,7:0} {s.Upkeep,7:0} {s.BaySlots,5}  {(Redundancy.IsMilitary(d.Hull) ? (Redundancy.Shortfalls(d, catalog) is { Count: > 0 } r ? "manque " + string.Join(", ", r) : "ok") : "-")}");
        }
        return 0;
    }
    case "models":
    {
        // Modèles homologués compilés vers le moteur (module-models.json) : ce que la bataille lit de chaque fiche.
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        Console.WriteLine("modèle             famille    empl.  masse  équip.  points  volatil  effet");
        foreach (var c in catalog.ModuleModels.Values)
        {
            var m = c.Component;
            string effect = string.Join(", ", m.Effects.Select(e => e.ToString()));
            if (c.Weapon is { } w) effect += $" ; {w.ShieldDisruption}/{w.Penetration}/{w.HullDestruction} portée {w.Range:0} précision {w.Accuracy:0.00} tirs {w.ShotsPerImpulse} munition {w.AmmoPerShot}";
            if (c.Weapon?.Charge is { } rc) effect += $" ; charge {rc.Transformation}/impulse jusqu'à {rc.Accumulation}";
            Console.WriteLine($"{m.Id,-18} {c.Sheet.Family.Id,-10} {m.Volume,5} {m.Mass,6:0.#} {m.Crew,7} {m.Points,7}  {(m.Volatile ? "oui" : "non"),-7}  {effect}");
        }
        return 0;
    }
    case "weapons":
    {
        // Trois valeurs de dégâts (n° 783) et écarts à l'identité de base des familles (n° 779), pour la revue des modules.
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        Console.WriteLine("arme              famille   bouclier  pénétr.  coque  penchant     portée  tirs  intercepte");
        foreach (var w in catalog.Weapons.Values.OrderBy(x => x.Family).ThenBy(x => x.Id, StringComparer.Ordinal))
            Console.WriteLine($"{w.Id,-17} {w.Family,-9} {w.ShieldDisruption,8} {w.Penetration,8} {w.HullDestruction,6}  {w.Damage.Leaning,-11} {w.Range,7:0} {w.ShotsPerImpulse,5}  {(w.CanIntercept ? "oui" : "non")}");
        var deviations = WeaponIdentity.Deviations(catalog.Weapons.Values);
        Console.WriteLine(deviations.Count == 0 ? "aucun écart au n° 779" : $"{deviations.Count} écarts au n° 779 (permis pour un archétype, n° 782) :");
        foreach (var d in deviations) Console.WriteLine("  " + d);
        return 0;
    }
    case "profiles":
    {
        // Profils de valeur des classes sur 100 (n° 730), lus par l'IA dans le catalogue.
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        Console.WriteLine("design;coque;" + string.Join(";", ClassProfile.AxisNames));
        foreach (var p in ProfileBook.From(catalog).All)
            Console.WriteLine($"{p.DesignId};{p.Hull};{string.Join(";", p.Axes)}");
        return 0;
    }
    case "autonomie":
    {
        // Autonomie des plans de classe (échelle des unités, n° 1198, 1200, 1201 ; rapport TEST n° 11), calculée depuis le catalogue.
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        static string F(double? v) => v is { } x ? x.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "-";
        Console.WriteLine("design;coque;munitions;ordonnance;condensat;impulses de canon;salves par lanceur;sorties complètes;sorties après 60 steps de générateur;steps de générateur");
        foreach (var l in Autonomy.Of(catalog))
            Console.WriteLine($"{l.DesignId};{l.Hull};{l.Ammo};{l.Ordnance};{l.Fuel};{F(l.CannonImpulses)};{F(l.SalvosPerLauncher)};{F(l.FullSorties)};{F(l.NetSorties)};{F(l.GeneratorSteps)}");
        return 0;
    }
    case "scenarios":
    {
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        foreach (var sc in catalog.Scenarios.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            var points = ScenarioBuilder.PointsBySide(catalog, sc);
            Console.WriteLine($"{sc.Id,-26} {sc.Seeds,5} graines  points {string.Join(" / ", points.Select(kv => $"camp {kv.Key} : {kv.Value}"))}");
            Console.WriteLine($"  {sc.Description}");
        }
        return 0;
    }
    case "systems":
    {
        string dataDir = Option(args, "--data") ?? "data";
        var world = SituationLoader.Load(Path.Combine(dataDir, "situations", (Positional(args).FirstOrDefault() ?? "tranche2") + ".json"));
        var rules = GenerationLoader.Load(Path.Combine(dataDir, "generation.json"));
        int drawn = SpaceOpera.Core.Generation.SystemGenerator.Fill(world, rules);
        Console.WriteLine($"{world.Id} : graine {world.Seed}, {drawn} systèmes tirés sur {world.Systems.Count}");
        foreach (var s in world.Systems)
        {
            Console.WriteLine($"{s.Id,-4} {s.Name,-10} étoile {s.Star}{(world.Nations.Any(n => n.Capital == s.Id) ? ", capitale" : "")}");
            foreach (var b in s.Bodies)
            {
                var star = rules.Star(s.Star!.Value);
                Console.WriteLine($"  {b.Id,-6} rang {b.Rank} {b.Zone,-9} {b.Kind,-13} {b.Type,-13} taille {b.Size,2}  richesse {b.Richness,3}  gravité {b.Gravity,3}  {(b.Atmosphere ? "atmosphère" : "sans air  ")}"
                    + $"  qualité {SpaceOpera.Core.Generation.BodyValues.Quality(b, star, rules),3}  soleil {SpaceOpera.Core.Generation.BodyValues.Sun(b, star, rules),3}  vent {SpaceOpera.Core.Generation.BodyValues.Wind(b),3}"
                    + $"  {string.Join(", ", b.Biomes.Select(x => $"{x.Biome} {x.Share}"))}");
            }
        }
        return 0;
    }
    case "situation":
    {
        string id = Positional(args).FirstOrDefault() ?? "tranche2";
        var world = SituationLoader.Load(Path.Combine(Option(args, "--data") ?? "data", "situations", id + ".json"));
        Console.WriteLine($"{world.Id} : cycle {world.Cycle}, graine {world.Seed}");
        foreach (var c in world.Constellations)
        {
            Console.WriteLine($"{c.Name} ({c.Id})");
            foreach (var s in world.SystemsIn(c.Id))
                Console.WriteLine($"  {s.Id,-4} {s.Name,-12} [{s.Hex.Q}, {s.Hex.R}]  {(s.Owner is null ? "sauvage" : world.Nation(s.Owner).Name)}");
            foreach (var t in world.TunnelsFrom(c.Id))
            {
                var here = t.A.Constellation == c.Id ? t.A : t.B;
                Console.WriteLine($"  tunnel [{here.Hex.Q}, {here.Hex.R}] vers {t.OtherEnd(c.Id)!.Value.Constellation}");
            }
        }
        foreach (var n in world.Nations)
            Console.WriteLine($"{n.Name} ({n.Kind}) : capitale {n.Capital}, régions {string.Join(", ", world.Regions.Where(r => r.Nation == n.Id).Select(r => $"{r.Constellation} ({r.Capital})"))}");
        foreach (var l in world.Leagues)
            Console.WriteLine($"{l.Name} : {string.Join(", ", l.Members.Select(m => world.Nation(m).Name))}");
        foreach (var f in world.Forces)
            Console.WriteLine($"{f.Name} ({world.Nation(f.Nation).Name}) : {f.Location ?? $"en route vers {f.Route[^1].Target}"}");
        foreach (var ship in world.Ships)
            Console.WriteLine($"  vaisseau {ship.Id} {ship.Design,-14} {ship.Assignment,-8} expérience {ship.Crew.Experience}, plafond d'entraînement {ship.Crew.TrainingCap}");
        return 0;
    }
    case "economy":
    {
        string data = Option(args, "--data") ?? "data";
        var world = SituationLoader.Load(Path.Combine(data, "situations", (Option(args, "--situation") ?? "tranche2") + ".json"));
        var production = new SpaceOpera.Core.Economy.ProductionSystem(world, BuildingLoader.Load(Path.Combine(data, "buildings.json")));
        int shifts = int.Parse(Option(args, "--shifts") ?? "4", CultureInfo.InvariantCulture);
        var before = world.Planets.ToDictionary(p => p.Id, p => new SortedDictionary<string, long>(p.Stocks, StringComparer.Ordinal));
        var journal = new BattleJournal();
        var raised = new List<SpaceOpera.Core.Strategy.Interrupt>();
        for (int cycle = 0; cycle < shifts * UniversalClock.CyclesPerShift; cycle++) production.RunCycle(cycle, journal, raised.Add);
        foreach (var planet in world.Planets)
        {
            Console.WriteLine($"{planet.Name} ({planet.System}), {shifts} shifts");
            foreach (var (resource, quantity) in planet.Stocks)
                Console.WriteLine($"  {resource,-11} {before[planet.Id].GetValueOrDefault(resource),10} -> {quantity,10}");
        }
        foreach (var i in raised)
            Console.WriteLine($"cycle {i.Cycle} : {i.Kind} ({i.Detail})");
        return 0;
    }
    case "diplomacy":
    {
        var world = SituationLoader.Load(Path.Combine(Option(args, "--data") ?? "data", "situations", (Option(args, "--situation") ?? "tranche2") + ".json"));
        for (int i = 0; i < world.Nations.Count; i++)
            for (int j = i + 1; j < world.Nations.Count; j++)
            {
                var (a, b) = (world.Nations[i], world.Nations[j]);
                var relation = world.RelationOf(a.Id, b.Id);
                var open = Enum.GetValues<SpaceOpera.Core.State.TreatyKind>().Where(k => SpaceOpera.Core.Diplomacy.DiplomacyRules.IsOpen(world, a.Id, b.Id, k));
                Console.WriteLine($"{a.Name,-10} {b.Name,-10} score {SpaceOpera.Core.Diplomacy.DiplomacyRules.Score(world, a.Id, b.Id),3} (départ {SpaceOpera.Core.Diplomacy.DiplomacyRules.BaseScore(a, b)}, mémoire {relation?.Memory.Sum(m => m.Value) ?? 0})"
                    + $"  en vigueur : {(relation is { Treaties.Count: > 0 } ? string.Join(", ", relation.Treaties) : "aucun")}  ouverts : {string.Join(", ", open)}");
            }
        return 0;
    }
    case "market":
    {
        string data = Option(args, "--data") ?? "data";
        var world = SituationLoader.Load(Path.Combine(data, "situations", (Option(args, "--situation") ?? "tranche2") + ".json"));
        var defs = BuildingLoader.Load(Path.Combine(data, "buildings.json"));
        var production = new SpaceOpera.Core.Economy.ProductionSystem(world, defs);
        var market = new SpaceOpera.Core.Economy.MarketSystem(world, defs, MarketRulesLoader.Load(Path.Combine(data, "market.json")));
        int shifts = int.Parse(Option(args, "--shifts") ?? "4", CultureInfo.InvariantCulture);
        var journal = new BattleJournal();
        for (int cycle = 0; cycle < shifts * UniversalClock.CyclesPerShift; cycle++)
        {
            production.RunCycle(cycle, journal, _ => { });
            market.RunCycle(cycle, journal, _ => { });
        }
        foreach (var planet in world.Planets)
        {
            Console.WriteLine($"{planet.Name} ({planet.System}), {planet.Inhabitants} habitants, après {shifts} shifts");
            foreach (var (resource, price) in planet.Prices)
                Console.WriteLine($"  {resource,-11} prix {price,3}  stock {planet.Stock(resource),10}");
        }
        foreach (var e in journal.Events.Where(e => e.Type.StartsWith("TradeShipped:", StringComparison.Ordinal)))
            Console.WriteLine($"cycle {e.Impulse,3} : {e.Type[13..],-10} {world.Planets[e.Source].Id} -> {world.Planets[e.Target].Id}  {e.Values[0],8} unités, prix {e.Values[1]} contre {e.Values[2]}, payé {e.Values[3]}, arrivée au cycle {e.Values[4]}");
        foreach (var n in world.Nations.Where(n => n.Kind == SpaceOpera.Core.State.NationKind.Major))
            Console.WriteLine($"{n.Name} : trésor {n.Money}, export {n.ExportShare} %, import {n.ImportShare} %");
        Console.WriteLine($"cargaisons en route : {world.Shipments.Count}");
        return 0;
    }
    case "colonise":
    {
        var positional = Positional(args);
        if (positional.Count < 2) { Console.Error.WriteLine("usage : colonise <force> <système> [--situation id]"); return 1; }
        var world = SituationLoader.Load(Path.Combine(Option(args, "--data") ?? "data", "situations", (Option(args, "--situation") ?? "tranche2") + ".json"));
        var movement = new SpaceOpera.Core.Movement.MovementSystem(world);
        var colonisation = new SpaceOpera.Core.Colonisation.ColonisationSystem(world);
        var journal = new BattleJournal();
        if (!movement.Order(positional[0], positional[1], journal)) { Console.Error.WriteLine("ordre refusé : force en route ou déjà sur place"); return 1; }
        for (long cycle = 0; cycle < 500 && world.System(positional[1]).IsWild; cycle++)
        {
            movement.RunCycle(cycle, journal, _ => { });
            colonisation.RunCycle(cycle, journal, _ => { });
            world.Cycle = cycle + 1;
        }
        foreach (var e in journal.Events.Where(e => e.Type is "ForceDeparted" or "ForceArrived" or "ColonyFounded" or "ColonySuspended" or "ColonyResumed" or "ColonyAbandoned" or "ProvinceFounded"))
            Console.WriteLine($"cycle {e.Impulse,3} : {e.Type}");
        var site = world.System(positional[1]);
        Console.WriteLine(site.IsWild ? $"{site.Name} est encore sauvage" : $"{site.Name} est une province de {world.Nation(site.Owner!).Name}, région {site.Constellation}");
        return 0;
    }
    case "route":
    {
        var positional = Positional(args);
        if (positional.Count < 2) { Console.Error.WriteLine("usage : route <de> <vers> [--situation id] [--speed N]"); return 1; }
        var world = SituationLoader.Load(Path.Combine(Option(args, "--data") ?? "data", "situations", (Option(args, "--situation") ?? "tranche2") + ".json"));
        int speed = int.Parse(Option(args, "--speed") ?? "1", CultureInfo.InvariantCulture);
        var legs = SpaceOpera.Core.Movement.RoutePlanner.Plan(world, positional[0], positional[1], speed);
        foreach (var leg in legs)
            Console.WriteLine($"{leg.Kind,-13} {leg.Target,-22} {leg.Cycles,3} cycles");
        Console.WriteLine($"total : {legs.Sum(l => l.Cycles)} cycles");
        return 0;
    }
    case "run":
    {
        var positional = Positional(args);
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var scenario = WithDuration(catalog.Scenario(positional.Count > 0 ? positional[0] : DemoBattle.ScenarioId), args);
        ulong seed = positional.Count > 1 ? ulong.Parse(positional[1], CultureInfo.InvariantCulture) : 1UL;
        var doctrines = Doctrines(args);
        var nation = Nation(args, catalog, scenario, doctrines);
        var nations = new List<NationAi>();
        var replay = BattleRunner.Play(ScenarioBuilder.Build(catalog, scenario, seed, doctrines), keepSnapshots: false, aiFor: side =>
        {
            if (nation?.Invoke(side) is NationAi ai) nations.Add(ai);
            return nations.LastOrDefault(n => n.Side == side);
        });
        var journal = replay.Journal;
        Console.WriteLine($"{scenario.Id} seed {seed}: {replay.Outcome.Reason} after {journal.Events.Count} events, fingerprint {journal.Fingerprint()}");
        foreach (var g in journal.Events.GroupBy(e => e.Type).OrderBy(g => g.Key, StringComparer.Ordinal))
            Console.WriteLine($"  {g.Key,-20} {g.Count()}");
        // Évaluations de la couche nation (n° 732, 735) : cause, avantage perçu, plan retenu et ses rivaux.
        foreach (var e in nations.SelectMany(n => n.Evaluations.Select(e => (n.Side, e))).OrderBy(x => x.e.Impulse).ThenBy(x => x.Side.Value))
            Console.WriteLine($"  R{e.e.Impulse,-4} camp {e.Side.Value} escadre {e.e.Squadron.Value} {e.e.Cause,-14} avantage {e.e.Advantage,3} "
                + $"{(e.e.Refused ? "refuse la rencontre" : e.e.Assigned ? "affecte" : "garde  ")} "
                + string.Join(" > ", e.e.Ranked.GroupBy(c => c.PlanId).Select(g => g.First()).Take(3)
                    .Select(c => $"{c.PlanId}/{c.Posture} {c.Score:0.0}")));
        return 0;
    }
    case "events":
    {
        // events scénario graine [type...] : liste les événements d'une bataille, filtrés par type.
        var positional = Positional(args);
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var scenario = catalog.Scenario(positional[0]);
        ulong seed = ulong.Parse(positional[1], CultureInfo.InvariantCulture);
        var types = positional.Skip(2).ToHashSet(StringComparer.Ordinal);
        var replay = BattleRunner.Play(catalog, scenario, seed, Doctrines(args), keepSnapshots: false);
        foreach (var e in replay.Journal.Events.Where(e => types.Count == 0 || types.Contains(e.Type)))
            Console.WriteLine($"R{e.Impulse,-3} #{e.Id.Value,-5} {e.Phase,-9} {e.Type,-18} {e.Source,3} -> {e.Target,3} [{string.Join(" ", e.Values.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)))}]{(e.Cause is { } c ? $" cause #{c.Value}" : "")}");
        return 0;
    }
    case "duels":
    {
        var positional = Positional(args);
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var scenario = WithDuration(catalog.Scenario(positional.Count > 0 ? positional[0] : DemoBattle.ScenarioId), args);
        int n = Option(args, "--n") is { } nText ? int.Parse(nText, CultureInfo.InvariantCulture) : scenario.Seeds;
        var doctrines = Doctrines(args);
        var nation = Nation(args, catalog, scenario, doctrines);
        string? dbPath = Option(args, "--db");
        using var export = dbPath is null ? null : new SpaceOpera.Runner.SqliteExport(dbPath, args.Contains("--full"));
        // Mises en place (fil TEST, P1 validée par JB le 21/12) : --layouts N joue le lot sur N décalages latéraux du camp
        // arrivant (--spread cases, 10 par défaut) et donne la moyenne des taux.
        int layouts = Option(args, "--layouts") is { } lText ? int.Parse(lText, CultureInfo.InvariantCulture) : 1;
        double spread = Option(args, "--spread") is { } sText ? double.Parse(sText, CultureInfo.InvariantCulture) : ScenarioLayouts.DefaultSpread;
        var rates = new List<(double Offset, int Wins, int N)>();
        foreach (double offset in ScenarioLayouts.Offsets(layouts, spread))
        {
            var (w, count) = Batch(ScenarioLayouts.Shifted(catalog, scenario, offset));
            rates.Add((offset, w, count));
        }
        if (layouts > 1 && rates.Any(r => r.N > 0))
        {
            // Taux sur les combats décidés de chaque mise en place (n° 1687 : les points morts n'en font pas partie).
            int total = rates.Sum(r => r.N), totalWins = rates.Sum(r => r.Wins);
            var pooled = SpaceOpera.Core.Statistics.WinRate.Wilson(totalWins, total);
            Console.WriteLine($"moyenne sur {layouts} mises en place (décalages {string.Join(" ; ", rates.Select(r => r.Offset.ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture)))} cases) : "
                + $"{rates.Where(r => r.N > 0).Average(r => 100.0 * r.Wins / r.N):0.0} % [{100 * pooled.Low:0.0} ; {100 * pooled.High:0.0}] ({totalWins}/{total})");
        }
        if (dbPath is not null) Console.WriteLine($"export : {dbPath}");
        return 0;

        (int Wins, int N) Batch(ScenarioDef scenario)
        {
            var focus = new SideId(scenario.Defender ?? 0);
            string batch = $"{scenario.Id} {string.Join(" ", doctrines.Select(kv => $"{kv.Key}={kv.Value}"))}".Trim();
            if (Option(args, "--nation") is { } nationSides) batch += $" nation={nationSides}";
            var sides = scenario.Squadrons.GroupBy(q => q.Side).OrderBy(g => g.Key).ToDictionary(
                g => g.Key.ToString(CultureInfo.InvariantCulture),
                g => new
                {
                    doctrine = doctrines.GetValueOrDefault(g.Key) ?? g.First().Doctrine,
                    ships = g.SelectMany(q => q.Ships).Select(sh => sh.Design).ToList(),
                    points = ScenarioBuilder.PointsBySide(catalog, scenario)[g.Key],
                });
            string sidesJson = System.Text.Json.JsonSerializer.Serialize(sides);

            int wins = 0;
            long impulses = 0;
            var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
            // Plusieurs camps (n° 1832) : issue tactique jugée par chaque camp, comptée par camp et par niveau.
            bool multiSide = scenario.Squadrons.Select(q => q.Side).Distinct().Count() > 2 || scenario.Postures.Count > 0;
            var tactical = new SortedDictionary<(int Side, TacticalResult Result), int>();
            // Pertes en % de la valeur de chaque camp, selon que le camp suivi gagne ou perd : un vaisseau détruit ou en épave
            // compte en entier, un vaisseau endommagé au prorata de ses cases détruites (valeur neutralisée).
            static int LostPoints(ShipState sh) => sh.LostPoints;
            var lossWhenWin = new Dictionary<int, long>();
            var lossWhenLose = new Dictionary<int, long>();
            // Points morts (n° 1687) : le moteur les clôt sans vainqueur (raison « Stalemate »). Ils sortent du taux de victoire,
            // calculé sur les seuls combats décidés, et se comptent à part (objectif : moins de 10 % des combats).
            int phantoms = 0;
            bool full = export is not null && args.Contains("--full");
            // Les duels sont indépendants et déterministes par graine : on les joue en parallèle par paquets,
            // puis on les compte et on les exporte dans l'ordre des graines (engagements de 2 000 à 6 000 impulses, n° 1223).
            // L'export complet garde chaque impulse en mémoire : il reste séquentiel.
            int chunk = full ? 1 : Environment.ProcessorCount * 4;
            for (int first = 1; first <= n; first += chunk)
            {
                int size = Math.Min(chunk, n - first + 1);
                var results = new (BattleState State, BattleReplay Replay, List<BattleState> PerImpulse)[size];
                Parallel.For(0, size, i =>
                {
                    var state = ScenarioBuilder.Build(catalog, scenario, (ulong)(first + i), doctrines);
                    var perImpulse = new List<BattleState>();
                    var replay = BattleRunner.Play(state, keepSnapshots: false,
                        afterImpulse: full ? (st, _) => perImpulse.Add(st.Clone()) : null, aiFor: nation);
                    results[i] = (state, replay, perImpulse);
                });
                for (int i = 0; i < size; i++)
                {
                    var (state, replay, perImpulse) = results[i];
                    // Plusieurs camps : une bataille close sans vainqueur unique (NoEnemyInLine) compte pour le camp suivi
                    // s'il reste en ligne sans aucun ennemi en face, avec ses alliés ou des neutres (lecture de TEST).
                    bool won = replay.Outcome.Winner == focus
                        || (replay.Outcome.Reason == "NoEnemyInLine" && state.Ships.Any(sh => sh.Side == focus && sh.Status == ShipStatus.Active)
                            && !state.Ships.Any(sh => sh.Status == ShipStatus.Active && state.Relations.IsEnemy(focus, sh.Side) && sh.Side != focus));
                    if (won) wins++;
                    bool stalemate = replay.Outcome.Reason == "Stalemate";
                    if (stalemate) phantoms++;
                    foreach (var g in state.Ships.GroupBy(sh => sh.Side.Value))
                    {
                        if (stalemate) break;
                        int total = g.Sum(sh => sh.Points), lost = g.Sum(LostPoints);
                        var bucket = won ? lossWhenWin : lossWhenLose;
                        bucket[g.Key] = bucket.GetValueOrDefault(g.Key) + (total == 0 ? 0 : 100L * lost / total);
                    }
                    impulses += state.Impulse;
                    reasons[replay.Outcome.Reason] = reasons.GetValueOrDefault(replay.Outcome.Reason) + 1;
                    foreach (var r in replay.Outcome.Sides)
                        tactical[(r.Side.Value, r.Tactical)] = tactical.GetValueOrDefault((r.Side.Value, r.Tactical)) + 1;
                    if (export is not null)
                    {
                        long id = export.AddBattle(batch, scenario.Id, (ulong)(first + i), sidesJson, replay.Outcome, state, replay.Journal);
                        foreach (var snapshot in perImpulse) export.AddImpulse(id, snapshot);
                    }
                }
            }
            int decided = n - phantoms;
            Console.WriteLine($"{scenario.Id} : {n} duels ({batch})");
            if (decided == 0)
                // Tous au point mort (par exemple deux camps silencieux, n° 752) : aucun taux de victoire à calculer.
                Console.WriteLine($"camp {focus.Value}{(scenario.Defender is null ? "" : " (défenseur)")} : aucun combat décidé");
            else
            {
                var ci = SpaceOpera.Core.Statistics.WinRate.Wilson(wins, decided);
                Console.WriteLine($"camp {focus.Value}{(scenario.Defender is null ? "" : " (défenseur)")} : {wins}/{decided} combats décidés = {100.0 * wins / decided:0.0} % [{100 * ci.Low:0.0} ; {100 * ci.High:0.0}]");
            }
            Console.WriteLine($"points morts (plus un coup depuis plus d'un step à la limite, n° 1687) : {phantoms}/{n} = {100.0 * phantoms / n:0.0} %{(100 * phantoms >= 10 * n ? " (au-dessus de l'objectif de 10 %)" : "")}");
            Console.WriteLine($"durée moyenne : {(double)impulses / n:0.0} impulses ({(double)impulses / n / UniversalClock.ImpulsesPerStep:0.0} steps sur {(double)scenario.MaxImpulses / UniversalClock.ImpulsesPerStep:0.#})");
            foreach (var (reason, count) in reasons) Console.WriteLine($"  {reason,-20} {count}");
            if (multiSide)
                foreach (var side in tactical.Keys.Select(k => k.Side).Distinct())
                    Console.WriteLine($"camp {side}, issue tactique (n° 1832) : majeure {tactical.GetValueOrDefault((side, TacticalResult.Major))}, "
                        + $"mineure {tactical.GetValueOrDefault((side, TacticalResult.Minor))}, aucune {tactical.GetValueOrDefault((side, TacticalResult.None))}");
            string Losses(Dictionary<int, long> bucket, int battles) => battles == 0 ? "-" :
                string.Join(", ", bucket.OrderBy(kv => kv.Key).Select(kv => $"camp {kv.Key} {(double)kv.Value / battles:0} %"));
            Console.WriteLine($"pertes en valeur quand le camp {focus.Value} gagne : {Losses(lossWhenWin, wins)} ; quand il perd : {Losses(lossWhenLose, decided - wins)}");
            return (wins, decided);
        }
    }
    case "chronicle":
    {
        // chronicle scénario [graine] [--nation 0,1] : chronique en français des intentions de l'IA (n° 735, 739).
        var positional = Positional(args);
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var scenario = WithDuration(catalog.Scenario(positional.Count > 0 ? positional[0] : DemoBattle.ScenarioId), args);
        ulong seed = positional.Count > 1 ? ulong.Parse(positional[1], CultureInfo.InvariantCulture) : 1UL;
        var doctrines = Doctrines(args);
        var nation = Nation(args, catalog, scenario, doctrines);
        var nations = new SortedDictionary<int, NationAi>();
        var replay = BattleRunner.Play(ScenarioBuilder.Build(catalog, scenario, seed, doctrines), keepSnapshots: false, aiFor: side =>
        {
            if (nation?.Invoke(side) is NationAi ai) nations[side.Value] = ai;
            return nations.GetValueOrDefault(side.Value);
        });
        Console.WriteLine($"{scenario.Id}, graine {seed} : {scenario.Description}");
        foreach (string line in Chronicle.Tell(replay.Journal, nations.Values, replay.Outcome)) Console.WriteLine(line);
        return 0;
    }
    case "journal":
    {
        // journal scénario [graine] [--camp N] [--mj] [--nation 0,1] : le journal d'une bataille, impulse par impulse. Outil
        // de mise au point : complet et non biaisé par défaut (mode MJ, n° 852) ; avec --camp N sans --mj, seulement ce
        // que le camp N connaît, comme le voit le joueur.
        var (gameMaster, rest) = GameMasterMode.Parse(args, Environment.GetEnvironmentVariable(GameMasterMode.EnvironmentVariable));
        var positional = Positional(rest);
        var catalog = CatalogLoader.LoadFromDirectory(Option(rest, "--data") ?? "data");
        var scenario = WithDuration(catalog.Scenario(positional.Count > 0 ? positional[0] : DemoBattle.ScenarioId), rest);
        ulong seed = positional.Count > 1 ? ulong.Parse(positional[1], CultureInfo.InvariantCulture) : 1UL;
        string? camp = Option(rest, "--camp");
        var side = new SideId(camp is null ? 0 : int.Parse(camp, CultureInfo.InvariantCulture));
        bool full = gameMaster || camp is null;
        var doctrines = Doctrines(rest);
        var nation = Nation(rest, catalog, scenario, doctrines);
        var disclosure = new Disclosure();
        var replay = BattleRunner.Play(ScenarioBuilder.Build(catalog, scenario, seed, doctrines), keepSnapshots: false,
            afterImpulse: (state, _) => disclosure.Observe(state), aiFor: side => nation?.Invoke(side));
        Console.WriteLine($"{scenario.Id}, graine {seed}, {(full ? "journal complet (mode MJ)" : $"journal du camp {side.Value}")}");
        foreach (var e in disclosure.Visible(replay.Journal.Events, side, full))
            Console.WriteLine(JournalLine(e));
        Console.WriteLine($"fin : {replay.Outcome.Reason}");
        return 0;
    }
    case "tournament":
    {
        // Tournoi IA contre IA (n° 751) : chaque scénario est joué sur les mêmes graines par l'IA de référence, puis
        // avec la couche nation chez chaque camp, puis chez les deux. Une ligne CSV par scénario et par configuration :
        // victoires du camp suivi (le défenseur, sinon le camp 0) et pertes moyennes en valeur de chaque camp.
        var positional = Positional(args);
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var ids = positional.Count > 0 ? positional : [.. catalog.Scenarios.Keys.OrderBy(x => x, StringComparer.Ordinal)];
        var doctrines = Doctrines(args);
        var book = ProfileBook.From(catalog);
        // Taux sur les combats décidés ; les points morts (n° 1687) sont comptés à part, en dernière colonne.
        Console.WriteLine("scenario,nation,n,side,wins,win_pct,win_low,win_high,loss_pct_0,loss_pct_1,mean_impulses,stalemate_pct");
        foreach (string id in ids)
        {
            var scenario = WithDuration(catalog.Scenario(id), args);
            int n = Option(args, "--n") is { } nText ? int.Parse(nText, CultureInfo.InvariantCulture) : scenario.Seeds;
            var sideIds = scenario.Squadrons.Select(q => q.Side).Distinct().OrderBy(x => x).ToList();
            var focus = new SideId(scenario.Defender ?? sideIds[0]);
            var configs = new List<int[]> { Array.Empty<int>() };
            configs.AddRange(sideIds.Select(x => new[] { x }));
            if (sideIds.Count > 1) configs.Add([.. sideIds]);
            foreach (int[] config in configs)
            {
                var results = new (bool Won, bool Stalemate, int Impulses, double Loss0, double Loss1)[n];
                Parallel.For(0, n, i =>
                {
                    var state = ScenarioBuilder.Build(catalog, scenario, (ulong)(i + 1), doctrines);
                    var replay = BattleRunner.Play(state, keepSnapshots: false, aiFor: side => !config.Contains(side.Value) ? null
                        : new NationAi(side, book, catalog.Plans, OpponentProfile.From(catalog.Doctrine(
                            doctrines.GetValueOrDefault(side.Value) ?? scenario.Squadrons.First(q => q.Side == side.Value).Doctrine))));
                    double Loss(int side)
                    {
                        var ships = state.Ships.Where(sh => sh.Side.Value == side).ToList();
                        int total = ships.Sum(sh => sh.Points);
                        return total == 0 ? 0 : 100.0 * ships.Sum(sh => sh.LostPoints) / total;
                    }
                    results[i] = (replay.Outcome.Winner == focus, replay.Outcome.Reason == "Stalemate", state.Impulse, Loss(sideIds[0]), Loss(sideIds[^1]));
                });
                int wins = results.Count(r => r.Won), decided = results.Count(r => !r.Stalemate);
                var ci = SpaceOpera.Core.Statistics.WinRate.Wilson(wins, Math.Max(decided, 1));
                Console.WriteLine(string.Join(",", id, config.Length == 0 ? "reference" : string.Join("+", config), n, focus.Value, wins,
                    (decided == 0 ? 0 : 100.0 * wins / decided).ToString("0.0", CultureInfo.InvariantCulture),
                    (100 * ci.Low).ToString("0.0", CultureInfo.InvariantCulture), (100 * ci.High).ToString("0.0", CultureInfo.InvariantCulture),
                    results.Average(r => r.Loss0).ToString("0.0", CultureInfo.InvariantCulture),
                    results.Average(r => r.Loss1).ToString("0.0", CultureInfo.InvariantCulture),
                    results.Average(r => r.Impulses).ToString("0.0", CultureInfo.InvariantCulture),
                    (100.0 * (n - decided) / n).ToString("0.0", CultureInfo.InvariantCulture)));
            }
        }
        return 0;
    }
    case "doctrines":
    {
        // Matrice des doctrines (n° 720, besoin du fil TEST) : pour chaque scénario à défenseur et chaque couple
        // (doctrine de l'attaquant, doctrine du défenseur), victoires du défenseur, pertes en valeur de chaque camp
        // (en moyenne, puis selon l'issue) et part de la valeur qui s'échappe. Une ligne CSV par couple.
        var positional = Positional(args);
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var ids = positional.Count > 0 ? positional
            : catalog.Scenarios.Values.Where(sc => sc.Defender is not null).Select(sc => sc.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var names = Option(args, "--doctrines")?.Split(',') ?? [.. catalog.Doctrines.Keys.OrderBy(x => x, StringComparer.Ordinal)];
        Console.WriteLine("scenario,attacker,defender,n,defender_wins,defender_pct,att_lost_pct,def_lost_pct,"
            + "def_win_att_lost,def_win_def_lost,def_lose_att_lost,def_lose_def_lost,att_escaped_pct,def_escaped_pct,stalemate_pct");
        foreach (var id in ids)
        {
            var scenario = WithDuration(catalog.Scenario(id), args);
            if (scenario.Defender is not { } defender) continue;
            int n = Option(args, "--n") is { } nText ? int.Parse(nText, CultureInfo.InvariantCulture) : scenario.Seeds;
            var attackers = scenario.Squadrons.Select(q => q.Side).Where(sd => sd != defender).Distinct().ToList();
            foreach (var att in names)
                foreach (var def in names)
                {
                    var doctrines = attackers.ToDictionary(sd => sd, _ => att);
                    doctrines[defender] = def;
                    var rows = new (bool Won, bool Stalemate, int AttLost, int DefLost, int AttEsc, int DefEsc)[n];
                    Parallel.For(0, n, i =>
                    {
                        var state = ScenarioBuilder.Build(catalog, scenario, (ulong)(i + 1), doctrines);
                        var replay = BattleRunner.Play(state, keepSnapshots: false);
                        int Pct(bool defenderSide, Func<ShipState, int> value)
                        {
                            var ships = state.Ships.Where(sh => (sh.Side.Value == defender) == defenderSide).ToList();
                            int total = ships.Sum(sh => sh.Points);
                            return total == 0 ? 0 : 100 * ships.Sum(value) / total;
                        }
                        static int Escaped(ShipState sh) => sh.Status == ShipStatus.Escaped ? sh.Points : 0;
                        rows[i] = (replay.Outcome.Winner?.Value == defender, replay.Outcome.Reason == "Stalemate",
                            Pct(false, sh => sh.LostPoints), Pct(true, sh => sh.LostPoints), Pct(false, Escaped), Pct(true, Escaped));
                    });
                    // Points morts (n° 1687) : ni victoire ni défaite, hors du taux, comptés en dernière colonne.
                    var won = rows.Where(r => r.Won).ToList();
                    var lost = rows.Where(r => !r.Won && !r.Stalemate).ToList();
                    int decided = won.Count + lost.Count;
                    static string Avg(IEnumerable<int> values) => values.Any() ? values.Average().ToString("0.0", CultureInfo.InvariantCulture) : "";
                    Console.WriteLine(string.Join(",", scenario.Id, att, def, n.ToString(CultureInfo.InvariantCulture),
                        won.Count.ToString(CultureInfo.InvariantCulture), (decided == 0 ? 0 : 100.0 * won.Count / decided).ToString("0.0", CultureInfo.InvariantCulture),
                        Avg(rows.Select(r => r.AttLost)), Avg(rows.Select(r => r.DefLost)),
                        Avg(won.Select(r => r.AttLost)), Avg(won.Select(r => r.DefLost)),
                        Avg(lost.Select(r => r.AttLost)), Avg(lost.Select(r => r.DefLost)),
                        Avg(rows.Select(r => r.AttEsc)), Avg(rows.Select(r => r.DefEsc)),
                        (100.0 * (n - decided) / n).ToString("0.0", CultureInfo.InvariantCulture)));
                }
        }
        return 0;
    }
    case "figures":
    {
        // Banc des figures (n° 1654-1656, besoin du fil TEST) : pour chaque échelle, figure et couple de tempéraments
        // (n° 1649), victoires du camp 0 moyennées sur les mises en place (n° 1497), pertes et fuites en valeur de chaque
        // camp, et part gardée de l'escadre 0 (critère de l'escorte : le convoi). Critère du raid : pertes du camp 1.
        // Les scénarios de rôle sont joués à l'échelle de l'escadre. Une ligne CSV par cas.
        var catalog = CatalogLoader.LoadFromDirectory(Option(args, "--data") ?? "data");
        var scales = (Option(args, "--scales") ?? "escadre,groupe,force").Split(',')
            .Select(x => Enum.Parse<BenchScale>(x, ignoreCase: true)).ToList();
        var tags = Option(args, "--figures")?.Split(',') ?? [.. FigureBench.Figures.Select(f => f.Tag)];
        bool roles = !args.Contains("--no-roles");
        int? nOption = Option(args, "--n") is { } nText ? int.Parse(nText, CultureInfo.InvariantCulture) : null;
        int layouts = Option(args, "--layouts") is { } lText ? int.Parse(lText, CultureInfo.InvariantCulture) : 3;
        double spread = Option(args, "--spread") is { } sText ? double.Parse(sText, CultureInfo.InvariantCulture) : ScenarioLayouts.DefaultSpread;
        var cases = new List<(string Scale, string Figure, ScenarioDef Scenario)>();
        foreach (var scale in scales)
            foreach (var tag in tags)
            {
                var figure = FigureBench.Figures.FirstOrDefault(f => f.Tag == tag);
                if (figure.Scenario is null) throw new ArgumentException($"figure inconnue : {tag}");
                cases.Add((scale.ToString().ToLowerInvariant(), tag, FigureBench.Scaled(WithDuration(catalog.Scenario(figure.Scenario), args), scale)));
            }
        if (!args.Contains("--no-measures"))
            foreach (var (scale, tag, id) in FigureBench.Measures)
                cases.Add((scale, tag, WithDuration(catalog.Scenario(id), args)));
        if (roles)
            foreach (var role in FigureBench.Roles)
                cases.Add(("escadre", role, WithDuration(catalog.Scenario(role), args)));
        Console.WriteLine("scale,figure,temp0,temp1,n,side0_wins,side0_pct,side0_lost_pct,side1_lost_pct,side0_escaped_pct,side1_escaped_pct,lead_kept_pct,stalemate_pct");
        foreach (var (scaleName, figureName, baseScenario) in cases)
            foreach (var (t0, t1) in FigureBench.TemperamentPairs)
            {
                var tempered = FigureBench.WithTemperaments(baseScenario, t0, t1);
                int n = nOption ?? tempered.Seeds;
                var rows = new List<(bool Won, bool Stalemate, int Lost0, int Lost1, int Esc0, int Esc1, int Kept)>();
                foreach (double offset in ScenarioLayouts.Offsets(layouts, spread))
                {
                    var scenario = ScenarioLayouts.Shifted(catalog, tempered, offset);
                    var batch = new (bool, bool, int, int, int, int, int)[n];
                    Parallel.For(0, n, i =>
                    {
                        var state = ScenarioBuilder.Build(catalog, scenario, (ulong)(i + 1));
                        var replay = BattleRunner.Play(state, keepSnapshots: false);
                        int Pct(int side, Func<ShipState, int> value)
                        {
                            var ships = state.Ships.Where(sh => sh.Side.Value == side).ToList();
                            int total = ships.Sum(sh => sh.Points);
                            return total == 0 ? 0 : 100 * ships.Sum(value) / total;
                        }
                        static int Escaped(ShipState sh) => sh.Status == ShipStatus.Escaped ? sh.Points : 0;
                        batch[i] = (replay.Outcome.Winner?.Value == 0, replay.Outcome.Reason == "Stalemate", Pct(0, sh => sh.LostPoints), Pct(1, sh => sh.LostPoints), Pct(0, Escaped), Pct(1, Escaped), Kept());
                        // Escadre de tête du camp 0 (le convoi de l'escorte) : part de sa valeur qui n'est pas perdue.
                        int Kept()
                        {
                            var lead = state.Ships.Where(sh => sh.Squadron.Value == 0).ToList();
                            int total = lead.Sum(sh => sh.Points);
                            return total == 0 ? 0 : 100 * (total - lead.Sum(sh => sh.LostPoints)) / total;
                        }
                    });
                    rows.AddRange(batch);
                }
                static string Avg(IEnumerable<int> values) => values.Any() ? values.Average().ToString("0.0", CultureInfo.InvariantCulture) : "";
                // Taux du camp 0 sur les combats décidés ; points morts (n° 1687) en dernière colonne.
                int wins = rows.Count(r => r.Won), decided = rows.Count(r => !r.Stalemate);
                Console.WriteLine(string.Join(",", scaleName, figureName, t0, t1, rows.Count.ToString(CultureInfo.InvariantCulture),
                    wins.ToString(CultureInfo.InvariantCulture), (decided == 0 ? 0 : 100.0 * wins / decided).ToString("0.0", CultureInfo.InvariantCulture),
                    Avg(rows.Select(r => r.Lost0)), Avg(rows.Select(r => r.Lost1)), Avg(rows.Select(r => r.Esc0)), Avg(rows.Select(r => r.Esc1)), Avg(rows.Select(r => r.Kept)),
                    (100.0 * (rows.Count - decided) / rows.Count).ToString("0.0", CultureInfo.InvariantCulture)));
            }
        return 0;
    }
    default:
        Console.Error.WriteLine($"Commande inconnue : {command}");
        return 1;
}

/// <summary>Durée de l'engagement prise sur la ligne de commande (n° 1223), validée comme le scénario.</summary>
static ScenarioDef WithDuration(ScenarioDef scenario, string[] args)
{
    static int? Int(string? text) => text is null ? null : int.Parse(text, CultureInfo.InvariantCulture);
    var result = scenario with
    {
        DurationCycles = Int(Option(args, "--cycles")) ?? scenario.DurationCycles,
        ImpulseLimit = Int(Option(args, "--impulses")) ?? scenario.ImpulseLimit,
    };
    if (result.DurationCycles is < ScenarioDef.MinDurationCycles or > ScenarioDef.MaxDurationCycles)
        throw new ArgumentException($"durée invalide : {result.DurationCycles} cycles (1 à 3)");
    return result;
}

static string? Option(string[] args, string name)
{
    int i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

/// <summary>Ligne de journal : impulse, numéro, phase, type, source → cible, valeurs, cause.</summary>
static string JournalLine(SpaceOpera.Core.Journal.BattleEvent e)
{
    string values = string.Join(" ", e.Values.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)));
    string target = e.Target >= 0 ? $" → {e.Target}" : "";
    string cause = e.Cause is { } c ? $" (cause #{c.Value})" : "";
    return $"R{e.Impulse,-5} #{e.Id.Value,-6} {e.Phase,-9} {e.Type,-18} {e.Source}{target} {values}{cause}";
}

/// <summary>Arguments hors options, après la commande.</summary>
static List<string> Positional(string[] args)
{
    string[] withValue = ["--scales", "--figures", "--data", "--n", "--doctrine", "--doctrines", "--db", "--cycles", "--impulses", "--nation", "--camp", "--layouts", "--spread"];
    var result = new List<string>();
    for (int i = 1; i < args.Length; i++)
    {
        if (withValue.Contains(args[i])) { i++; continue; }
        if (args[i].StartsWith("--", StringComparison.Ordinal)) continue;
        result.Add(args[i]);
    }
    return result;
}

/// <summary>--doctrine camp=id, répétable : remplace la doctrine de toutes les escadres du camp.</summary>
// Camps joués par la couche nation (--nation 0,1) : le profil d'adversaire vient de la doctrine du camp.
static Func<SideId, IBattleAi?>? Nation(string[] args, Catalog catalog, ScenarioDef scenario, Dictionary<int, string> doctrines)
{
    if (Option(args, "--nation") is not { } text) return null;
    var sides = text.Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToHashSet();
    var book = ProfileBook.From(catalog);
    return side => !sides.Contains(side.Value) ? null : new NationAi(side, book, catalog.Plans, OpponentProfile.From(catalog.Doctrine(
        doctrines.GetValueOrDefault(side.Value) ?? scenario.Squadrons.First(q => q.Side == side.Value).Doctrine)));
}

static Dictionary<int, string> Doctrines(string[] args)
{
    var result = new Dictionary<int, string>();
    for (int i = 1; i + 1 < args.Length; i++)
        if (args[i] == "--doctrine" && args[i + 1].Split('=') is [var side, var id])
            result[int.Parse(side, CultureInfo.InvariantCulture)] = id;
    return result;
}

