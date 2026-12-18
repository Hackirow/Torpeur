namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Design;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Famille maintenance (n° 1035-1046) : fiches de l'Atelier et du chantier, Atelier revu au combat.</summary>
public class WorkshopTests
{
    private static Catalog C => TestData.Catalog;
    private static ModuleFamilyDef Family(string id) => C.ModuleFamilies.Family(id);

    private static ModuleDesign Design(string family, int size, (string Id, int Value)[]? sliders = null, (string Id, int Value)[]? dims = null) =>
        new(family, family, size, (sliders ?? []).ToDictionary(s => s.Id, s => s.Value), null,
            Dimensions: (dims ?? []).ToDictionary(d => d.Id, d => d.Value));

    [Fact]
    public void Workshop_sheet_follows_the_review()
    {
        // n° 1045 par emplacement : 5 modules suivis, 1 case par impulse, 1 pièce par case ; flux = cadence × consommation (n° 1040).
        var sheet = ModuleDesigner.Compute(Family("workshop"), Design("workshop", 2));
        Assert.Empty(sheet.Issues);
        Assert.Equal((10.0, 2.0, 1.0, 2.0), (sheet.Line("upkeep")!.Total!.Value, sheet.Line("cadence")!.Total!.Value,
            sheet.Line("consumption")!.Total!.Value, sheet.Line("flow")!.Total!.Value));
        // Cran lourd vers la cadence (n° 1041) : plus de cases par impulse contre plus de kits par case.
        var fast = ModuleDesigner.Compute(Family("workshop"), Design("workshop", 2, [("pace", 2)]));
        Assert.Equal((3.0, 1.5, 4.5), (fast.Line("cadence")!.Total!.Value, fast.Line("consumption")!.Total!.Value, fast.Line("flow")!.Total!.Value));
        Assert.Equal("légère", ModuleDesigner.OptionLabel(Family("workshop").Dimensions![0], sheet.Design));
    }

    [Fact]
    public void Yard_specialty_multiplies_its_own_work()
    {
        // n° 1044 : × 1,5 dans sa spécialité, × 0,5 ailleurs ; n° 1045 : capacité 2, cadence 2 par jour, 4 marins et 1 spécialiste.
        var repair = ModuleDesigner.Compute(Family("yard"), Design("yard", 1));
        Assert.Equal((2.0, 3.0, 1.0, 1.0), (repair.Line("capacity")!.Total!.Value, repair.Line("repairRate")!.Total!.Value,
            repair.Line("assemblyRate")!.Total!.Value, repair.Line("refitRate")!.Total!.Value));
        Assert.Equal((4, 1), (repair.Sailors, repair.Specialists));
        var refit = ModuleDesigner.Compute(Family("yard"), Design("yard", 1, dims: [("specialty", 2)]));
        Assert.Equal((1.0, 3.0), (refit.Line("repairRate")!.Total!.Value, refit.Line("refitRate")!.Total!.Value));
        Assert.NotEmpty(ModuleDesigner.Compute(Family("yard"), Design("yard", 1, dims: [("specialty", 3)])).Issues);
        Assert.Throws<CatalogException>(() => ModuleCompiler.Compile(new ModuleModel("y", Design("yard", 1)), Family("yard")));
    }

    [Fact]
    public void Reference_workshop_compiles_to_a_light_repair_effect()
    {
        var effect = C.Component("workshop.ref").EffectsOf<Workshop>().Single();
        Assert.Equal(new Workshop(5, 100, 100, false), effect);
        Assert.Equal(3, C.Component("workshop.ref").Points);
    }

    /// <summary>Escorteur dont les deux derniers modules deviennent un Atelier et un magasin de kits.</summary>
    private static (ShipState Ship, ComponentState Workshop, ComponentState Store) Ship(Workshop? effect = null, int parts = 20)
    {
        var ship = ShipBuilder.Create(C, 0, 0, 0, "escort.ref1", Vec2.Zero, 0);
        var def = C.Component("workshop.ref");
        if (effect is not null) def = def with { Effects = [effect] };
        int n = ship.Components.Length;
        var workshop = new ComponentState { Def = def, Sector = Sector.Core, CellsAlive = def.Volume, CrewPresent = def.Crew, Powered = true };
        var storeDef = C.Component("kitstore.mk1");
        var store = new ComponentState { Def = storeDef, Sector = Sector.Core, CellsAlive = 1, CrewPresent = storeDef.Crew, Stock = parts, Powered = true };
        ship.Components[n - 1] = workshop;
        ship.Components[n - 2] = store;
        return (ship, workshop, store);
    }

    [Fact]
    public void Workshop_repairs_one_cell_per_impulse_and_spends_parts()
    {
        var (ship, _, store) = Ship();
        var targets = ship.Components.Where(m => m.Def.Volume >= 2).Take(2).ToList();
        foreach (var t in targets) t.CellsAlive--;
        var state = new BattleState { Seed = 1, Ships = [ship] };
        var journal = new BattleJournal();
        Upkeep.Apply(state, journal);
        Assert.Equal(targets[0].Def.Volume, targets[0].CellsAlive); // ordre du plan
        Assert.Equal(targets[1].Def.Volume - 1, targets[1].CellsAlive);
        Assert.Equal(19, store.Stock);
        Upkeep.Apply(state, journal);
        Assert.Equal(targets[1].Def.Volume, targets[1].CellsAlive);
        Assert.Equal(18, store.Stock);
        Assert.Equal(2, journal.Events.Count(e => e.Type == "CellRepaired"));
    }

    [Fact]
    public void Without_parts_the_workshop_stalls()
    {
        var (ship, _, _) = Ship(parts: 0);
        var target = ship.Components.First(m => m.Def.Volume >= 2);
        target.CellsAlive--;
        var journal = new BattleJournal();
        Upkeep.Apply(new BattleState { Seed = 1, Ships = [ship] }, journal);
        Assert.Equal(target.Def.Volume - 1, target.CellsAlive);
        Assert.Contains(journal.Events, e => e.Type == "RepairStalled");
    }

    [Fact]
    public void Only_heavy_repairs_restore_a_dead_module_and_never_an_exploded_one()
    {
        var (light, _, _) = Ship();
        var dead = light.Components.First(m => m.Def.Volume == 1);
        dead.CellsAlive = 0;
        var journal = new BattleJournal();
        Upkeep.Apply(new BattleState { Seed = 1, Ships = [light] }, journal);
        Assert.Equal(0, dead.CellsAlive);

        var (heavy, _, _) = Ship(new Workshop(5, 100, 100, true));
        var deadToo = heavy.Components.First(m => m.Def.Volume == 1);
        deadToo.CellsAlive = 0;
        var exploded = heavy.Components.Last(m => m.Def.Volume == 1 && m != deadToo && m.Def.Id != "kitstore.mk1" && m.Def.Id != "workshop.ref");
        exploded.CellsAlive = 0;
        exploded.Exploded = true;
        journal = new BattleJournal();
        var state = new BattleState { Seed = 1, Ships = [heavy] };
        Upkeep.Apply(state, journal);
        Upkeep.Apply(state, journal);
        Assert.Equal(1, deadToo.CellsAlive);
        Assert.Equal(0, exploded.CellsAlive);
        Assert.Contains(journal.Events, e => e.Type == "ComponentRestored");
    }
}
