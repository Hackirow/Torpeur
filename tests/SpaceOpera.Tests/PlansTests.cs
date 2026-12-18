namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Moves;
using SpaceOpera.Core.Plans;
using SpaceOpera.Data;

/// <summary>Plans à étapes exécutés par les commandants (n° 728, 729, 741) et vue du camp en copie (n° 734).</summary>
public class PlansTests
{
    private static readonly SquadronId Arrivals = new(0);

    private static BattleState Duel(ulong seed = 7, bool stepLimit = false)
    {
        var state = ScenarioBuilder.Build(TestData.Catalog, TestData.Catalog.Scenario(DemoBattle.ScenarioId), seed);
        return stepLimit ? CloneWithLimit(state) : state;
    }

    private static BattleState CloneWithLimit(BattleState s) => new()
    {
        Seed = s.Seed, MaxImpulses = s.MaxImpulses, Ships = s.Ships, Squadrons = s.Squadrons, Defender = s.Defender,
        ExitPoints = s.ExitPoints, ExitRadius = s.ExitRadius, Emergence = s.Emergence, PlanStepLimit = true,
    };

    /// <summary>Joue des impulses avec l'IA de référence ; le premier impulse porte les commandes en plus.</summary>
    private static void Play(BattleState state, BattleJournal journal, int impulses, params ICommand[] first)
    {
        var rules = new BattleRules();
        var ais = new[] { new SideAi(new SideId(0)), new SideAi(new SideId(1)) };
        for (int i = 0; i < impulses; i++)
        {
            var commands = ais.SelectMany(ai => ((IBattleAi)ai).Decide(state)).ToList();
            if (i == 0) commands.InsertRange(0, first);
            if (rules.Step(state, commands, journal) is not null) return;
        }
    }

    private static List<BattleEvent> PlanEvents(BattleJournal journal) =>
        journal.Events.Where(e => e.Phase == "Plans").ToList();

    private static StepDef Step(string id, StepBrick brick, PlanCondition? pass = null, PlanCondition? abort = null,
        string? fallback = null, string? onSuccess = null, string? onSetback = null) =>
        new(id, brick, [], null, pass, abort, fallback, onSuccess, onSetback);

    [Fact]
    public void Plans_load_from_the_catalog_and_doctrines_list_their_plan_types()
    {
        var plan = TestData.Catalog.Plan("recherche-puis-assaut");
        Assert.Equal([StepBrick.Search, StepBrick.Attack], plan.Steps.Select(s => s.Brick));
        Assert.Equal(ConditionKind.Contact, plan.Steps[0].Pass!.Kind);
        Assert.Contains("defense-ferme", TestData.Catalog.Doctrine("prudente").PlanTypes);
    }

    [Fact]
    public void A_plan_pointing_to_a_missing_step_is_invalid()
    {
        var plan = new PlanDef("bad", [Step("a", StepBrick.Move, fallback: "nowhere"), Step("a", StepBrick.Hold)]);
        var errors = plan.Validate().ToList();
        Assert.Equal(2, errors.Count);
        var state = Duel();
        var journal = new BattleJournal();
        Play(state, journal, 1, new AssignPlan(Arrivals, plan));
        Assert.Empty(state.Plans);
        Assert.Contains(journal.Events, e => e.Phase == "Plans" && e.Type == "CommandRejected");
    }

    [Fact]
    public void Search_then_attack_switches_mission_when_a_contact_is_seen()
    {
        var state = Duel();
        var journal = new BattleJournal();
        Play(state, journal, 1, new AssignPlan(Arrivals, TestData.Catalog.Plan("recherche-puis-assaut"), [72, 55]));
        var assigned = PlanEvents(journal)[0];
        Assert.Equal("PlanAssigned", assigned.Type);
        Assert.Equal([2, 72, 55], assigned.Values);
        Assert.Equal(Mission.Scout, state.Squadrons[0].Mission);

        Play(state, journal, 300);
        var passed = PlanEvents(journal).First(e => e.Type == "StepPassed");
        Console.WriteLine($"DBG passed impulse {passed.Impulse}; " + string.Join(";", state.ContactsOf(new SideId(0)).Tracks.Select(c => $"{c.TrackId}:{c.LastSeenImpulse}:{c.Level}")) + " plans " + string.Join(",", PlanEvents(journal).Select(e => e.Type + "@" + e.Impulse)));
        var started = PlanEvents(journal).Last(e => e.Type == "StepStarted");
        Assert.Equal(passed.Id, started.Cause);
        Assert.Equal(1, started.Values[0]);
        Assert.Equal((int)Mission.Engage, started.Values[2]);
        Assert.Contains(journal.Events, e => e.Type == "ContactLevel" && e.Source == 0 && e.Impulse == passed.Impulse - 1);
    }

