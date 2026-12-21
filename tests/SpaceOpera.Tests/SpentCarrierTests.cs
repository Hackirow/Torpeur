namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Porteur attaquant aux soutes de frappe vides (n° 1536) : il se retire au lieu de tenir sa distance.</summary>
public class SpentCarrierTests
{
    private static readonly SideId Us = new(0);

    private static ShipState Ship(int id, int side, Vec2 pos, string design) =>
        ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, 0);

    private static void EmptyStores(ShipState ship, StockKind kind)
    {
        foreach (var m in ship.Components.Where(m => m.Def.EffectsOf<Storage>().Any(e => e.Kind == kind))) m.Stock = 0;
    }

    /// <summary>Une escadre de porteur (et d'escorteurs) en mission <paramref name="mission"/>, ennemi vu à sa distance d'engagement.</summary>
    private static (BattleState State, IReadOnlyList<ICommand> Commands) Situation(Mission mission, Action<ShipState> carrier,
        params string[] escorts)
    {
        var ships = new List<ShipState> { Ship(0, 0, Vec2.Zero, "carrier.ref2") };
        ships.AddRange(escorts.Select((d, i) => Ship(1 + i, 0, new Vec2(0, 1 + i), d)));
        double range = SideAi.CarrierRange([ships[0]])!.Value;
        ships.Add(Ship(9, 1, new Vec2(range, 0), "cruiser.ref1"));
        var sq = new SquadronState { Id = new SquadronId(0), Side = Us, Mission = mission };
        var state = new BattleState { Seed = 1, Ships = ships, Squadrons = [sq], ExitPoints = [new Vec2(-500, 0)] };
        new BattleRules().Step(state, [], new BattleJournal());
        carrier(state.Ships[0]);
        return (state, new SideAi(Us).Decide(SideView.Of(state, Us)));
    }

    [Fact]
    public void A_carrier_with_its_group_ready_is_not_spent()
    {
        var carrier = Ship(0, 0, Vec2.Zero, "carrier.ref2");
        Assert.False(SideAi.IsStrikeSpent(carrier, []));
        Assert.False(SideAi.IsStrikeSpent(Ship(1, 0, Vec2.Zero, "cruiser.ref1"), []));
    }

    [Fact]
    public void Without_ordnance_for_its_bombers_the_carrier_is_spent()
    {
        var carrier = Ship(0, 0, Vec2.Zero, "carrier.ref2");
        EmptyStores(carrier, StockKind.Ordnance);
        Assert.True(SideAi.IsStrikeSpent(carrier, []));
    }

    [Fact]
    public void A_strike_still_in_flight_is_awaited()
    {
        var carrier = Ship(0, 0, Vec2.Zero, "carrier.ref2");
        EmptyStores(carrier, StockKind.Ordnance);
        var bomber = carrier.Hangar.First(h => h.Def.Role == ParasiteRole.Bomber);
        var flight = new SwarmState { Id = new SwarmId(1), Side = Us, Parasite = bomber.Def, Count = 2, Carrier = carrier.Id };
        Assert.False(SideAi.IsStrikeSpent(carrier, [flight]));
    }

    [Fact]
    public void A_lone_spent_attacking_carrier_withdraws()
    {
        var (_, commands) = Situation(Mission.Engage, c => EmptyStores(c, StockKind.Ordnance));
        Assert.Equal(Maneuver.Disengage, Assert.Single(commands.OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_spent_carrier_with_armed_escorts_is_detached_and_the_squadron_fights_on()
    {
        var (_, commands) = Situation(Mission.Engage, c => EmptyStores(c, StockKind.Ordnance), "escort.ref1", "escort.ref1");
        Assert.Equal(0, Assert.Single(commands.OfType<DetachShip>()).Detached.Value);
        Assert.Equal(Maneuver.HoldRange, Assert.Single(commands.OfType<SetManeuver>()).Maneuver);
    }

    [Fact]
    public void A_spent_carrier_that_defends_holds()
    {
        var (_, commands) = Situation(Mission.Defend, c => EmptyStores(c, StockKind.Ordnance));
        Assert.Equal(Maneuver.HoldRange, Assert.Single(commands.OfType<SetManeuver>()).Maneuver);
        Assert.Empty(commands.OfType<DetachShip>());
    }
}
