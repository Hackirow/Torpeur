namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Plans;
using SpaceOpera.Data;

/// <summary>
/// Sacrifice inutile (n° 2065) : sous 25 d'avantage perçu, un vaisseau seul n'attaque pas et un porteur ne lance ni
/// frappe ni supériorité. Exceptions : tenir à tout prix (n° 1546), et couvrir une alliée en repli.
/// </summary>
public class HopelessAttackTests
{
    private static readonly SideId Us = new(0);
    private static readonly SquadronId First = new(0), Second = new(1);

    private static ShipState Ship(int id, int side, Vec2 pos, string design, int? squadron = null) =>
        ShipBuilder.Create(TestData.Catalog, id, side, squadron ?? side, design, pos, 0);

    private static NationAi Nation() => NationAi.For(TestData.Catalog, Us, "standard");

    /// <summary>Distance d'engagement du porteur : ses bombardiers portent, l'ennemi est hors de portée de tir.</summary>
    private static double CarrierRange => SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "carrier.ref2")])!.Value;

    /// <summary>Une escadre d'un seul vaisseau, et des croiseurs ennemis déjà vus à <paramref name="distance"/>.</summary>
    private static BattleState Alone(string design, int enemies, double distance, Mission mission)
    {
        var ships = new List<ShipState> { Ship(0, 0, Vec2.Zero, design) };
        ships.AddRange(Enumerable.Range(0, enemies).Select(i => Ship(10 + i, 1, new Vec2(distance, i), "cruiser.ref1", squadron: 9)));
        var state = new BattleState
        {
            Seed = 1, Ships = ships, ExitPoints = [new Vec2(-500, 0)],
            Squadrons = [new SquadronState { Id = First, Side = Us, Mission = mission }],
        };
        new BattleRules().Step(state, [], new BattleJournal());
        Assert.Equal(enemies, state.ContactsOf(Us).Tracks.Count);
        // Cible déjà acceptée : sans elle, un porteur ne lance que sa reconnaissance.
        state.Squadrons[0].TargetTrack = 10;
        return state;
    }

    /// <summary>Ajoute une seconde escadre du camp, d'un escorteur, rompue ou non.</summary>
    private static SquadronState AddAlly(BattleState state, bool broken)
    {
        state.Ships.Add(Ship(1, 0, new Vec2(0, 5), "escort.ref1", squadron: 1));
        var ally = new SquadronState { Id = Second, Side = Us, Mission = Mission.Engage, Broken = broken };
        state.Squadrons.Add(ally);
        return ally;
    }

    private static SwarmState InFlight(ShipState carrier, int id, ParasiteRole role, ParasiteMission mission) => new()
    {
        Id = new SwarmId(id), Side = Us, Parasite = carrier.Hangar.First(h => h.Def.Role == role).Def, Count = 2,
        Carrier = carrier.Id, Mission = mission,
        Hex = Hex.FromPlane(new Vec2(50, 0)), LeadHitPoints = 1, ShotsLeft = 1, ImpulsesLeft = 30, Target = new ShipId(10),
    };

    private static IReadOnlyList<ICommand> Decide(NationAi ai, BattleState state) => ai.Decide(SideView.Of(state, Us));

    private static bool Attacks(ICommand command) => command is LaunchParasites l && RecallParasites.IsAttack(l.Mission);

    [Fact]
    public void A_lone_ship_still_refuses_after_its_squadron_took_losses()
    {
        var state = Alone("escort.ref1", 4, 100, Mission.Engage);
        state.Squadrons[0].PointsLost = 100;
        var ai = Nation();
        var decline = Assert.Single(Decide(ai, state).OfType<DeclineAttack>());
        Assert.True(decline.Advantage < NationAi.SuicidalAdvantage && !decline.Parasites);
        Assert.True(ai.Evaluations[0].Refused);
        // Le refus ne s'inscrit qu'une fois, puis le repli se poursuit.
        Assert.Empty(Decide(ai, state).OfType<DeclineAttack>());

        // Déjà rompu, il se désengage : il n'a plus d'attaque à refuser.
        state.Squadrons[0].Broken = true;
        Assert.Empty(Decide(Nation(), state).OfType<DeclineAttack>());
    }

    [Fact]
    public void A_lone_ship_covers_a_retreating_ally_then_refuses_once_it_is_gone()
    {
        var state = Alone("escort.ref1", 4, 100, Mission.Engage);
        AddAlly(state, broken: true);
        var ai = Nation();
        var orders = Decide(ai, state);
        Assert.DoesNotContain(orders.OfType<DeclineAttack>(), d => d.Squadron == First);
        var given = orders.OfType<AssignPlan>().Single(a => a.Squadron == First);
        state.Plans[First] = new PlanProgress { Plan = given.Plan, Step = 0, Scores = given.Scores! };

        // L'alliée est sortie : rien ne justifie plus le sacrifice.
        state.Ships.Single(s => s.Squadron == Second).Status = ShipStatus.Escaped;
        Assert.Contains(Decide(ai, state).OfType<DeclineAttack>(), d => d.Squadron == First);
        Assert.Contains(ai.Evaluations, e => e.Squadron == First && e.Cause == EvaluationCause.AllyGone && e.Refused);
    }

    [Fact]
    public void Two_lone_ships_that_refuse_do_not_cover_each_other()
    {
        var state = Alone("escort.ref1", 6, 100, Mission.Engage);
        AddAlly(state, broken: false);
        var ai = Nation();
        Assert.Equal(2, Decide(ai, state).OfType<DeclineAttack>().Count());
        Assert.Empty(Decide(ai, state).OfType<AssignPlan>());
    }

    [Fact]
    public void A_carrier_facing_hopeless_odds_keeps_its_strike_aboard_but_still_protects_itself()
    {
        // À un contre un, le même porteur frappe : c'est bien le rapport de forces qui le retient.
        Assert.Contains(Decide(Nation(), Alone("carrier.ref2", 1, CarrierRange, Mission.Defend)), Attacks);

        var state = Alone("carrier.ref2", 8, CarrierRange, Mission.Defend);
        var ai = Nation();
        var orders = Decide(ai, state);
        Assert.DoesNotContain(orders, Attacks);
        Assert.Contains(orders.OfType<LaunchParasites>(), l => l.Mission == ParasiteMission.Protect);
        Assert.True(Assert.Single(orders.OfType<DeclineAttack>()).Parasites);
        Assert.Empty(Decide(ai, state).OfType<DeclineAttack>());

        // Le refus passe par les règles et se journalise avec l'avantage perçu et le seuil.
        var journal = new BattleJournal();
        new BattleRules().Step(state, orders, journal);
        var told = Assert.Single(journal.Events, e => e.Type == "StrikeDeclined");
        Assert.True(told.Values[0] < told.Values[1]);
        Assert.Equal(NationAi.SuicidalAdvantage, told.Values[1]);
    }

    [Fact]
    public void Attacking_groups_in_flight_are_recalled_while_protection_and_scouting_go_on()
    {
        var state = Alone("carrier.ref2", 8, CarrierRange, Mission.Defend);
        var carrier = state.Ships[0];
        state.Swarms.Add(InFlight(carrier, 1, ParasiteRole.Bomber, ParasiteMission.Strike));
        state.Swarms.Add(InFlight(carrier, 2, ParasiteRole.Fighter, ParasiteMission.Superiority));
        state.Swarms.Add(InFlight(carrier, 3, ParasiteRole.Fighter, ParasiteMission.Protect));
        state.Swarms.Add(InFlight(carrier, 4, ParasiteRole.Recon, ParasiteMission.Recon));

        var recall = Assert.Single(Decide(Nation(), state).OfType<RecallParasites>());
        Assert.True(recall.AttacksOnly);
        new BattleRules().Step(state, [recall], new BattleJournal());
        Assert.Equal([3, 4], state.Swarms.Where(w => !w.Returning && !w.IsMissile).Select(w => w.Id.Value).Order());
    }

    [Fact]
    public void Holding_at_all_costs_or_covering_a_broken_ally_justifies_the_strike()
    {
        var holding = Alone("carrier.ref2", 8, CarrierRange, Mission.Defend);
        holding.Plans[First] = new PlanProgress
        {
            Plan = new PlanDef("consigne", [new StepDef("s", StepBrick.Hold, [], Order: DefenseOrder.HoldAtAllCosts)]), Step = 0,
        };
        Assert.Contains(Decide(Nation(), holding), Attacks);

        var covering = Alone("carrier.ref2", 8, CarrierRange, Mission.Defend);
        AddAlly(covering, broken: true);
        Assert.Contains(Decide(Nation(), covering), Attacks);
    }

    [Fact]
    public void A_prudent_carrier_caught_within_reach_covers_its_flight_with_its_strike()
    {
        // N° 1804 : à 100 cases, sous les lanceurs des croiseurs (200), le groupe entier couvre la fuite. L'attaque reste
        // refusée, mais la frappe part et celle qui vole n'est pas rappelée.
        var state = Alone("carrier.ref2", 8, 100, Mission.Engage);
        state.Swarms.Add(InFlight(state.Ships[0], 1, ParasiteRole.Bomber, ParasiteMission.Strike));
        var ai = Nation();
        ai.Intel = IntelSheet.From(state.Ships);
        var orders = Decide(ai, state);
        Assert.Contains(orders, Attacks);
        Assert.Empty(orders.OfType<RecallParasites>());
        Assert.DoesNotContain(orders.OfType<DeclineAttack>(), d => d.Parasites);
        Assert.Equal(Maneuver.Disengage, Assert.Single(orders.OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_lone_escort_drops_its_refusal_to_cover_a_carrier_that_flees_under_fire()
    {
        // Samar : le porteur à portée ennemie refuse et fuit, l'escorteur d'une autre escadre couvre sa fuite. Au premier
        // impulse, l'escorteur juge avant que la fuite soit décidée : il refuse, puis se ravise à l'impulse suivant.
        var state = Alone("carrier.ref2", 8, 100, Mission.Engage);
        AddAlly(state, broken: false);
        var ai = Nation();
        ai.Intel = IntelSheet.From(state.Ships);
        Assert.Equal([First, Second], Decide(ai, state).OfType<DeclineAttack>().Select(d => d.Squadron));

        var orders = Decide(ai, state);
        Assert.Empty(orders.OfType<DeclineAttack>());
        Assert.Contains(ai.Evaluations, e => e.Squadron == Second && e.Cause == EvaluationCause.AllyRetreats && !e.Refused);
        Assert.NotEqual(Maneuver.Disengage, orders.OfType<SetManeuver>().Single(m => m.Squadron == Second).Maneuver);
        // Le porteur, lui, ne couvre personne : il continue de fuir.
        Assert.Equal(Maneuver.Disengage, orders.OfType<SetManeuver>().Single(m => m.Squadron == First).Maneuver);
    }

    [Fact]
    public void A_strike_once_held_resumes_only_at_a_clearly_better_advantage()
    {
        // Une seule vraie reprise : 24 retient, 27 retient encore, 35 rend la frappe, et 27 ne la retient plus.
        var held = new List<bool>();
        foreach (int advantage in new[] { 27, 24, 27, 34, 35, 27 })
            held.Add(NationAi.HoldsStrike(advantage, held.LastOrDefault()));
        Assert.Equal([false, true, true, true, false, false], held);
    }

    [Fact]
    public void A_held_strike_stays_aboard_while_the_odds_hover_around_the_threshold()
    {
        // Le même jugement dans une bataille : huit croiseurs, puis deux (avantage 25), puis un seul.
        var ai = Nation();
        Assert.DoesNotContain(Decide(ai, Alone("carrier.ref2", 8, CarrierRange, Mission.Defend)), Attacks);

        var hovering = Alone("carrier.ref2", 2, CarrierRange, Mission.Defend);
        Assert.Contains(Decide(Nation(), hovering), Attacks); // jugé pour la première fois, le même porteur frappe
        var orders = Decide(ai, hovering);
        Assert.DoesNotContain(orders, Attacks);
        Assert.Empty(orders.OfType<DeclineAttack>());

        Assert.Contains(Decide(ai, Alone("carrier.ref2", 1, CarrierRange, Mission.Defend)), Attacks);
    }
}
