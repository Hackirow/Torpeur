namespace SpaceOpera.Ai;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Random;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>
/// Les Synthétiques sur la carte : ils jouent les nations qui ont un tempérament, avec les commandes de la joueuse et
/// rien d'autre (n° 727, 1926). Les grandes nations dirigent leurs forces ; toutes règlent leurs échanges et leurs
/// traités, une fois par shift (n° 1929). Toutes les nations lisent leur vue avant qu'aucune ne donne d'ordre :
/// aucune ne profite de décider après les autres.
/// </summary>
public sealed class Synthetics(Catalog catalog)
{
    public const string Phase = "Synthetics";
    /// <summary>Événement du journal : une attaque est lancée. Valeurs : avantage perçu, avantage voulu (n° 2057).</summary>
    public const string AttackLaunched = "AttackLaunched";

    /// <summary>Humeurs possibles d'une chaotique, à parts égales (n° 2046).</summary>
    private static readonly NationTemper[] Moods = [NationTemper.Prudent, NationTemper.Balanced, NationTemper.Aggressive];

    private readonly StrategicMind _mind = new(catalog);

    /// <summary>Joue jusqu'au cycle donné. Les nations décident au départ, à chaque fin de shift et sur interruption (n° 1926).</summary>
    public IReadOnlyList<Interrupt> Play(Orchestrator loop, long until)
    {
        var raised = new List<Interrupt>();
        // Une partie reprise a déjà décidé à ce cycle : elle ne redécide pas.
        if (loop.World.Nations.Any(n => n.Temper is not null && n.DecidedAt != loop.World.Cycle)) Decide(loop);
        while (loop.World.Cycle < until)
        {
            var report = loop.Advance(TurnStep.Cycle);
            raised.AddRange(report.Interrupts);
            if (report.Interrupts.Count > 0 || loop.World.Cycle % UniversalClock.CyclesPerShift == 0) Decide(loop);
        }
        return raised;
    }

    /// <summary>Une décision de toutes les nations synthétiques, sur le même état de partie.</summary>
    public void Decide(Orchestrator loop)
    {
        var world = loop.World;
        foreach (var nation in world.Nations.Where(n => n.Temper is not null)) nation.DecidedAt = world.Cycle;
        foreach (var nation in world.Nations.Where(n => n.Temper == NationTemper.Chaotic && n.Kind == NationKind.Major)) DrawMood(loop, nation);
        var decisions = world.Nations.Where(n => n.Temper is not null && n.Kind == NationKind.Major)
            .Select(n => (Nation: n, View: NationView.Of(world, n))).ToList()
            .Select(x => (x.Nation, Decision: _mind.Decide(x.View))).ToList();
        foreach (var (nation, decision) in decisions)
        {
            Record(loop, nation, decision);
            nation.Memory!.Objectives = [.. decision.Retained.Select(c => new Objective(c.Kind, c.Place.Id, c.Score))];
            foreach (var order in decision.Orders)
            {
                string? target = order.Destination ?? world.Force(order.Force).Location;
                if (order.Engagement == Engagement.Free && target is not null) Statecraft.BreakBeforeFire(loop, nation, target);
                StrategicLoop.OrderEngagement(loop, order.Force, order.Engagement);
                if (order.Destination is { } place) StrategicLoop.OrderMove(loop, order.Force, place, order.DepartAt);
                else StrategicLoop.CancelMove(loop, order.Force);
            }
        }

        if (world.Cycle % UniversalClock.CyclesPerShift != 0) return;
        Statecraft.Trade(loop);
        Statecraft.Sign(loop);
    }

    /// <summary>
    /// Humeur d'une chaotique (n° 2046) : à sa première décision de chaque phase de 40 cycles, elle tire à parts égales
    /// un des trois autres tempéraments et en prend toutes les valeurs. Le tirage choisit une conduite, jamais un
    /// résultat. Seul un changement s'écrit au journal. Valeurs : numéro de la phase, puis de l'humeur.
    /// </summary>
    private static void DrawMood(Orchestrator loop, Nation nation)
    {
        var world = loop.World;
        var memory = nation.Memory ??= new NationMemory();
        long phase = world.Cycle / (int)TurnStep.Phase;
        if (memory.MoodPhase == phase) return;

        int source = Rank(world.Nations, n => n.Id == nation.Id), turn = (int)Math.Min(int.MaxValue, phase);
        var mood = Moods[Rng.Below(world.Seed, DrawPurpose.Mood, turn, source, 0, Moods.Length)];
        bool changes = memory.Mood != mood;
        (memory.Mood, memory.MoodPhase) = (mood, phase);
        if (changes) loop.Journal.Add((int)Math.Min(int.MaxValue, world.Cycle), Phase, "MoodChanged:" + mood, source, -1, null, turn, (int)mood);
    }

    /// <summary>
    /// Écrit chaque choix nouveau, avec ses deux rivaux et leurs notes (comme en bataille, n° 735), puis les objectifs
    /// qui attendent des moyens. Un objectif gardé tel quel n'est pas un choix : il ne s'écrit pas.
    /// Valeurs : note retenue, puis lieu et note de chaque rival.
    /// </summary>
    private static void Record(Orchestrator loop, Nation nation, StrategicDecision decision)
    {
        var world = loop.World;
        int source = Rank(world.Nations, n => n.Id == nation.Id);
        int stamp = (int)Math.Min(int.MaxValue, world.Cycle);
        int Place(StrategicCandidate c) => Rank(world.Systems, s => s.Id == c.Place.Id);
        foreach (var chosen in decision.Retained)
        {
            if (nation.Memory!.Objectives.Any(o => o.System == chosen.Place.Id && o.Kind == chosen.Kind)) continue;
            var rivals = decision.Ranked.Where(c => !decision.Retained.Contains(c)).Take(2);
            var written = loop.Journal.Add(stamp, Phase, "ObjectiveChosen:" + chosen.Kind, source, Place(chosen), null,
                [chosen.Score, .. rivals.SelectMany(r => new[] { Place(r), r.Score })]);
            if (decision.Waiting.Contains(chosen))
                loop.Journal.Add(stamp, Phase, "ObjectiveWaits:" + chosen.Kind, source, Place(chosen), written, chosen.Score);
        }
        // Une attaque s'écrit une fois, à son lancement, avec l'avantage perçu et l'avantage voulu (n° 2057). Les
        // renforts d'une attaque en cours en font partie.
        foreach (var attack in decision.Attacks.Where(a => !world.Forces.Any(f => f.Nation == nation.Id && Attacks(f, a.Place.Id))))
            loop.Journal.Add(stamp, Phase, AttackLaunched, source, Rank(world.Systems, s => s.Id == attack.Place.Id), null,
                attack.Perceived, attack.Wanted);
    }

    /// <summary>La force est-elle en feu libre dans ce système, en route vers lui, ou promise à lui ?</summary>
    private static bool Attacks(Force force, string place) => force.Engagement == Engagement.Free
        && (force.IsUnderway ? force.Route[^1].Target : force.Planned?.Destination ?? force.Location) == place;

    private static int Rank<T>(IReadOnlyList<T> list, Func<T, bool> match)
    {
        for (int i = 0; i < list.Count; i++)
            if (match(list[i])) return i;
        return -1;
    }
}