    [Fact]
    public void Abort_thresholds_give_the_bold_ten_more_points_and_the_prudent_ten_less()
    {
        Assert.Equal((40, 15), PlanRunner.AbortThresholds(Temperament.Bold));
        Assert.Equal((20, 35), PlanRunner.AbortThresholds(Temperament.Prudent));
    }

    [Fact]
    public void An_abort_condition_leads_to_the_fallback_step()
    {
        var plan = new PlanDef("repli", [
            Step("tenir", StepBrick.Hold, abort: new PlanCondition(ConditionKind.Impulse, 3), fallback: "partir"),
            Step("milieu", StepBrick.Attack),
            Step("partir", StepBrick.Move)]);
        var state = Duel();
        var journal = new BattleJournal();
        Play(state, journal, 4, new AssignPlan(Arrivals, plan));
        var abandoned = PlanEvents(journal).Single(e => e.Type == "StepAbandoned");
        Assert.Equal(3, abandoned.Impulse);
        Assert.Equal(2, abandoned.Values[3]);
        Assert.Equal(2, state.Plans[Arrivals].Step);
    }

    [Fact]
    public void Without_fallback_an_abandoned_plan_stops_and_the_commander_decides()
    {
        var plan = new PlanDef("seul", [Step("tenir", StepBrick.Hold, abort: new PlanCondition(ConditionKind.Elapsed, 1))]);
        var state = Duel();
        var journal = new BattleJournal();
        Play(state, journal, 3, new AssignPlan(Arrivals, plan));
        Assert.True(state.Plans[Arrivals].Finished);
        Assert.Contains(PlanEvents(journal), e => e.Type == "PlanAbandoned");
    }

    [Theory]
    [InlineData(MoveOutcome.Success, 1)]
    [InlineData(MoveOutcome.Compromise, 2)]
    [InlineData(MoveOutcome.Failure, 2)]
    public void The_step_roll_chooses_the_next_step(MoveOutcome outcome, int expected)
    {
        var plan = new PlanDef("branches", [
            Step("depart", StepBrick.Move, pass: new PlanCondition(ConditionKind.Elapsed, 2), onSuccess: "succes", onSetback: "revers"),
            Step("succes", StepBrick.Attack),
            Step("revers", StepBrick.Hold)]);
        var state = Duel();
        var journal = new BattleJournal();
        Play(state, journal, 1, new AssignPlan(Arrivals, plan));
        state.Plans[Arrivals].Outcome = outcome;
        Play(state, journal, 2);
        Assert.Equal(expected, state.Plans[Arrivals].Step);
    }

    [Fact]
    public void The_optional_step_limit_ends_a_plan_longer_than_the_commander_can_follow()
    {
        var steps = Enumerable.Range(0, 5).Select(i => Step($"e{i}", StepBrick.Wait, pass: new PlanCondition(ConditionKind.Elapsed, 1))).ToList();
        var plan = new PlanDef("long", steps);
        var state = Duel(stepLimit: true);
        state.Squadrons[0].Commander = new Commander(Squadron: 0);
        var journal = new BattleJournal();
        Play(state, journal, 8, new AssignPlan(Arrivals, plan));
        Assert.Equal(3, PlanRunner.StepLimit(state.Squadrons[0]));
        Assert.True(state.Plans[Arrivals].Finished);
        Assert.Equal(3, PlanEvents(journal).Count(e => e.Type == "StepStarted"));

        var free = Duel();
        free.Squadrons[0].Commander = new Commander(Squadron: 0);
        var freeJournal = new BattleJournal();
        Play(free, freeJournal, 8, new AssignPlan(Arrivals, plan));
        Assert.Equal(5, PlanEvents(freeJournal).Count(e => e.Type == "StepStarted"));
    }

