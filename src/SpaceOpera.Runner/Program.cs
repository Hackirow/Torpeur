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

