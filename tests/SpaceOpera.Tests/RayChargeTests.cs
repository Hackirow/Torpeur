namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Rayon à charge (n° 922, 925-930) : charge par impulse, décharge complète, dégâts par unité de charge.</summary>
public class RayChargeTests
{
    private static Catalog C => TestData.Catalog;
    private static WeaponDef Ray => C.Weapon(ModuleCompiler.WeaponIdOf("ray.ref"));

    /// <summary>Escorteur dont les rayons de niveau 1 sont remplacés par le rayon de référence revu.</summary>
    private static ShipState Escort(int id, int side, Vec2 position)
    {
        var ship = ShipBuilder.Create(C, id, side, side, "escort.ref1", position, 0);
        var def = C.Component("ray.ref");
        for (int i = 0; i < ship.Components.Length; i++)
            if (ship.Components[i].Weapon?.Family == WeaponFamily.Ray)
            {
                var old = ship.Components[i];
                ship.Components[i] = new ComponentState
                {
                    Def = def, Sector = old.Sector, Mount = old.Mount, Weapon = Ray, CellsAlive = def.Volume, CrewPresent = def.Crew,
                };
            }
        return ship;
    }

    [Fact]
    public void Reference_ray_compiles_to_a_charged_weapon()
    {
        // n° 932 par emplacement : accumulation 10, transformation 5 ; 2 emplacements. Par unité : 10/10/2 en base 100 (n° 928, 1436), portée 60 (n° 924).
        Assert.True(Ray.IsCharged);
        Assert.Equal(new RayCharge(20, 10), Ray.Charge);
        Assert.Equal((10, 10, 2, 60.0), (Ray.ShieldDisruption, Ray.Penetration, Ray.HullDestruction, Ray.Range));
        Assert.Equal(100, C.Component("ray.ref").EnergyDemand); // transformation × consommation (n° 927)
        Assert.True(Ray.CanIntercept);
    }

    [Fact]
    public void Discharge_scales_with_charge_and_halves_at_sixty()
    {
        var close = Fire.Discharge(Ray, 20, 0);
        Assert.Equal((200, 200, 40), (close.ShieldDisruption, close.Penetration, close.HullDestruction));
        var far = Fire.Discharge(Ray, 20, 60);
        Assert.Equal((100, 100, 20), (far.ShieldDisruption, far.Penetration, far.HullDestruction));
        Assert.Equal(0, Fire.Discharge(Ray, 20, 120).HullDestruction);
    }

    [Fact]
    public void Served_ray_charges_up_to_its_accumulation()
    {
        var ship = Escort(0, 0, Vec2.Zero);
        var state = new BattleState { Seed = 1, Ships = [ship] };
        var ray = ship.Components.First(m => m.Weapon?.IsCharged == true);
        ray.Powered = true;
        Upkeep.Apply(state, new BattleJournal());
        Assert.Equal(10, ray.Charge);
        Upkeep.Apply(state, new BattleJournal());
        Upkeep.Apply(state, new BattleJournal());
        Assert.Equal(20, ray.Charge);
        ray.Powered = false;
        ray.Charge = 0;
        Upkeep.Apply(state, new BattleJournal());
        Assert.Equal(0, ray.Charge);
    }

    [Fact]
    public void Ray_fires_its_full_charge_once_charged()
    {
        var a = Escort(0, 0, Vec2.Zero);
        var b = ShipBuilder.Create(C, 1, 1, 1, "patrol.ref2", new Vec2(0, -30), 0);
        var state = new BattleState { Seed = 3, Ships = [a, b] };
        var rules = new BattleRules();
        var journal = new BattleJournal();
        for (int i = 0; i < 8 && rules.Step(state, [], journal) is null; i++) { }
        var rayIndices = Enumerable.Range(0, a.Components.Length).Where(i => a.Components[i].Weapon?.IsCharged == true).ToHashSet();
        var shots = journal.Events.Where(e => e.Type is "Hit" or "Miss" && e.Source == 0 && rayIndices.Contains((int)e.Values[0])).ToList();
        Assert.NotEmpty(shots);
        // Doctrine par défaut : pleine charge, toujours 20 unités déchargées.
        Assert.All(shots, e => Assert.Equal(20, (int)e.Values[2]));
    }

    [Fact]
    public void Doctrine_sets_the_ray_fire_rhythm()
    {
        var doctrines = CatalogLoader.LoadDoctrines("""
            { "doctrines": [ { "id": "d", "energyPriority": ["Thrust"], "interceptSharePercent": 34, "riskAcceptedPercent": 50,
              "posture": "Balanced", "rayFirePercent": 50 } ] }
            """);
        Assert.Equal(50, doctrines["d"].RayFirePercent);
        Assert.Throws<CatalogException>(() => CatalogLoader.LoadDoctrines("""
            { "doctrines": [ { "id": "d", "energyPriority": ["Thrust"], "interceptSharePercent": 34, "riskAcceptedPercent": 50,
              "posture": "Balanced", "rayFirePercent": 0 } ] }
            """));
    }
}
