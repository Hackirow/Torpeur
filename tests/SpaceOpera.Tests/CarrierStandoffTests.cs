namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Porteur (n° 1461) : il tient sa distance au rayon d'action de ses parasites et rompt devant une approche.</summary>
public class CarrierStandoffTests
{
    private static readonly SideId Us = new(0);

    private static ShipState Ship(int id, int side, Vec2 pos, string design) =>
        ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, 0);

    /// <summary>Un porteur (ou un croiseur) en mission d'engagement, qui a vu un croiseur à <paramref name="distance"/>.</summary>
    private static (BattleState State, IReadOnlyList<ICommand> Commands) Facing(double distance, Temperament temperament,
        string design = "carrier.ref2", Mission mission = Mission.Engage)
    {
        var sq = new SquadronState { Id = new SquadronId(0), Side = Us, Mission = mission, Commander = new Commander(Temperament: temperament) };
        var state = new BattleState
        {
            Seed = 1, Ships = [Ship(0, 0, Vec2.Zero, design), Ship(9, 1, new Vec2(distance, 0), "cruiser.ref1")], Squadrons = [sq],
            ExitPoints = [new Vec2(-500, 0)],
        };
        new BattleRules().Step(state, [], new BattleJournal());
        Assert.NotNull(state.ContactsOf(Us).Find(9));
        return (state, new SideAi(Us).Decide(SideView.Of(state, Us)));
    }

    private static double Range => SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "carrier.ref2")])!.Value;

    [Fact]
    public void The_engagement_range_of_a_carrier_is_the_reach_of_its_strike_group()
    {
        var bomber = TestData.Catalog.Parasite("bomber.mk1");
        Assert.Equal(bomber.Speed * bomber.EnduranceImpulses / 2 * SideAi.CarrierStandoffShare, Range, 6);
        Assert.Null(SideAi.CarrierRange([Ship(0, 0, Vec2.Zero, "cruiser.ref1")]));
    }

    /// <summary>Cap de poussée du vaisseau 0 une fois l'ordre de tenir la distance accepté par l'escadre.</summary>
    private static double ThrustHeading(double distance, string design = "carrier.ref2")
    {
        var (state, _) = Facing(distance, Temperament.Prudent, design);
        state.Squadrons[0].TargetTrack = 9;
        state.Squadrons[0].Maneuver = Maneuver.HoldRange;
        var thrust = new SideAi(Us).Decide(SideView.Of(state, Us)).OfType<SetThrust>().Single(t => t.Target.Value == 0);
        Assert.True(thrust.Throttle > 0);
        return thrust.Heading;
    }

    [Fact]
    public void A_carrier_opens_the_range_when_the_enemy_is_inside_it_and_closes_when_he_is_beyond()
    {
        Assert.Equal(Maneuver.HoldRange, Assert.Single(Facing(Range * 0.8, Temperament.Prudent).Commands.OfType<SetManeuver>()).Maneuver);
        // À 0,8 de sa distance le porteur s'éloigne (cap vers −X) ; à 1,5 il se rapproche (cap vers +X).
        Assert.True(Math.Cos(ThrustHeading(Range * 0.8)) < 0);
        Assert.True(Math.Cos(ThrustHeading(Range * 1.5)) > 0);
    }

    [Fact]
    public void A_cruiser_at_the_same_distance_closes_instead()
    {
        Assert.True(Math.Cos(ThrustHeading(Range * 0.8, "cruiser.ref1")) > 0);
    }

    [Fact]
    public void A_prudent_carrier_breaks_off_at_half_its_range_and_a_bold_one_at_a_quarter()
    {
        double between = Range * (SideAi.CarrierBreakSharePrudent + SideAi.CarrierBreakShareBold) / 2;
        Assert.Equal(Maneuver.Disengage, Assert.Single(Facing(between, Temperament.Prudent).Commands.OfType<SetManeuver>()).Maneuver);
        Assert.Equal(Maneuver.HoldRange, Assert.Single(Facing(between, Temperament.Bold).Commands.OfType<SetManeuver>()).Maneuver);
        double inside = Range * SideAi.CarrierBreakShareBold * 0.8;
        Assert.Equal(Maneuver.Disengage, Assert.Single(Facing(inside, Temperament.Bold).Commands.OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void Once_broken_off_the_carrier_does_not_come_back()
    {
        var (state, _) = Facing(Range * 0.3, Temperament.Prudent);
        var ai = new SideAi(Us);
        Assert.Equal(Maneuver.Disengage, Assert.Single(ai.Decide(SideView.Of(state, Us)).OfType<SetManeuver>()).Maneuver);
        // L'ennemi s'éloigne au-delà de la distance d'engagement : la rupture tient.
        state.ContactsOf(Us).Find(9)!.LastHex = Hex.FromPlane(new Vec2(Range * 2, 0));
        Assert.Equal(Maneuver.Disengage, Assert.Single(ai.Decide(SideView.Of(state, Us)).OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_carrier_ordered_to_pursue_keeps_closing()
    {
        var pursuing = Facing(Range * 0.3, Temperament.Prudent, mission: Mission.Pursue);
        Assert.Equal(Maneuver.Close, Assert.Single(pursuing.Commands.OfType<SetManeuver>()).Maneuver);
    }
}
