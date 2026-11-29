// Lanceur en console. Commandes :
//   designs [dossier]          valeurs dérivées des modèles (remplace calc.py)
//   run [graine] [dossier]     un duel de test, empreinte du journal
using System.Globalization;
using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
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
        return 0;
    }
    default:
        Console.Error.WriteLine($"Commande inconnue : {command}");
        return 1;
}

/// <summary>Duel de démonstration : deux patrouilleurs face à deux escorteurs, sans tirs pour l'instant.</summary>
public static class DemoBattle
{
    public static (BattleOutcome Outcome, BattleJournal Journal) Run(ulong seed, Catalog catalog, int maxRounds = 60)
    {
        var state = new BattleState { Seed = seed, MaxRounds = maxRounds, Ships = [] };
        int next = 0;
        void Add(string designId, int side, Vec2 position, double heading)
        {
            var design = catalog.Designs[designId];
            var stats = DesignStats.Compute(design, catalog);
            state.Ships.Add(new ShipState
            {
                Id = new ShipId(next++), Side = new SideId(side), Squadron = new SquadronId(side), Design = design,
                Position = position, Heading = heading, Mass = stats.Mass,
                Thrust = design.Sectors.Values.SelectMany(l => l.Modules)
                    .Sum(p => catalog.Module(p.ModuleId).EffectsOf<SpaceOpera.Core.Definitions.Thrust>().Sum(t => t.Amount) * p.Count),
            });
        }
        Add("patrol.ref2", 0, new Vec2(0, 0), 0);
        Add("patrol.ref2", 0, new Vec2(0, 10), 0);
        Add("escort.ref1", 1, new Vec2(500, 0), Math.PI);
        Add("escort.ref1", 1, new Vec2(500, 10), Math.PI);

        var ais = new IBattleAi[] { new FixedHeadingAi(new SideId(0), 0), new FixedHeadingAi(new SideId(1), Math.PI) };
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
