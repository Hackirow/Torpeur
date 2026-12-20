namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Design;
using SpaceOpera.Data;

/// <summary>Branchement des familles revues sur le moteur : modèle homologué → module à effets typés.</summary>
public class ModuleCompilerTests
{
    private static Catalog C => TestData.Catalog;

    [Fact]
    public void Reference_models_are_in_the_engine_catalog()
    {
        Assert.NotEmpty(C.ModuleModels);
        foreach (var (id, compiled) in C.ModuleModels)
        {
            Assert.Same(compiled.Component, C.Component(id));
            if (compiled.Weapon is { } w) Assert.Same(w, C.Weapon(w.Id));
        }
    }

    [Fact]
    public void Generator_sensor_thruster_and_jammer_reproduce_level_one()
    {
        var reactor = C.Component("reactor.mk1");
        var generator = C.Component("generator.ref");
        Assert.Equal(reactor.EffectsOf<EnergyProduction>().Single().Amount, generator.EffectsOf<EnergyProduction>().Single().Amount);
        Assert.True(generator.Volatile);
        Assert.Equal(10.0, C.Component("sensor.ref").EffectsOf<Sensor>().Single().Strength, 6);
        Assert.Equal(C.Component("thruster.mk1").EffectsOf<Thrust>().Single(), C.Component("thruster.ref").EffectsOf<Thrust>().Single());
        Assert.Equal(0.1, C.Component("jammer.ref").EffectsOf<Jammer>().Single().Evasion, 6);
    }

    [Fact]
    public void Station_drive_reproduces_level_one_and_reads_its_sheet()
    {
        // n° 1063 (base 100, n° 1436) : puissance 100, énergie de rotation 30, masse 20, 1 marin, 3 points par emplacement ; même rotation que stationdrive.mk1.
        var mk1 = C.Component("stationdrive.mk1").EffectsOf<StationDrive>().Single();
        var drive = C.Component("stationdrive.ref");
        Assert.Equal((mk1.Power, mk1.Energy), (drive.EffectsOf<StationDrive>().Single().Power, drive.EffectsOf<StationDrive>().Single().Energy));
        Assert.Equal((2, 40.0, 2, 6, false), (drive.Volume, drive.Mass, drive.Crew, drive.Points, drive.Volatile));
        // Vivacité (n° 1061) : sixième de tour plus court contre plus d'énergie, énergie au double.
        var family = C.ModuleFamilies.Family("stationdrive");
        var lively = ModuleDesigner.Compute(family, new ModuleDesign("stationdrive", "Vif", 2, new Dictionary<string, int> { ["vivacity"] = 2 }));
        Assert.Equal((300.0, 120.0), (lively.Line("power")!.Total!.Value, lively.Line("energy")!.Total!.Value));
    }

    [Fact]
    public void Deflector_and_stores_follow_their_sheet()
    {
        var shield = C.Component("deflector.ref").EffectsOf<Shield>().Single();
        Assert.Equal((100, 20, 30), (shield.Stock, shield.Regen, shield.Energy));
        // Capacité de la fiche, sans sécurité depuis la redondance commune (n° 1055, 1065).
        Assert.Equal(new Storage(StockKind.Ammo, 1000), C.Component("rack.ammo.ref").EffectsOf<Storage>().Single());
        Assert.Equal(new Storage(StockKind.Ordnance, 100), C.Component("rack.ref").EffectsOf<Storage>().Single());
        Assert.Equal(new Storage(StockKind.Rations, 100), C.Component("store.rations.ref").EffectsOf<Storage>().Single());
        Assert.Equal(new Storage(StockKind.Kits, 100), C.Component("store.kits.ref").EffectsOf<Storage>().Single());
        Assert.Equal(StockKind.Fuel, C.Component("tank.ref").EffectsOf<Storage>().Single().Kind);
        Assert.True(C.Component("rack.ref").Volatile);
        Assert.True(C.Component("rack.ammo.ref").Volatile); // Rack : contenus explosifs (n° 1026)
        Assert.False(C.Component("store.rations.ref").Volatile);
    }

