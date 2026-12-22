namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Plans;
using SpaceOpera.Data;

/// <summary>
/// Porteur à sec selon le tempérament (n° 1544), groupe en vol (n° 1545), consignes du défenseur (n° 1546) et goût du
/// risque en trois couches (n° 1547) ; porteur prudent surpris à portée (n° 1804).
/// </summary>
public class CarrierAndDefenseOrderTests
{
    private static readonly SideId Us = new(0);

    private static ShipState Ship(int id, int side, Vec2 pos, string design) =>
        ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, 0);

    private static void EmptyStores(ShipState ship, StockKind kind)
    {
        foreach (var m in ship.Components.Where(m => m.Def.EffectsOf<Storage>().Any(e => e.Kind == kind))) m.Stock = 0;
    }

    /// <summary>Une escadre (le premier modèle en tête) et un croiseur ennemi vu à <paramref name="distance"/>.</summary>
    private static (BattleState State, SquadronState Squadron) Situation(Mission mission, double distance, Temperament temperament,
        params string[] designs)
    {
        var ships = designs.Select((d, i) => Ship(i, 0, new Vec2(0, i), d)).ToList();
        ships.Add(Ship(9, 1, new Vec2(distance, 0), "cruiser.ref1"));
        var sq = new SquadronState { Id = new SquadronId(0), Side = Us, Mission = mission, Commander = new Commander(Temperament: temperament) };
        var state = new BattleState { Seed = 1, Ships = ships, Squadrons = [sq], ExitPoints = [new Vec2(-500, 0)] };
        new BattleRules().Step(state, [], new BattleJournal());
        return (state, sq);
    }

    private const string StationDesign = "bastion.ref1";

    private static IReadOnlyList<ICommand> Decide(BattleState state) => new SideAi(Us).Decide(SideView.Of(state, Us));

    private static void Order(BattleState state, DefenseOrder order) =>
        state.Plans[new SquadronId(0)] = new PlanProgress { Plan = new PlanDef("consigne", [new StepDef("s", StepBrick.Hold, [], Order: order)]), Step = 0 };

    [Fact]
    public void A_bold_spent_carrier_with_guns_closes_in_and_a_prudent_one_withdraws()
    {
        double range = SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "carrier.ref2")])!.Value;
        var (bold, _) = Situation(Mission.Engage, range, Temperament.Bold, "carrier.ref2");
        EmptyStores(bold.Ships[0], StockKind.Ordnance);
        Assert.True(SideAi.HasDirectFire(bold.Ships[0]));
        Assert.Equal(Maneuver.Close, Assert.Single(Decide(bold).OfType<SetManeuver>()).Maneuver);

        var (prudent, _) = Situation(Mission.Engage, range, Temperament.Prudent, "carrier.ref2");
        EmptyStores(prudent.Ships[0], StockKind.Ordnance);
        Assert.Equal(Maneuver.Disengage, Assert.Single(Decide(prudent).OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_bold_spent_carrier_without_usable_guns_withdraws()
    {
        double range = SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "carrier.ref2")])!.Value;
        var (state, _) = Situation(Mission.Engage, range, Temperament.Bold, "carrier.ref2");
        EmptyStores(state.Ships[0], StockKind.Ordnance);
        EmptyStores(state.Ships[0], StockKind.Ammo);
        Assert.False(SideAi.HasDirectFire(state.Ships[0]));
        Assert.Equal(Maneuver.Disengage, Assert.Single(Decide(state).OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_carrier_with_a_group_in_flight_is_neither_detached_nor_spent()
    {
        double range = SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "carrier.ref2")])!.Value;
        var (state, _) = Situation(Mission.Engage, range, Temperament.Prudent, "carrier.ref2", "escort.ref1", "escort.ref1");
        var carrier = state.Ships[0];
        EmptyStores(carrier, StockKind.Ordnance);
        var fighters = carrier.Hangar.First(h => h.Def.Role == ParasiteRole.Fighter);
        state.Swarms.Add(new SwarmState { Id = new SwarmId(1), Side = Us, Parasite = fighters.Def, Count = 2, Carrier = carrier.Id });
        Assert.False(SideAi.IsStrikeSpent(carrier, state.Swarms));
        Assert.Empty(Decide(state).OfType<DetachShip>());
    }

    [Fact]
    public void A_prudent_carrier_recalls_its_group_before_breaking_off()
    {
        double range = SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "carrier.ref2")])!.Value;
        // L'ennemi a refermé sous les trois quarts de la distance : la prudente rompt (n° 1650).
        var (state, _) = Situation(Mission.Engage, range * 0.6, Temperament.Prudent, "carrier.ref2");
        var carrier = state.Ships[0];
        var fighters = carrier.Hangar.First(h => h.Def.Role == ParasiteRole.Fighter);
        state.Swarms.Add(new SwarmState { Id = new SwarmId(7), Side = Us, Parasite = fighters.Def, Count = 2, Carrier = carrier.Id });
        var ai = new SideAi(Us);
        var first = ai.Decide(SideView.Of(state, Us));
        Assert.Equal(carrier.Id, Assert.Single(first.OfType<RecallParasites>()).Target);
        Assert.DoesNotContain(first.OfType<SetManeuver>(), m => m.Maneuver == Maneuver.Disengage);
        Assert.Empty(first.OfType<LaunchParasites>());

        // Le rappel passe par les règles et se journalise ; l'essaim rentré, la prudente rompt.
        var journal = new BattleJournal();
        new BattleRules().Step(state, first, journal);
        Assert.Contains(journal.Events, e => e.Type == "ParasitesRecalled");
        Assert.DoesNotContain(state.Swarms, w => w.Id == new SwarmId(7) && !w.Returning); // rentré, ou déjà apponté
        state.Swarms.Clear();
        Assert.Equal(Maneuver.Disengage, Assert.Single(ai.Decide(SideView.Of(state, Us)).OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_prudent_carrier_caught_within_enemy_reach_launches_its_group_to_cover_its_flight()
    {
        // N° 1804 : le croiseur est à 100 cases, sous ses lanceurs (200) ; le porteur ne peut plus tenir sa distance.
        // Pas de rappel : il rompt et lance tout son groupe, les chasseurs en couverture.
        var (state, _) = Situation(Mission.Engage, 100, Temperament.Prudent, "carrier.ref2");
        var carrier = state.Ships[0];
        var fighters = carrier.Hangar.First(h => h.Def.Role == ParasiteRole.Fighter);
        state.Swarms.Add(new SwarmState { Id = new SwarmId(7), Side = Us, Parasite = fighters.Def, Count = 2, Carrier = carrier.Id });
        var ai = new SideAi(Us) { Intel = IntelSheet.From(state.Ships) };
        var orders = ai.Decide(SideView.Of(state, Us));
        Assert.Empty(orders.OfType<RecallParasites>());
        Assert.Equal(Maneuver.Disengage, Assert.Single(orders.OfType<SetManeuver>()).Maneuver);
        var launches = orders.OfType<LaunchParasites>().ToList();
        Assert.NotEmpty(launches);
        Assert.DoesNotContain(launches, l => l.Mission == ParasiteMission.Superiority);

        // L'impulse suivant, la fuite continue et le reste du groupe peut encore sortir.
        var later = ai.Decide(SideView.Of(state, Us));
        Assert.Empty(later.OfType<RecallParasites>());
        Assert.NotEmpty(later.OfType<LaunchParasites>());
    }

    [Fact]
    public void A_bold_carrier_holds_where_a_prudent_one_breaks_off()
    {
        double range = SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "carrier.ref2")])!.Value;
        var (bold, _) = Situation(Mission.Engage, range * 0.6, Temperament.Bold, "carrier.ref2");
        Assert.Equal(Maneuver.HoldRange, Assert.Single(Decide(bold).OfType<SetManeuver>()).Maneuver);
        var (prudent, _) = Situation(Mission.Engage, range * 0.6, Temperament.Prudent, "carrier.ref2");
        Assert.Equal(Maneuver.Disengage, Assert.Single(Decide(prudent).OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void Within_its_strike_radius_a_carrier_of_either_temperament_holds_beyond_the_enemy_reach()
    {
        // N° 1659 : rayon du bombardier 400 cases, lanceurs du croiseur 200 ; le porteur peut se tenir à 220 (n° 1658),
        // la prudente ne rompt donc pas au contact (la rupture hors d'atteinte ne joue plus au même niveau technologique).
        double range = SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "carrier.ref2")])!.Value;
        var (prudent, _) = Situation(Mission.Engage, range, Temperament.Prudent, "carrier.ref2");
        var ai = new SideAi(Us) { Intel = IntelSheet.From(prudent.Ships) };
        var known = prudent.ContactsOf(Us).Tracks.Single();
        Assert.Equal(200, ai.Intel.ReachOf(known));
        Assert.Equal(Maneuver.HoldRange, Assert.Single(ai.Decide(SideView.Of(prudent, Us)).OfType<SetManeuver>()).Maneuver);

        var (bold, _) = Situation(Mission.Engage, range, Temperament.Bold, "carrier.ref2");
        var boldAi = new SideAi(Us) { Intel = IntelSheet.From(bold.Ships) };
        Assert.Equal(Maneuver.HoldRange, Assert.Single(boldAi.Decide(SideView.Of(bold, Us)).OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void Against_a_short_reach_enemy_the_carrier_keeps_its_nominal_distance()
    {
        double range = SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "carrier.ref2")])!.Value;
        var ships = new List<ShipState> { Ship(0, 0, Vec2.Zero, "carrier.ref2"), Ship(9, 1, new Vec2(range, 0), "carrier.ref2") };
        var sq = new SquadronState { Id = new SquadronId(0), Side = Us, Mission = Mission.Engage };
        var state = new BattleState { Seed = 1, Ships = ships, Squadrons = [sq], ExitPoints = [new Vec2(-500, 0)] };
        new BattleRules().Step(state, [], new BattleJournal());
        var ai = new SideAi(Us) { Intel = IntelSheet.From(state.Ships) };
        Assert.Equal(Maneuver.HoldRange, Assert.Single(ai.Decide(SideView.Of(state, Us)).OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_contact_only_detected_tells_nothing_about_its_reach()
    {
        var sheet = IntelSheet.From([Ship(9, 1, Vec2.Zero, "cruiser.ref1")]);
        Assert.Null(sheet.ReachOf(new Contact { TrackId = 9, BestLevel = ContactLevel.Detected, DesignId = "cruiser.ref1" }));
        Assert.Equal(200, sheet.ReachOf(new Contact { TrackId = 9, BestLevel = ContactLevel.Classified, Hull = HullCategory.Cruiser }));
    }

    [Fact]
    public void An_outpost_flees_as_soon_as_it_sees_the_enemy()
    {
        var (state, _) = Situation(Mission.Defend, 300, Temperament.Bold, "escort.ref1", "escort.ref1");
        Order(state, DefenseOrder.Outpost);
        Assert.Equal(Maneuver.Disengage, Assert.Single(Decide(state).OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_harassing_squadron_holds_its_range_then_breaks_off_when_the_enemy_closes()
    {
        double reach = SideAi.OuterRange(Ship(0, 0, Vec2.Zero, "cruiser.ref1")) * SideAi.PreferredRangeShare;
        var (far, _) = Situation(Mission.Defend, reach, Temperament.Prudent, "cruiser.ref1");
        Order(far, DefenseOrder.Harass);
        Assert.Equal(Maneuver.HoldRange, Assert.Single(Decide(far).OfType<SetManeuver>()).Maneuver);

        var (near, _) = Situation(Mission.Defend, reach * 0.3, Temperament.Prudent, "cruiser.ref1");
        Order(near, DefenseOrder.Harass);
        Assert.Equal(Maneuver.Disengage, Assert.Single(Decide(near).OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_harassing_station_keeps_its_position_instead_of_breaking_off()
    {
        var (state, _) = Situation(Mission.Defend, 30, Temperament.Prudent, StationDesign);
        Order(state, DefenseOrder.Harass);
        Assert.DoesNotContain(Decide(state).OfType<SetManeuver>(), m => m.Maneuver == Maneuver.Disengage);
    }

    [Fact]
    public void Holding_at_all_costs_a_broken_squadron_stays_until_it_routs()
    {
        var (state, sq) = Situation(Mission.Defend, 300, Temperament.Prudent, "cruiser.ref1", "cruiser.ref1");
        Order(state, DefenseOrder.HoldAtAllCosts);
        sq.Broken = true;
        sq.Maneuver = Maneuver.Disengage;
        Assert.Equal(Maneuver.HoldRange, Assert.Single(Decide(state).OfType<SetManeuver>()).Maneuver);

        sq.CohesionCost = 100; // Cohésion 0 : débandade
        Assert.DoesNotContain(Decide(state).OfType<SetManeuver>(), m => m.Maneuver != Maneuver.Disengage);
    }

    [Fact]
    public void Defense_orders_are_loaded_as_plan_types()
    {
        var plans = TestData.Catalog.Plans;
        Assert.Equal(DefenseOrder.HoldAtAllCosts, plans["tenir-a-tout-prix"].Steps[0].Order);
        Assert.Equal(DefenseOrder.Harass, plans["harcelement"].Steps[0].Order);
        Assert.Equal(DefenseOrder.Outpost, plans["poste-avance"].Steps[0].Order);
        Assert.Equal(PlanNature.Hold, NationAi.NatureOf(plans["poste-avance"])); // le poste avancé n'est pas une consigne de choix
    }

    [Fact]
    public void Risk_appetite_adds_the_nation_the_culture_and_the_person_and_the_posture_reads_the_total()
    {
        var standard = OpponentProfile.From(TestData.Catalog.Doctrines["standard"]);
        Assert.Equal(new RiskLayers(55, 0, 10), standard.LayersFor(Temperament.Bold));
        Assert.Equal(Posture.Aggressive, standard.For(Temperament.Bold).Posture);
        Assert.Equal(Posture.Balanced, standard.For(Temperament.Prudent).Posture);
        Assert.Equal(55, standard.For(Temperament.Prudent).LossWeight);

        var cautiousCulture = standard with { CultureOffset = -20 };
        Assert.Equal(Posture.Cautious, cautiousCulture.For(Temperament.Prudent).Posture);
        Assert.Equal(25, cautiousCulture.LayersFor(Temperament.Prudent).Total);
    }
}

/// <summary>Consignes de défense dans les doctrines (n° 1625) : la couche nation les choisit selon l'avantage perçu.</summary>
public class DefenseOrderChoiceTests
{
    private static NationAi Nation(string doctrine) => NationAi.For(TestData.Catalog, new SideId(0), doctrine);

    [Fact]
    public void The_prudente_harasses_when_much_weaker_and_holds_firm_at_even_odds()
    {
        Assert.Equal("harcelement", Nation("prudente").Rank(Mission.Defend, 20, contact: true)[0].PlanId);
        Assert.Equal("defense-ferme", Nation("prudente").Rank(Mission.Defend, 50, contact: true)[0].PlanId);
    }

    [Fact]
    public void The_standard_holds_at_all_costs_when_much_stronger_and_holds_firm_at_even_odds()
    {
        Assert.Equal("tenir-a-tout-prix", Nation("standard").Rank(Mission.Defend, 80, contact: true)[0].PlanId);
        Assert.Equal("defense-ferme", Nation("standard").Rank(Mission.Defend, 50, contact: true)[0].PlanId);
    }

    [Fact]
    public void Defense_orders_have_their_own_nature()
    {
        var plans = TestData.Catalog.Plans;
        Assert.Equal(PlanNature.Harass, NationAi.NatureOf(plans["harcelement"]));
        Assert.Equal(PlanNature.HoldAtAllCosts, NationAi.NatureOf(plans["tenir-a-tout-prix"]));
    }
}
