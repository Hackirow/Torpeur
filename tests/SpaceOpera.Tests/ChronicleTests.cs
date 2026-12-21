namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Data;

/// <summary>Chronique des intentions de l'IA (n° 735) : elle raconte les évaluations et la vie des plans, en français.</summary>
public class ChronicleTests
{
    private static (IReadOnlyList<string> Lines, BattleReplay Replay) Told(ulong seed, bool nation)
    {
        var catalog = TestData.Catalog;
        var nations = new SortedDictionary<int, NationAi>();
        var replay = BattleRunner.Play(ScenarioBuilder.Build(catalog, catalog.Scenario(DemoBattle.ScenarioId), seed), keepSnapshots: false,
            aiFor: side => nation ? nations[side.Value] = NationAi.For(catalog, side, "standard") : null);
        return (Chronicle.Tell(replay.Journal, nations.Values, replay.Outcome), replay);
    }

    [Fact]
    public void It_tells_the_plan_kept_its_rival_and_the_cause_of_each_evaluation()
    {
        var (lines, _) = Told(3, nation: true);
        Assert.Contains(lines, l => l.StartsWith("Impulse 0, camp 0, escadre 0 : début de la bataille, avantage perçu 50 sur 100. Goût du risque ")
            && l.Contains("Plan retenu : « recherche-puis-assaut »"));
        // Les trois couches du goût du risque (n° 1547) : la chronique dit d'où vient la posture.
        Assert.Contains(lines, l => l.Contains(", culture 0, personne aux commandes "));
        Assert.Contains(lines, l => l.Contains("devant « assaut »"));
        Assert.Contains(lines, l => l.Contains("nouveau contact"));
        Assert.Contains(lines, l => l.Contains("commence l'étape 1, chercher"));
        Assert.StartsWith("Fin : ", lines[^1]);
    }

    [Fact]
    public void Lines_follow_the_impulses_and_an_evaluation_comes_before_the_plan_it_assigns()
    {
        var (lines, _) = Told(3, nation: true);
        var impulses = lines.SkipLast(1).Select(l => int.Parse(l["Impulse ".Length..l.IndexOf(',')])).ToList();
        Assert.Equal(impulses.OrderBy(r => r), impulses);
        int evaluation = lines.ToList().FindIndex(l => l.Contains("Plan retenu"));
        int assigned = lines.ToList().FindIndex(l => l.Contains("reçoit un plan"));
        Assert.True(evaluation >= 0 && evaluation < assigned);
    }

    [Fact]
    public void Without_the_nation_layer_it_still_tells_ruptures_and_the_outcome_and_is_deterministic()
    {
        var (first, replay) = Told(3, nation: false);
        var (second, _) = Told(3, nation: false);
        Assert.Equal(first, second);
        Assert.DoesNotContain(first, l => l.Contains("Plan retenu"));
        Assert.Equal(replay.Journal.Events.Count(e => e.Type is "SquadronBroken" or "SquadronRouted"),
            first.Count(l => l.Contains("rompue") || l.Contains("débandade")));
    }
}