    [Fact]
    public void Cannon_gets_a_weapon_from_calibre_and_mounts()
    {
        var w = C.Weapon(ModuleCompiler.WeaponIdOf("cannon.heavy.ref"));
        // Calibre 4, 1 affût : perturbation 20c, pénétration 10c (base 100), destruction c en cases (n° 1438), portée 20c (n° 890), munition c par coup (n° 884).
        Assert.Equal((WeaponFamily.Cannon, 80, 40, 4, 80.0, 1, 4), (w.Family, w.ShieldDisruption, w.Penetration, w.HullDestruction, w.Range, w.ShotsPerImpulse, w.AmmoPerShot));
        Assert.Equal(0.6, w.Accuracy, 6);
        Assert.True(w.CanIntercept); // n° 916
        Assert.Equal(3, C.Weapon(ModuleCompiler.WeaponIdOf("cannon.light.ref")).ShotsPerImpulse);
    }

    [Fact]
    public void Unplugged_family_and_invalid_design_are_refused()
    {
        var launcher = C.ModuleFamilies.Family("launcher");
        Assert.Throws<CatalogException>(() => ModuleCompiler.Compile(new ModuleModel("launcher.x", ModuleDesigner.Default(launcher)), launcher));
        var cannon = C.ModuleFamilies.Family("cannon");
        var tooSmall = ModuleDesigner.Default(cannon) with { Size = 1, Dimensions = new Dictionary<string, int> { ["calibre"] = 8, ["mounts"] = 4 } };
        Assert.Throws<CatalogException>(() => ModuleCompiler.Compile(new ModuleModel("cannon.x", tooSmall), cannon));
    }

    [Fact]
    public void Model_id_colliding_with_level_one_is_refused()
    {
        var models = CatalogLoader.LoadModuleModels("""{ "models": [ { "id": "reactor.mk1", "family": "generator", "size": 2 } ] }""");
        var modules = new Dictionary<string, ComponentDef>(C.Components, StringComparer.Ordinal);
        var weapons = new Dictionary<string, WeaponDef>(C.Weapons, StringComparer.Ordinal);
        var ex = Assert.Throws<CatalogException>(() => CatalogLoader.CompileModels(models, C.ModuleFamilies, modules, weapons));
        Assert.Contains(ex.Errors, e => e.Contains("reactor.mk1"));
    }

    [Fact]
    public void A_class_built_with_reference_models_validates()
    {
        // Les modèles dont l'effet reproduit le niveau 1 se substituent sans erreur de conception.
        var swap = new Dictionary<string, string>
        {
            ["reactor.mk1"] = "generator.ref", ["thruster.mk1"] = "thruster.ref", ["sensors.mk1"] = "sensor.ref", ["jammer.mk1"] = "jammer.ref",
        };
        var cruiser = C.Designs["cruiser.ref1"];
        var sectors = cruiser.Sectors.ToDictionary(s => s.Key, s => s.Value with
        {
            Components = s.Value.Components.Select(p => swap.TryGetValue(p.ComponentId, out var id) ? p with { ComponentId = id } : p).ToList(),
        });
        var design = cruiser with { Id = "cruiser.models", Sectors = sectors };
        Assert.Empty(DesignValidator.Validate(design, C));
        Assert.Equal(DesignStats.Compute(cruiser, C).EnergyProduced, DesignStats.Compute(design, C).EnergyProduced);
    }

    [Fact]
    public void Protection_cells_become_volume_points_and_redundancy()
    {
        // n° 1065 : générateur de 4 emplacements à 50 % = 6 cases dont 2 encaissées, points et masse en proportion.
        var family = C.ModuleFamilies.Family("generator");
        var design = ModuleDesigner.Default(family) with
        {
            Size = 4, Dimensions = new Dictionary<string, int> { [ModuleDesigner.Protection] = 2 },
        };
        var plain = ModuleCompiler.Compile(new ModuleModel("g.plain", design with { Dimensions = null }), family).Component;
        var guarded = ModuleCompiler.Compile(new ModuleModel("g.guarded", design), family).Component;
        Assert.Equal((4, 0), (plain.Volume, plain.Redundancy));
        Assert.Equal((6, 2), (guarded.Volume, guarded.Redundancy));
        Assert.Equal(plain.Points * 6 / 4, guarded.Points);
        Assert.Equal(plain.Mass * 6 / 4, guarded.Mass, 6);
        Assert.Equal(plain.EffectsOf<EnergyProduction>().Single(), guarded.EffectsOf<EnergyProduction>().Single());
    }
}
