namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Joue une bataille avec l'IA à trois couches pour chaque camp présent.</summary>
public static class BattleRunner
{
    /// <param name="afterImpulse">Appelé après chaque impulse avec l'état et le journal (export, suivi).</param>
    /// <param name="aiFor">IA d'un camp ; sans elle (ou si elle rend null), l'IA de référence <see cref="SideAi"/>.</param>
    public static BattleReplay Play(BattleState state, bool keepSnapshots = true, Action<BattleState, BattleJournal>? afterImpulse = null,
        Func<SideId, IBattleAi?>? aiFor = null)
    {
        var ais = state.Ships.Select(s => s.Side).Distinct().OrderBy(s => s.Value)
            .Select(side => aiFor?.Invoke(side) ?? new SideAi(side)).ToList();
        // Fiche de renseignement (n° 769, 1658) : les portées des modèles engagés, lues selon le niveau de chaque contact.
        var intel = IntelSheet.From(state.Ships);
        foreach (var ai in ais)
            if (ai is SideAi s) s.Intel ??= intel;
            else if (ai is NationAi n) n.Intel ??= intel;
        var rules = new BattleRules();
        var journal = new BattleJournal();
        var snapshots = new List<BattleState>();
        if (keepSnapshots) snapshots.Add(state.Clone());
        afterImpulse?.Invoke(state, journal);
        BattleOutcome? outcome = null;
        while (outcome is null)
        {
            var commands = ais.SelectMany(ai => ai.Decide(state)).ToList();
            outcome = rules.Step(state, commands, journal);
            if (keepSnapshots) snapshots.Add(state.Clone());
            afterImpulse?.Invoke(state, journal);
        }
        return new BattleReplay(outcome, journal, snapshots);
    }

    public static BattleReplay Play(Catalog catalog, ScenarioDef scenario, ulong seed,
        IReadOnlyDictionary<int, string>? doctrineBySide = null, bool keepSnapshots = true,
        Action<BattleState, BattleJournal>? afterImpulse = null) =>
        Play(ScenarioBuilder.Build(catalog, scenario, seed, doctrineBySide), keepSnapshots, afterImpulse);
}

/// <summary>
/// Duel de démonstration : le scénario « duel.patrouille-escorte » de scenarios.json, trois escorteurs
/// (camp 0, arrivant) face à quatre patrouilleurs (camp 1, défenseur local, n° 92).
/// </summary>
public static class DemoBattle
{
    public const string ScenarioId = "duel.patrouille-escorte";

    private static Dictionary<int, string> Doctrines(string attacker, string defender) => new() { [0] = attacker, [1] = defender };

    public static BattleState Setup(ulong seed, Catalog catalog, int? maxImpulses = null,
        string attackerDoctrine = "standard", string defenderDoctrine = "standard") =>
        ScenarioBuilder.Build(catalog, catalog.Scenario(ScenarioId) with { ImpulseLimit = maxImpulses }, seed,
            Doctrines(attackerDoctrine, defenderDoctrine));

    public static (BattleOutcome Outcome, BattleJournal Journal) Run(ulong seed, Catalog catalog, int? maxImpulses = null,
        string attackerDoctrine = "standard", string defenderDoctrine = "standard")
    {
        var replay = Record(seed, catalog, maxImpulses, attackerDoctrine, defenderDoctrine, keepSnapshots: false);
        return (replay.Outcome, replay.Journal);
    }

    /// <summary>Joue la bataille et garde une copie de l'état à la fin de chaque impulse, pour le rejeu (n° 315).</summary>
    public static BattleReplay Record(ulong seed, Catalog catalog, int? maxImpulses = null,
        string attackerDoctrine = "standard", string defenderDoctrine = "standard", bool keepSnapshots = true) =>
        BattleRunner.Play(Setup(seed, catalog, maxImpulses, attackerDoctrine, defenderDoctrine), keepSnapshots);
}

/// <summary>Bataille jouée : issue, journal causal et état à la fin de chaque impulse (l'indice 0 est le départ).</summary>
public sealed record BattleReplay(BattleOutcome Outcome, BattleJournal Journal, IReadOnlyList<BattleState> Snapshots);
