// Lanceur en console. Commandes :
//   designs [dossier]          valeurs dérivées des modèles (remplace calc.py)
//   run [graine] [dossier]     un duel de test, empreinte du journal
//   duels [n] [doctrine attaquant] [doctrine défenseur] [dossier]
//                              lot de n duels à graines 1..n : taux de victoire du défenseur (Wilson), issues, durée
using System.Globalization;
using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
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
        Console.WriteLine("design            cells  mass  accel  prod  dem  1flank  crew/cap  hyper  points  upkeep  bays");
        foreach (var d in catalog.Designs.Values)
        {
            var s = DesignStats.Compute(d, catalog);
            Console.WriteLine($"{s.DesignId,-17} {s.Cells,5} {s.Mass,5:0} {s.Acceleration,6:0.00} {s.EnergyProduced,5} {s.EnergyDemand,4} {s.EnergyDemandOneFlank,7} {s.Crew,4}/{s.CommandCapacity,-4} {(s.HyperMaxMass?.ToString("0") ?? "local"),6} {s.Points,7:0} {s.Upkeep,7:0} {s.BaySlots,5}");
        }
        return 0;
    }
    case "run":
    {
        ulong seed = args.Length > 1 ? ulong.Parse(args[1], CultureInfo.InvariantCulture) : 1UL;
        var catalog = CatalogLoader.LoadFromDirectory(args.Length > 2 ? args[2] : "data");
        var (outcome, journal) = DemoBattle.Run(seed, catalog);
        Console.WriteLine($"seed {seed}: {outcome.Reason} after {journal.Events.Count} events, fingerprint {journal.Fingerprint()}");
        foreach (var g in journal.Events.GroupBy(e => e.Type).OrderBy(g => g.Key, StringComparer.Ordinal))
            Console.WriteLine($"  {g.Key,-20} {g.Count()}");
        return 0;
    }
    case "duels":
    {
        int n = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 100;
        string att = args.Length > 2 ? args[2] : "standard";
        string def = args.Length > 3 ? args[3] : "standard";
        var catalog = CatalogLoader.LoadFromDirectory(args.Length > 4 ? args[4] : "data");
        int defenderWins = 0;
        long rounds = 0;
        var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        for (ulong seed = 1; seed <= (ulong)n; seed++)
        {
            var (outcome, journal) = DemoBattle.Run(seed, catalog, attackerDoctrine: att, defenderDoctrine: def);
            if (outcome.Winner == new SideId(1)) defenderWins++;
            rounds += journal.Events.Where(e => e.Type == "BattleEnded").Select(e => (long)e.Round).Single();
            reasons[outcome.Reason] = reasons.GetValueOrDefault(outcome.Reason) + 1;
        }
        var ci = SpaceOpera.Core.Statistics.WinRate.Wilson(defenderWins, n);
        Console.WriteLine($"{n} duels, attaquant {att}, défenseur {def}");
        Console.WriteLine($"défenseur : {defenderWins}/{n} = {100.0 * defenderWins / n:0.0} % [{100 * ci.Low:0.0} ; {100 * ci.High:0.0}]");
        Console.WriteLine($"durée moyenne : {(double)rounds / n:0.0} rounds");
        foreach (var (reason, count) in reasons) Console.WriteLine($"  {reason,-20} {count}");
        return 0;
    }
    default:
        Console.Error.WriteLine($"Commande inconnue : {command}");
        return 1;
}

/// <summary>
/// Duel de démonstration : deux patrouilleurs (camp 0, arrivant) face à deux escorteurs (camp 1, défenseur),
/// une escadre par camp, IA à trois couches des deux côtés. L'arrivant émerge près de l'origine et peut
/// rompre vers son point de sortie (n° 122).
/// </summary>
public static class DemoBattle
{
    public static BattleState Setup(ulong seed, Catalog catalog, int maxRounds = 60,
        string attackerDoctrine = "standard", string defenderDoctrine = "standard")
    {
        var attacker = new SideId(0);
        var defender = new SideId(1);
        var state = new BattleState
        {
            Seed = seed, MaxRounds = maxRounds, Ships = [], Defender = defender,
            ExitPoints = [new Vec2(-50, 0)],
            Emergence = new EmergenceZone(new Vec2(0, 5), 30, attacker, 0),
        };
        int next = 0;
        void Add(string designId, int side, Vec2 position, double heading) =>
            state.Ships.Add(ShipBuilder.Create(catalog, next++, side, side, designId, position, heading));
        Add("patrol.ref2", 0, new Vec2(0, 0), 0);
        Add("patrol.ref2", 0, new Vec2(0, 10), 0);
        Add("escort.ref1", 1, new Vec2(300, 0), Math.PI);
        Add("escort.ref1", 1, new Vec2(300, 10), Math.PI);

        var a = new SquadronState { Id = new SquadronId(0), Side = attacker, Mission = Mission.Engage };
        a.ApplyDoctrine(catalog.Doctrine(attackerDoctrine));
        var d = new SquadronState { Id = new SquadronId(1), Side = defender, Mission = Mission.Defend, Waypoints = [new Vec2(300, 5)] };
        d.ApplyDoctrine(catalog.Doctrine(defenderDoctrine));
        state.Squadrons.AddRange([a, d]);
        return state;
    }

    public static (BattleOutcome Outcome, BattleJournal Journal) Run(ulong seed, Catalog catalog, int maxRounds = 60,
        string attackerDoctrine = "standard", string defenderDoctrine = "standard")
    {
        var state = Setup(seed, catalog, maxRounds, attackerDoctrine, defenderDoctrine);
        var ais = new IBattleAi[] { new SideAi(new SideId(0)), new SideAi(new SideId(1)) };
        var rules = new BattleRules();
        var journal = new BattleJournal();
        BattleOutcome? outcome = null;
        while (outcome is null)
        {
            var commands = ais.SelectMany(ai => ai.Decide(state)).ToList();
            outcome = rules.Step(state, commands, journal);
        }
        return (outcome, journal);
    }
}