    [Fact]
    public void A_scenario_plan_starts_on_the_first_impulse_and_is_cloned_with_the_state()
    {
        var scenario = TestData.Catalog.Scenario(DemoBattle.ScenarioId);
        scenario = scenario with { Squadrons = [scenario.Squadrons[0] with { Plan = "defense-ferme" }, .. scenario.Squadrons.Skip(1)] };
        var state = ScenarioBuilder.Build(TestData.Catalog, scenario, 3);
        var journal = new BattleJournal();
        Play(state, journal, 1);
        Assert.Equal(["PlanAssigned", "StepStarted"], PlanEvents(journal).Select(e => e.Type));
        Assert.Equal(Mission.Defend, state.Squadrons[0].Mission);
        var copy = state.Clone();
        copy.Plans[Arrivals].Step = 9;
        Assert.Equal(0, state.Plans[Arrivals].Step);
    }

    [Fact]
    public void Plans_keep_the_battle_deterministic()
    {
        string Run()
        {
            var state = Duel(11);
            var journal = new BattleJournal();
            Play(state, journal, 200, new AssignPlan(Arrivals, TestData.Catalog.Plan("recherche-puis-assaut")));
            return journal.Fingerprint();
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void A_stock_condition_watches_the_chosen_store()
    {
        var plan = TestData.Catalog.Plan("assaut");
        var state = Duel();
        var sq = state.Squadrons[0];
        var progress = new PlanProgress { Plan = plan };
        var ammo = new PlanCondition(ConditionKind.StockBelowPercent, 50, StockKind.Ammo);
        int full = PlanRunner.StockPercent(state, sq, StockKind.Ammo);
        Assert.Equal(100, full);
        Assert.False(PlanRunner.IsMet(state, sq, progress, ammo));
        foreach (var module in state.Ships.Where(s => s.Squadron == sq.Id).SelectMany(s => s.Components)
                     .Where(m => m.Def.EffectsOf<Storage>().Any(e => e.Kind == StockKind.Ammo)))
            module.Stock /= 4;
        Assert.True(PlanRunner.IsMet(state, sq, progress, ammo));
        Assert.False(PlanRunner.IsMet(state, sq, progress, ammo with { Stock = StockKind.Fuel }));
        // Lanceurs (n° 723) : l'ordonnance a ses propres soutes, vider les munitions ne la touche pas.
        var ordnance = ammo with { Stock = StockKind.Ordnance };
        Assert.False(PlanRunner.IsMet(state, sq, progress, ordnance));
        foreach (var module in state.Ships.Where(s => s.Squadron == sq.Id).SelectMany(s => s.Components)
                     .Where(m => m.Def.EffectsOf<Storage>().Any(e => e.Kind == StockKind.Ordnance)))
            module.Stock /= 4;
        Assert.True(PlanRunner.IsMet(state, sq, progress, ordnance));
    }

    [Fact]
    public void Changing_the_side_view_changes_nothing_in_the_battle()
    {
        var state = Duel();
        var view = SideView.Of(state, new SideId(0));
        view.OwnShips[0].Position = new Vec2(9999, 9999);
        view.Squadrons[0].Mission = Mission.Pursue;
        Assert.NotEqual(new Vec2(9999, 9999), state.Ships[0].Position);
        Assert.NotEqual(Mission.Pursue, state.Squadrons[0].Mission);
    }

    [Fact]
    public void An_undetected_enemy_ship_does_not_change_any_order()
    {
        // Avant le premier impulse, l'arrivant ne voit encore aucun vaisseau du défenseur.
        var state = Duel();
        var side = new SideId(0);
        var hidden = state.Ships.First(s => s.Side != side && state.ContactsOf(side).Find(s.Id.Value) is null);

        var before = new SideAi(side).Decide(SideView.Of(state, side));
        hidden.Position += new Vec2(-120, 40);
        hidden.Velocity = new Vec2(3, -2);
        foreach (var module in hidden.Components) module.CellsAlive = 0;
        var after = new SideAi(side).Decide(SideView.Of(state, side));
        Assert.Equal(before, after);
    }
}
