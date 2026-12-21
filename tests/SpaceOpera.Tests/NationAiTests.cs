namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Plans;
using SpaceOpera.Data;

/// <summary>Couche nation (n° 732, 733) : candidats, note, affectation du meilleur plan, réévaluation sur événement.</summary>
public class NationAiTests
{
    private static readonly SideId Us = new(0);
    private static readonly ProfileBook Book = ProfileBook.From(TestData.Catalog);

    private static NationAi Nation(string doctrine = "standard") => NationAi.For(TestData.Catalog, Us, doctrine);

    private static ShipState Ship(int id, int side, Vec2 pos, string design = "escort.ref1") =>
        ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, 0);

    /// <summary>Une escadre de <paramref name="own"/> escorteurs qui a vu, à l'impulse 1, <paramref name="enemies"/> escorteurs à 100.</summary>
    private static BattleState Seen(int own, int enemies, Mission mission, Temperament temperament = Temperament.Prudent)
    {
        var ships = Enumerable.Range(0, own).Select(i => Ship(i, 0, new Vec2(0, i))).ToList();
        ships.AddRange(Enumerable.Range(0, enemies).Select(i => Ship(10 + i, 1, new Vec2(100, i))));
        var sq = new SquadronState { Id = new SquadronId(0), Side = Us, Mission = mission, Commander = new Commander(Temperament: temperament) };
        var state = new BattleState { Seed = 1, Ships = ships, Squadrons = [sq] };
        if (enemies > 0)
        {
            new BattleRules().Step(state, [], new BattleJournal());
            Assert.Equal(enemies, state.ContactsOf(Us).Tracks.Count);
        }
        return state;
    }

    private static AssignPlan? Assigned(NationAi ai, BattleState state) =>
        ai.Decide(SideView.Of(state, Us)).OfType<AssignPlan>().SingleOrDefault();

    [Fact]
    public void A_squadron_ordered_to_engage_searches_first_then_assaults_once_it_sees_the_enemy()
    {
        var ai = Nation();
        var blind = Assigned(ai, Seen(2, 0, Mission.Engage));
        Assert.Equal("recherche-puis-assaut", blind!.Plan.Id);

        var sighted = Assigned(Nation(), Seen(2, 2, Mission.Engage));
        Assert.Equal("assaut", sighted!.Plan.Id);
    }

    [Fact]
    public void A_squadron_ordered_to_defend_holds_even_when_it_is_the_stronger()
    {
        // Nettement plus forte, la doctrine standard tient à tout prix (n° 1625).
        var plan = Assigned(Nation(), Seen(3, 1, Mission.Defend));
        Assert.Equal("tenir-a-tout-prix", plan!.Plan.Id);
    }

    [Fact]
    public void An_ambush_is_worth_more_than_holding_only_while_nothing_is_in_sight()
    {
        var ai = Nation("prudente");
        Assert.True(ai.Odds(PlanNature.Ambush, 50, contact: false) > ai.Odds(PlanNature.Hold, 50, contact: false));
        Assert.True(ai.Odds(PlanNature.Ambush, 50, contact: true) < ai.Odds(PlanNature.Hold, 50, contact: true));
        // La doctrine prudente garde la défense ferme en tête de ses plans : sa préférence l'emporte sur ce bonus.
        Assert.Equal("defense-ferme", Assigned(ai, Seen(2, 0, Mission.Defend))!.Plan.Id);
    }

    [Fact]
    public void The_assignment_carries_the_score_of_the_plan_and_of_its_two_rivals_and_a_posture()
    {
        var ai = Nation();
        var plan = Assigned(ai, Seen(2, 2, Mission.Patrol));
        Assert.Equal(3, plan!.Scores!.Count);
        Assert.True(plan.Scores[0] >= plan.Scores[1] && plan.Scores[1] >= plan.Scores[2]);
        Assert.NotNull(plan.Plan.Steps[0].Posture);
        var evaluation = Assert.Single(ai.Evaluations);
        Assert.Equal(EvaluationCause.Start, evaluation.Cause);
        Assert.Equal(plan.Scores[0], evaluation.Ranked[0].Score);
    }

    [Fact]
    public void The_prudent_reads_the_high_bound_of_the_estimate_and_the_bold_the_low_bound()
    {
        // n° 771 : même situation, même fiche ; seul le tempérament change la lecture.
        var prudent = SideView.Of(Seen(2, 2, Mission.Engage, Temperament.Prudent), Us);
        var bold = SideView.Of(Seen(2, 2, Mission.Engage, Temperament.Bold), Us);
        var ai = Nation();
        int low = ai.Advantage(prudent, Temperament.Prudent, [.. prudent.Contacts.Tracks]);
        int high = ai.Advantage(bold, Temperament.Bold, [.. bold.Contacts.Tracks]);
        Assert.True(low < 50 && 50 < high, $"prudent {low}, téméraire {high}");
    }

    [Fact]
    public void An_order_to_engage_is_refused_only_when_the_assault_looks_suicidal()
    {
        // n° 746 : à forces égales on attaque, quelle que soit la doctrine.
        Assert.Equal("recherche-puis-assaut", Assigned(Nation("prudente"), Seen(2, 2, Mission.Engage))!.Plan.Id);

        // À un contre quatre perçu, l'escadre refuse la rencontre et gagne la sortie.
        var ai = Nation();
        var state = Seen(1, 4, Mission.Engage);
        state.ExitPoints.Add(new Vec2(-50, 0));
        var commands = ai.Decide(SideView.Of(state, Us));
        Assert.True(ai.Evaluations[0].Refused);
        Assert.True(ai.Evaluations[0].Advantage < NationAi.SuicidalAdvantage);
        Assert.Empty(commands.OfType<AssignPlan>());
        Assert.Equal(Maneuver.Disengage, Assert.Single(commands.OfType<SetManeuver>()).Maneuver);

        // Sans point de sortie, pas de repli possible : elle garde sa mission. Une escadre qui défend tient.
        Assert.DoesNotContain(Nation().Decide(SideView.Of(Seen(1, 4, Mission.Engage), Us)).OfType<SetManeuver>(),
            c => c.Maneuver == Maneuver.Disengage);
        var defending = Seen(1, 4, Mission.Defend);
        defending.ExitPoints.Add(new Vec2(-50, 0));
        Assert.Equal("defense-ferme", Assigned(Nation(), defending)!.Plan.Id);
    }

    [Fact]
    public void A_plan_against_the_order_is_not_a_candidate()
    {
        Assert.Null(Assigned(Nation("offensive"), Seen(3, 1, Mission.Defend)));
        Assert.Null(Assigned(Nation(), Seen(2, 2, Mission.Pursue)));
        Assert.All(Nation().Rank(Mission.Defend, 90, contact: true),
            c => Assert.Contains(c.Nature, new[] { PlanNature.Hold, PlanNature.HoldAtAllCosts }));
        // Une mission de patrouille laisse le choix : la doctrine standard va au contact à 70 d'avantage, la prudente tient.
        Assert.Equal(PlanNature.SearchThenAssault, Nation().Rank(Mission.Patrol, 70, contact: true)[0].Nature);
        Assert.Equal(PlanNature.Hold, Nation("prudente").Rank(Mission.Patrol, 70, contact: true)[0].Nature);
    }

    [Fact]
    public void It_evaluates_on_events_not_every_impulse()
    {
        var ai = Nation();
        var state = Seen(2, 2, Mission.Engage);
        var rules = new BattleRules();
        var journal = new BattleJournal();
        rules.Step(state, ai.Decide(SideView.Of(state, Us)), journal);
        Assert.Single(ai.Evaluations);
        for (int i = 0; i < 3; i++)
        {
            var commands = ai.Decide(SideView.Of(state, Us));
            Assert.Empty(commands.OfType<AssignPlan>());
            rules.Step(state, commands, journal);
        }
        // Tant que rien de neuf n'arrive (contact, perte, fin de plan), aucune nouvelle évaluation.
        Assert.All(ai.Evaluations.Skip(1), e => Assert.NotEqual(EvaluationCause.Start, e.Cause));
        Assert.True(ai.Evaluations.Count <= 2, $"{ai.Evaluations.Count} évaluations en 4 impulses");
        Assert.Contains(journal.Events, e => e.Type == "PlanAssigned");
    }

    [Fact]
    public void A_plan_given_by_the_scenario_is_not_replaced()
    {
        var state = Seen(2, 2, Mission.Engage);
        state.Plans[new SquadronId(0)] = new PlanProgress { Plan = TestData.Catalog.Plan("defense-ferme") };
        Assert.Null(Assigned(Nation(), state));
    }

    [Fact]
    public void An_undetected_enemy_changes_nothing_in_the_orders()
    {
        // n° 734 : la couche nation ne lit que la vue du camp.
        var a = Seen(2, 0, Mission.Engage);
        var b = Seen(2, 0, Mission.Engage);
        b.Ships.Add(Ship(20, 1, new Vec2(90000, 90000), "battleship.ref1"));
        var first = Nation().Decide(SideView.Of(a, Us));
        var second = Nation().Decide(SideView.Of(b, Us));
        Assert.Equal(first.Select(c => c.ToString()), second.Select(c => c.ToString()));
    }

    [Fact]
    public void A_battle_played_by_the_nation_layer_is_deterministic()
    {
        var scenario = TestData.Catalog.Scenario(DemoBattle.ScenarioId);
        string Play() => string.Join(";", BattleRunner.Play(ScenarioBuilder.Build(TestData.Catalog, scenario, 7), keepSnapshots: false,
            aiFor: side => NationAi.For(TestData.Catalog, side, "standard")).Journal.Events.Select(e => $"{e.Impulse}:{e.Type}:{e.Source}:{e.Target}"));
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void The_nature_of_each_plan_type_is_read_from_its_bricks()
    {
        var plans = TestData.Catalog.Plans;
        Assert.Equal(PlanNature.Assault, NationAi.NatureOf(plans["assaut"]));
        Assert.Equal(PlanNature.SearchThenAssault, NationAi.NatureOf(plans["recherche-puis-assaut"]));
        Assert.Equal(PlanNature.Hold, NationAi.NatureOf(plans["defense-ferme"]));
        Assert.Equal(PlanNature.Ambush, NationAi.NatureOf(plans["embuscade"]));
        Assert.NotEqual(0, Book.Unknown.Resistance);
    }
}
