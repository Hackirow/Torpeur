namespace SpaceOpera.Ai;

using SpaceOpera.Core.Diplomacy;
using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;

/// <summary>
/// Les deux leviers d'une nation synthétique hors de ses forces (n° 1929), une fois par shift : ses parts d'échange,
/// et ses traités. Les mineures n'ont que ceux-là. Elle décide d'après le rapport de sa ministre de l'économie, comme
/// la joueuse, et d'après ses objectifs en cours.
/// </summary>
public static class Statecraft
{
    /// <summary>Points dont une part d'échange bouge au plus par shift (n° 1929).</summary>
    public const int ShareStep = 10;
    /// <summary>Le trésor fond quand un shift coûte plus d'un dixième de ce qui reste (Retenu CODE).</summary>
    public const int MeltingTenth = 10;
    /// <summary>Ce que rompre un traité pèse dans la relation, entre 5 et 20 (n° 1744 ; valeur Retenu CODE).</summary>
    public const int BreakCost = 10;

    /// <summary>
    /// Traités qu'une nation synthétique signe dès qu'ils sont ouverts. Les alliances engagent dans la guerre des
    /// autres : elles attendent la tranche 4, avec la négociation (n° 1931).
    /// </summary>
    private static readonly TreatyKind[] Useful = [TreatyKind.NonAggression, TreatyKind.Passage, TreatyKind.Trade];

    /// <summary>
    /// Nouvelles parts d'une nation (n° 1929). En cas de pénurie ou de besoin non couvert : import en hausse, export en
    /// baisse. Sinon l'export remonte (Retenu CODE : sans cela, il ne ferait que baisser). Si le trésor fond, l'import
    /// baisse, même en pénurie.
    /// </summary>
    public static (int Export, int Import) Shares(Nation nation, Report economy)
    {
        // Un manque de services ne compte pas : ils se rendent sur place, aucun échange ne les couvre (n° 1946).
        bool lacks = economy.Lines.Any(l => l.Key == "shortages" ||
            l.Key.StartsWith("missing:", StringComparison.Ordinal) && l.Key != "missing:" + ProductionSystem.Service);
        bool melts = (economy.Line("spent") - economy.Line("income")) * MeltingTenth > nation.Money;
        int import = melts ? -ShareStep : lacks ? ShareStep : 0;
        int export = lacks ? -ShareStep : ShareStep;
        return (Math.Clamp(nation.ExportShare + export, 0, 100), Math.Clamp(nation.ImportShare + import, 0, 100));
    }

    /// <summary>Règle les parts de toutes les nations synthétiques qui ont reçu un rapport.</summary>
    public static void Trade(Orchestrator loop)
    {
        foreach (var nation in loop.World.Nations.Where(n => n.Temper is not null))
            if (loop.World.Reports.FirstOrDefault(r => r.Nation == nation.Id && r.Domain == ReportDomain.Economy) is { } economy)
            {
                var (export, import) = Shares(nation, economy);
                StrategicLoop.OrderShares(loop, nation.Id, export, import);
            }
    }

    /// <summary>
    /// Signe les traités ouverts entre nations synthétiques, si les deux le veulent. Une nation refuse tout traité à
    /// une rivale dont elle conteste un lieu. La porte-parole d'une ligue signe pour chaque membre (n° 1758) : aucune
    /// ne conteste de lieu en tranche 2, donc toutes acceptent. Avec une nation sans Synthétique, rien ne se signe :
    /// c'est à la joueuse de répondre.
    /// </summary>
    public static void Sign(Orchestrator loop)
    {
        var world = loop.World;
        var nations = world.Nations.Where(n => n.Temper is not null).ToList();
        for (int i = 0; i < nations.Count; i++)
            for (int j = i + 1; j < nations.Count; j++)
            {
                string a = nations[i].Id, b = nations[j].Id;
                if (Disputes(world, nations[i], b) || Disputes(world, nations[j], a)) continue;
                if (world.RelationOf(a, b) is { War: true }) continue;
                foreach (var kind in Useful.Where(kind => DiplomacyRules.IsOpen(world, a, b, kind)))
                    DiplomacyRules.Sign(world, a, b, kind, loop.Journal);
            }
    }

    /// <summary>
    /// Avant un ordre de feu libre, rompt la non-agression avec les nations visées dans ce système (n° 1929). Sans
    /// cette rupture, la règle d'engagement retomberait en riposte.
    /// </summary>
    public static void BreakBeforeFire(Orchestrator loop, Nation nation, string place)
    {
        foreach (string rival in RivalsAt(nation, place))
            DiplomacyRules.Break(loop.World, nation.Id, rival, TreatyKind.NonAggression, BreakCost, loop.Journal);
    }

    /// <summary>La nation dispute-t-elle à l'autre un lieu de ses objectifs, d'après ce qu'elle a vu ?</summary>
    private static bool Disputes(World world, Nation nation, string other) =>
        nation.Memory is { } memory && memory.Objectives.Any(o => world.System(o.System).IsWild && RivalsAt(nation, o.System).Contains(other));

    /// <summary>Nations étrangères vues dans un système, par une force ou par une colonie.</summary>
    private static List<string> RivalsAt(Nation nation, string place) => nation.Memory is not { } memory ? []
        : [.. memory.Sightings.Where(s => s.System == place).Select(s => s.Nation)
            .Concat(memory.Colonies.Where(c => c.System == place).Select(c => c.Nation)).Distinct()];
}
