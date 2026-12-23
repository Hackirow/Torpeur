namespace SpaceOpera.Tests;

using SpaceOpera.Core.Diplomacy;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Relation entre nations et traités (n° 619, 1642, 1744, 1747, 1818).</summary>
public class DiplomacyTests
{
    private const string A = "nation-a", B = "nation-b";

    private static World Tranche2() =>
        SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));

    private static Nation At(string id, params int[] position) => new(id, id, NationKind.Major, "x", position);

    [Fact]
    public void The_score_starts_at_50_and_loses_10_points_per_mean_step_of_gap()
    {
        Assert.Equal(50, DiplomacyRules.BaseScore(At("a", 1, 1, 0, 0, -2, 2), At("b", 1, 1, 0, 0, -2, 2)));
        // Un cran d'écart sur chacun des six axes : écart moyen de 1.
        Assert.Equal(40, DiplomacyRules.BaseScore(At("a", 0, 0, 0, 0, 0, 0), At("b", 1, -1, 1, -1, 1, -1)));
        // Opposées partout : écart moyen de 4, le score de départ tombe à 10.
        Assert.Equal(10, DiplomacyRules.BaseScore(At("a", 2, 2, 2, 2, 2, 2), At("b", -2, -2, -2, -2, -2, -2)));
        // Huit crans sur six axes : 50 - 80 / 6, arrondi vers le bas.
        Assert.Equal(37, DiplomacyRules.BaseScore(At("a", 1, -1, 0, 1, -1, -1), At("b", -1, 1, 0, -1, 1, -1)));
        Assert.Equal(50, DiplomacyRules.BaseScore(new Nation("a", "a", NationKind.Minor, "x"), new Nation("b", "b", NationKind.Minor, "x")));
    }

    [Fact]
    public void Tranche2_opens_non_aggression_between_the_two_nations_but_not_trade()
    {
        var world = Tranche2();
        Assert.Equal(37, DiplomacyRules.Score(world, A, B));
        Assert.Equal(DiplomacyRules.Score(world, A, B), DiplomacyRules.Score(world, B, A));
        Assert.True(DiplomacyRules.IsOpen(world, A, B, TreatyKind.NonAggression));
        Assert.True(DiplomacyRules.IsOpen(world, A, B, TreatyKind.Truce));
        Assert.True(DiplomacyRules.IsOpen(world, A, B, TreatyKind.Peace));
        Assert.False(DiplomacyRules.IsOpen(world, A, B, TreatyKind.Trade));
        Assert.False(DiplomacyRules.IsOpen(world, A, B, TreatyKind.Alliance));
        // Le prêt-bail n'a pas de seuil acté.
        Assert.False(DiplomacyRules.IsOpen(world, A, B, TreatyKind.LendLease));
    }

    [Fact]
    public void An_act_moves_the_score_and_can_open_a_treaty()
    {
        var world = Tranche2();
        var journal = new BattleJournal();

        Assert.False(DiplomacyRules.Sign(world, A, B, TreatyKind.Trade, journal));
        Assert.Contains(journal.Events, e => e.Type == "TreatyRefused:Trade");

        DiplomacyRules.Remember(world, B, A, "incident-settled", 15, journal);
        Assert.Equal(52, DiplomacyRules.Score(world, A, B));
        Assert.True(DiplomacyRules.Sign(world, A, B, TreatyKind.Trade, journal));
        Assert.False(DiplomacyRules.Sign(world, A, B, TreatyKind.Trade, journal));
        Assert.Equal([TreatyKind.Trade], world.RelationOf(A, B)!.Treaties);
        Assert.Single(world.Relations);

        Assert.Throws<ArgumentOutOfRangeException>(() => DiplomacyRules.Remember(world, A, B, "incident", 4, journal));
        Assert.Throws<ArgumentOutOfRangeException>(() => DiplomacyRules.Remember(world, A, B, "incident", -21, journal));
    }

    [Fact]
    public void Breaking_a_treaty_removes_it_and_enters_memory_with_its_cause()
    {
        var world = Tranche2();
        var journal = new BattleJournal();
        DiplomacyRules.Sign(world, A, B, TreatyKind.NonAggression, journal);

        Assert.True(DiplomacyRules.Break(world, A, B, TreatyKind.NonAggression, 20, journal));
        Assert.Empty(world.RelationOf(A, B)!.Treaties);
        Assert.Equal(17, DiplomacyRules.Score(world, A, B));
        Assert.False(DiplomacyRules.IsOpen(world, A, B, TreatyKind.NonAggression));

        var broken = journal.Events.Single(e => e.Type == "TreatyBroken:NonAggression");
        Assert.Equal(broken.Id, journal.Events.Single(e => e.Type == "ActRemembered:treaty-broken").Cause);
        Assert.False(DiplomacyRules.Break(world, A, B, TreatyKind.NonAggression, 20, journal));
    }

    [Fact]
    public void Memory_fades_one_point_per_act_at_the_end_of_each_phase_and_treaties_stay()
    {
        var world = Tranche2();
        var orchestrator = new Orchestrator(world, [new DiplomacySystem(world)], SceneRoutes.Empty, []);
        DiplomacyRules.Remember(world, A, B, "incident-settled", 15, orchestrator.Journal);
        DiplomacyRules.Remember(world, A, B, "incident", -5, orchestrator.Journal);
        DiplomacyRules.Sign(world, A, "mineure-2", TreatyKind.NonAggression, orchestrator.Journal);

        orchestrator.Advance(TurnStep.Shift);
        Assert.Equal(47, DiplomacyRules.Score(world, A, B));

        // Une phase : +15 devient +14, -5 devient -4, le score ne bouge pas.
        orchestrator.Advance(TurnStep.Phase);
        Assert.Equal([14, -4], world.RelationOf(A, B)!.Memory.Select(m => m.Value));
        Assert.Equal(47, DiplomacyRules.Score(world, A, B));

        // Quatre phases de plus : l'incident est oublié, l'acte favorable pèse encore 10.
        for (int phase = 0; phase < 4; phase++) orchestrator.Advance(TurnStep.Phase);
        Assert.Equal([10], world.RelationOf(A, B)!.Memory.Select(m => m.Value));
        Assert.Equal(47, DiplomacyRules.Score(world, A, B));

        orchestrator.Advance(TurnStep.Phase);
        Assert.Equal(46, DiplomacyRules.Score(world, A, B));
        Assert.Contains(orchestrator.Journal.Events, e => e.Type == "MemoryFaded" && e.Values[0] == 47 && e.Values[1] == 46);
        Assert.Equal([TreatyKind.NonAggression], world.RelationOf(A, "mineure-2")!.Treaties);
    }

    [Fact]
    public void Relations_survive_a_save()
    {
        var world = Tranche2();
        var journal = new BattleJournal();
        DiplomacyRules.Remember(world, A, B, "incident", -10, journal);
        DiplomacyRules.Sign(world, A, B, TreatyKind.NonAggression, journal);

        var loaded = SituationLoader.Parse(SituationLoader.Save(world));
        Assert.Equal(27, DiplomacyRules.Score(loaded, A, B));
        Assert.Equal([TreatyKind.NonAggression], loaded.RelationOf(B, A)!.Treaties);
        Assert.Equal(SituationLoader.Save(world), SituationLoader.Save(loaded));
    }

    [Theory]
    [InlineData("\"position\": [1, -1, 0, 1, -1, -1]", "\"position\": [3, -1, 0, 1, -1, -1]", "six axes")]
    [InlineData("\"leagues\"", "\"relations\": [{ \"a\": \"nation-a\", \"b\": \"nation-z\" }], \"leagues\"", "nation inconnue nation-z")]
    [InlineData("\"leagues\"", "\"relations\": [{ \"a\": \"nation-a\", \"b\": \"nation-b\" }, { \"a\": \"nation-b\", \"b\": \"nation-a\" }], \"leagues\"", "relation")]
    public void A_wrong_position_or_relation_is_refused(string find, string replace, string expected)
    {
        string json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));
        Assert.Contains(find, json);
        var error = Assert.Throws<CatalogException>(() => SituationLoader.Parse(json.Replace(find, replace)));
        Assert.Contains(error.Errors, e => e.Contains(expected));
    }
}
