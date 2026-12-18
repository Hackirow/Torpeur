namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;
using SpaceOpera.Data;

/// <summary>États d'un module (n° 1053-1056) : nominal dans la redondance, endommagé au-delà, détruit, plein ou rien.</summary>
public class ComponentStatesTests
{
    private static ComponentState Component(int volume, int redundancy, bool volatil = false, int stock = 0) => new()
    {
        Def = new ComponentDef("m", volume, 1, 2, 1, volatil, volatil ? [new Storage(StockKind.Ammo, 100)] : [], redundancy),
        Sector = Sector.Port, CellsAlive = volume, CrewPresent = 2, Stock = stock,
    };

    [Fact]
    public void Protection_sets_redundancy_rounded_down_and_defaults_to_none()
    {
        Assert.Equal((0, 1, 2, 3, 6), (ComponentDef.RedundancyOf(3, 0), ComponentDef.RedundancyOf(4, 25), ComponentDef.RedundancyOf(5, 50), ComponentDef.RedundancyOf(4, 75), ComponentDef.RedundancyOf(6, 100)));
        Assert.Equal(0, TestData.Catalog.Component("hyperdrive.heavy").Redundancy);
    }

    [Fact]
    public void A_module_works_fully_inside_its_redundancy_and_not_at_all_beyond()
    {
        var m = Component(4, 1);
        Assert.Equal(100, m.EfficiencyPercent);
        m.CellsAlive = 3;
        m.CrewPresent = 0; // l'équipage manquant ne réduit pas le rendement (n° 1056)
        Assert.True(m.Functional);
        Assert.Equal(100, m.EfficiencyPercent);
        m.CellsAlive = 2;
        Assert.True(m.Damaged);
        Assert.False(m.Functional);
        Assert.Equal(0, m.EfficiencyPercent);
        m.CellsAlive = 0;
        Assert.True(m.Destroyed);
        Assert.False(m.Damaged);
    }

    [Fact]
    public void Crossing_the_redundancy_is_journaled_as_damage()
    {
        var ship = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "cruiser.ref1", Vec2.Zero, 0);
        int index = Array.FindIndex(ship.Components, m => m.Sector == Sector.Port);
        var original = ship.Components[index];
        ship.Components[index] = new ComponentState { Def = original.Def with { Redundancy = 0 }, Sector = Sector.Port, CellsAlive = original.Def.Volume, CrewPresent = original.Def.Crew };
        foreach (var m in ship.Components.Where((m, i) => m.Sector == Sector.Port && i != index)) m.CellsAlive = 0;
        var state = new BattleState { Seed = 1, Ships = [ship] };
        var journal = new BattleJournal();
        var rng = new RngStream(1, DrawPurpose.Damage, 1, 0);
        ship.DestroyedCells[Sector.Port] = 0;
        Damage.DestroyCell(state, ship, Sector.Port, ref rng, journal, default, 0);
        var target = ship.Components[index];
        if (target.CellsAlive > 0) Assert.Contains(journal.Events, e => e.Type == "ComponentDamaged");
        Assert.False(target.Functional);
    }

    [Fact]
    public void A_volatile_module_explodes_when_destroyed_if_it_holds_anything()
    {
        var ship = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "cruiser.ref1", Vec2.Zero, 0);
        int index = Array.FindIndex(ship.Components, m => m.Sector == Sector.Port);
        ship.Components[index] = Component(1, 0, volatil: true, stock: 10);
        foreach (var m in ship.Components.Where((m, i) => m.Sector == Sector.Port && i != index)) m.CellsAlive = 0;
        var journal = new BattleJournal();
        var rng = new RngStream(1, DrawPurpose.Damage, 1, 0);
        Damage.DestroyCell(new BattleState { Seed = 1, Ships = [ship] }, ship, Sector.Port, ref rng, journal, default, 0);
        Assert.True(ship.Components[index].Exploded);
        Assert.Contains(journal.Events, e => e.Type == "Explosion");
    }

    [Fact]
    public void A_damaged_store_gives_nothing()
    {
        var ship = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "cruiser.ref1", Vec2.Zero, 0);
        int total = ship.Components.Where(m => m.Def.EffectsOf<Storage>().Any(s => s.Kind == StockKind.Ammo)).Sum(m => m.Stock);
        foreach (var m in ship.Components.Where(m => m.Def.EffectsOf<Storage>().Any(s => s.Kind == StockKind.Ammo))) m.CellsAlive = m.Def.Volume - m.Def.Redundancy - 1;
        Assert.True(total > 0);
        Assert.False(Fire.TakeStock(ship, StockKind.Ammo, 1));
    }
}
