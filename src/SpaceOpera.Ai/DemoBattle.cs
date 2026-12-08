namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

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
        var replay = Record(seed, catalog, maxRounds, attackerDoctrine, defenderDoctrine, keepSnapshots: false);
        return (replay.Outcome, replay.Journal);
    }

    /// <summary>Joue la bataille et garde une copie de l'état à la fin de chaque round, pour le rejeu (n° 315).</summary>
    public static BattleReplay Record(ulong seed, Catalog catalog, int maxRounds = 60,
        string attackerDoctrine = "standard", string defenderDoctrine = "standard", bool keepSnapshots = true)
    {
        var state = Setup(seed, catalog, maxRounds, attackerDoctrine, defenderDoctrine);
        var ais = new IBattleAi[] { new SideAi(new SideId(0)), new SideAi(new SideId(1)) };
        var rules = new BattleRules();
        var journal = new BattleJournal();
        var snapshots = new List<BattleState> { state.Clone() };
        BattleOutcome? outcome = null;
        while (outcome is null)
        {
            var commands = ais.SelectMany(ai => ai.Decide(state)).ToList();
            outcome = rules.Step(state, commands, journal);
            if (keepSnapshots) snapshots.Add(state.Clone());
        }
        return new BattleReplay(outcome, journal, snapshots);
    }
}

/// <summary>Bataille jouée : issue, journal causal et état à la fin de chaque round (l'indice 0 est le départ).</summary>
public sealed record BattleReplay(BattleOutcome Outcome, BattleJournal Journal, IReadOnlyList<BattleState> Snapshots);
