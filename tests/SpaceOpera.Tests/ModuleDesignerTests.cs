namespace SpaceOpera.Tests;

using SpaceOpera.Core.Design;
using SpaceOpera.Data;

/// <summary>Calcul des fiches de modules revus (onglet « Modules navals ») pour les IHM de consultation et de conception.</summary>
public class ModuleDesignerTests
{
    private static ModuleFamilyDef Family(string id) => TestData.Catalog.ModuleFamilies.Family(id);

    private static ModuleDesign Design(string family, int size, params (string Id, int Value)[] sliders) =>
        new(family, family, size, sliders.ToDictionary(s => s.Id, s => s.Value), Family(family).TargetRange);

    [Fact]
    public void Reference_generator_matches_the_review()
    {
        // n° 796 : générateur de 2 emplacements, produit 24, stocke 12, pèse 4, 4 postes.
        var sheet = ModuleDesigner.Compute(Family("generator"), Design("generator", 2));
        Assert.Equal(240, sheet.Line("power")!.Total);
        Assert.Equal(120, sheet.Line("storage")!.Total);
        Assert.Equal(40, sheet.Line("mass")!.Total);
        Assert.Equal(4, sheet.Crew);
        Assert.Equal(10, sheet.Line("consumption")!.Total); // 5 condensat par emplacement et par step (rapport TEST n° 11)
        Assert.Empty(sheet.Issues);
    }

    [Fact]
    public void Generator_scale_caps_at_plus_four()
    {
        // n° 797 : 6 emplacements = 16 par emplacement, 96 au total ; plafond +4 au-delà.
        Assert.Equal(960, ModuleDesigner.Compute(Family("generator"), Design("generator", 6)).Line("power")!.Total);
        Assert.Equal(160, ModuleDesigner.Compute(Family("generator"), Design("generator", 8)).Line("power")!.PerSlot);
    }

    [Fact]
    public void Sliders_apply_their_percentages()
    {
        // n° 982 : les accumulateurs sont une dimension ; +5 pas de 10 % hors bornes, +4 = −40 % de puissance, +80 % de stockage.
        var sheet = ModuleDesigner.Compute(Family("generator"), Dimensioned("generator", 2, ("accumulators", 4)));
        Assert.Equal(240 * 0.6, sheet.Line("power")!.Total!.Value, 6);
        Assert.Equal(120 * 1.8, sheet.Line("storage")!.Total!.Value, 6);
        Assert.Contains(ModuleDesigner.Compute(Family("generator"), Dimensioned("generator", 2, ("overdrive", 5))).Issues, i => i.Contains("Régime"));
        // n° 804-805 : propulseur de 3 emplacements, +20 % ; surpuissance au cran léger + = +25 % de poussée, +50 % d'énergie.
        var thruster = ModuleDesigner.Compute(Family("thruster"), Design("thruster", 3, ("surge", 1)));
        Assert.Equal(100 * 1.2 * 1.25 * 3, thruster.Line("thrust")!.Total!.Value, 6);
        Assert.Equal(20 * 1.5 * 3, thruster.Line("energy")!.Total!.Value, 6);
    }

    [Fact]
    public void Notches_run_from_minus_two_to_plus_two()
    {
        // Pôle moins : effets inversés (allègement léger − = masse +25 %, risque d'explosion −25 %).
        Assert.Equal(40 * 1.25, ModuleDesigner.Compute(Family("generator"), Design("generator", 2, ("lightening", -1))).Line("mass")!.Total!.Value, 6);
        var sheet = ModuleDesigner.Compute(Family("generator"), Design("generator", 2, ("lightening", 3)));
        Assert.Contains(sheet.Issues, i => i.Contains("Allègement"));
        Assert.Equal(40 * 0.5, sheet.Line("mass")!.Total!.Value, 6);
    }

    [Fact]
    public void Automation_reduces_crew_and_raises_specialists()
    {
        // n° 798, 961 : 4 postes, automatisé lourd (X = 50) → 2 postes, part de spécialistes 75 % → 2 spécialistes.
        var sheet = ModuleDesigner.Compute(Family("generator"), Design("generator", 2, (ModuleDesigner.Automation, 2)));
        Assert.Equal(2, sheet.Crew);
        Assert.Equal(2, sheet.Specialists);
        // Manuel léger : +25 % d'équipage, le surplus en marins.
        var manual = ModuleDesigner.Compute(Family("generator"), Design("generator", 2, (ModuleDesigner.Automation, -1)));
        Assert.Equal((3, 2), (manual.Sailors, manual.Specialists));
        // Sans automatisation, l'équipage de la fiche : le propulseur n'a que des marins.
        var thruster = ModuleDesigner.Compute(Family("thruster"), Design("thruster", 2));
        Assert.Equal((2, 0), (thruster.Sailors, thruster.Specialists));
    }

    [Fact]
    public void Sensor_band_follows_target_range_and_signature_follows_power()
    {
        // n° 835, 861 : puissance × portée ÷ distance ; bande à 50 %, 100 %, 200 % de la portée cible.
        var sheet = ModuleDesigner.Compute(Family("sensor"), Design("sensor", 1) with { TargetRange = 12 });
        Assert.Equal(new RangeBand(6, 12, 24, 200, 100, 50), sheet.Band);
        Assert.Equal(sheet.Line("power")!.Total, sheet.Line("signature")!.Total);
        Assert.Equal(100, sheet.Line("resolution")!.Total); // taux, non multiplié
    }

    [Fact]
    public void Protection_adds_cells_and_mass_without_touching_capacity()
    {
        // n° 1065 : 4 cases à 25 % = 5 cases, 1 encaissée ; à 100 % = 8 cases ; masse en proportion, capacité intacte.
        var plain = ModuleDesigner.Compute(Family("tank"), Design("tank", 4));
        var guarded = ModuleDesigner.Compute(Family("tank"), Design("tank", 4) with
        {
            Dimensions = new Dictionary<string, int> { [ModuleDesigner.Protection] = 1 },
        });
        Assert.Equal((0, 4), (plain.ProtectionCells, plain.Cells));
        Assert.Equal((1, 5), (guarded.ProtectionCells, guarded.Cells));
        Assert.Equal(plain.Storage!.Capacity, guarded.Storage!.Capacity);
        Assert.Equal(plain.Line("mass")!.Total * 5 / 4, guarded.Line("mass")!.Total);
        var mirror = ModuleDesigner.Compute(Family("generator"), Design("generator", 4) with
        {
            Dimensions = new Dictionary<string, int> { [ModuleDesigner.Protection] = 4 },
        });
        Assert.Equal(8, mirror.Cells);
        // Arrondi à l'inférieur : 3 cases à 25 % n'en ajoutent aucune.
        Assert.Equal(0, ModuleDesigner.Compute(Family("generator"), Design("generator", 3) with
        {
            Dimensions = new Dictionary<string, int> { [ModuleDesigner.Protection] = 1 },
        }).ProtectionCells);
        Assert.Contains(ModuleDesigner.Compute(Family("rack"), Design("rack", 1) with
        {
            Dimensions = new Dictionary<string, int> { [ModuleDesigner.Protection] = 5 },
        }).Issues, i => i.Contains("Protection"));
    }

    [Fact]
    public void Central_notch_is_the_default()
    {
        // n° 972 : sans choix, cran neutre ; la protection vaut 0 % (n° 1066), la capacité est celle de la fiche.
        var tank = ModuleDesigner.Compute(Family("tank"), Design("tank", 1));
        Assert.Equal(1000, tank.Storage!.Capacity);
        Assert.Equal(0, tank.ProtectionCells);
        Assert.Equal(240, ModuleDesigner.Compute(Family("generator"), Design("generator", 2)).Line("power")!.Total);
    }

    [Fact]
    public void Generator_signature_is_a_tenth_of_its_output()
    {
        // n° 964 : signature du générateur = production ÷ 10.
        Assert.Equal(24, ModuleDesigner.Compute(Family("generator"), Design("generator", 2)).Line("signature")!.Total!.Value, 6);
    }

    [Fact]
    public void Families_file_rejects_unknown_properties()
    {
        string json = """
        { "groups": [ { "id": "g", "label": "G", "ready": true } ],
          "families": [ { "id": "f", "label": "F", "group": "x", "arc": 0, "sectors": [], "sailors": 1, "specialists": 0,
            "decisions": "", "properties": [ { "id": "power", "label": "P", "perSlot": 1 } ], "scale": [],
            "sliders": [ { "id": "s", "label": "S", "effects": [ { "property": "nope", "percent": 1 } ] } ] } ] }
        """;
        var ex = Assert.Throws<CatalogException>(() => CatalogLoader.LoadModuleFamilies(json));
        Assert.Contains(ex.Errors, e => e.Contains("groupe inconnu"));
        Assert.Contains(ex.Errors, e => e.Contains("nope"));
    }

    [Fact]
    public void Every_family_computes_without_issue()
    {
        foreach (var family in TestData.Catalog.ModuleFamilies.Families)
            Assert.Empty(ModuleDesigner.Compute(family, ModuleDesigner.Default(family)).Issues);
    }

    private static ModuleDesign Dimensioned(string family, int size, params (string Id, int Value)[] dimensions) =>
        Design(family, size) with { Dimensions = dimensions.ToDictionary(d => d.Id, d => d.Value) };

    [Fact]
    public void Formula_evaluates_operators_and_functions()
    {
        var vars = new Dictionary<string, double> { ["calibre"] = 4, ["mounts"] = 2 };
        Assert.Equal(2, Formula.Evaluate("ceil(calibre * mounts / 4)", vars));
        Assert.Equal(3, Formula.Evaluate("ceil(3 * 3 / 4)", vars));
        Assert.Equal(-1, Formula.Evaluate("min(calibre, mounts) - (1 + 2)", vars));
        Assert.Equal(["calibre", "mounts"], Formula.Identifiers("ceil(calibre * mounts / 4)"));
        Assert.Throws<FormatException>(() => Formula.Evaluate("2 *", vars));
    }

    [Fact]
    public void Cannon_follows_its_formulas()
    {
        // n° 890, 892 : batterie de calibre 4 à 2 affûts : 2 coups, perturbation 8, pénétration et destruction 4,
        // portée 80, 8 points de munition par impulse, 2 emplacements au moins.
        var family = Family("cannon");
        var sheet = ModuleDesigner.Compute(family, Dimensioned("cannon", 2, ("calibre", 4), ("mounts", 2)));
        Assert.Empty(sheet.Issues);
        Assert.Equal(2, sheet.Line("shots")!.Total);
        Assert.Equal(80, sheet.Line("disruption")!.Total);
        Assert.Equal(40, sheet.Line("penetration")!.Total);
        Assert.Equal(80, sheet.Line("range")!.Total);
        Assert.Equal(8, sheet.Line("ammo")!.Total);
        Assert.Equal(60, sheet.Line("precision")!.Total);
        Assert.Equal(40, sheet.Line("mass")!.Total);
        Assert.Null(sheet.Line("shots")!.PerSlot);
        Assert.Equal(80, sheet.Line("signature")!.Total); // calibre × affûts par tir (n° 980)
        // Trop petit : calibre × affûts ≤ 4 par emplacement.
        Assert.Contains(ModuleDesigner.Compute(family, Dimensioned("cannon", 1, ("calibre", 4), ("mounts", 2))).Issues,
            i => i.Contains("Taille insuffisante"));
        Assert.Contains(ModuleDesigner.Compute(family, Dimensioned("cannon", 3, ("calibre", 11))).Issues, i => i.Contains("hors bornes"));
        // Contrôle de tir au cran lourd : précision +50 %, masse +50 % (n° 967, 970).
        var fire = ModuleDesigner.Compute(family, Dimensioned("cannon", 2, ("calibre", 4), ("mounts", 2)) with
        {
            Sliders = new Dictionary<string, int> { ["firecontrol"] = 2 },
        });
        Assert.Equal(90, fire.Line("precision")!.Total!.Value, 6);
        Assert.Equal(60, fire.Line("mass")!.Total!.Value, 6);
    }

    [Fact]
    public void Default_design_takes_the_minimum_size()
    {
        var design = ModuleDesigner.Default(Family("cannon")) with { Dimensions = new Dictionary<string, int> { ["calibre"] = 10, ["mounts"] = 4 } };
        Assert.Equal(10, ModuleDesigner.MinSizeOf(Family("cannon"), design));
        Assert.Equal(1, ModuleDesigner.Default(Family("cannon")).Size);
    }

    [Fact]
    public void Ray_charges_and_discharges()
    {
        // n° 927, 928, 932 : 2 emplacements = accumulation 20, transformation 10, 10 d'énergie par impulse ;
        // pleine décharge 15 à 30 cases, 10 à 60 cases ; signature au tir = charge déchargée (n° 930).
        var sheet = ModuleDesigner.Compute(Family("ray"), Design("ray", 2));
        Assert.Empty(sheet.Issues);
        Assert.Equal(20, sheet.Line("accumulation")!.Total);
        Assert.Equal(10, sheet.Line("transformation")!.Total);
        Assert.Equal(10, sheet.Line("consumption")!.Total);
        Assert.Equal(100, sheet.Line("energy")!.Total);
        Assert.Equal(15, sheet.Line("hit30")!.Total!.Value, 6);
        Assert.Equal(10, sheet.Line("hit60")!.Total!.Value, 6);
        Assert.Equal(200, sheet.Line("signature")!.Total);
        Assert.Equal(2, sheet.Specialists);
        // Cybernétique au cran léger : précision +25 %, Transformation −25 % (n° 969).
        var cyber = ModuleDesigner.Compute(Family("ray"), Design("ray", 2, ("cybernetics", 1)));
        Assert.Equal(87.5, cyber.Line("precision")!.Total!.Value, 6);
        Assert.Equal(7.5, cyber.Line("transformation")!.Total!.Value, 6);
        Assert.Equal(75, cyber.Line("energy")!.Total!.Value, 6);
    }

    [Fact]
    public void Launcher_splits_its_missile()
    {
        // n° 968, 976, 977 : 10 points par emplacement de calibre, 4 charge / 4 propulsion / 2 cybernétique par défaut.
        var sheet = ModuleDesigner.Compute(Family("launcher"), Dimensioned("launcher", 1, ("calibre", 2), ("tubes", 3)));
        Assert.Empty(sheet.Issues);
        Assert.Equal(3, sheet.Line("salvo")!.Total);
        Assert.Equal(8, sheet.Line("payload")!.Total);
        Assert.Equal(8, sheet.Line("propulsion")!.Total);
        Assert.Equal(4, sheet.Line("cybernetics")!.Total);
        Assert.Equal(160, sheet.Line("disruption")!.Total);
        Assert.Equal(80, sheet.Line("penetration")!.Total);
        Assert.Equal(80, sheet.Line("speed")!.Total);
        Assert.Equal(240, sheet.Line("range")!.Total);
        Assert.Equal(25, sheet.Line("resolution")!.Total);
        Assert.Equal(2, sheet.Line("ordnance")!.Total); // n° 980
        Assert.Equal(70, sheet.Line("lock")!.Total);
        Assert.Equal(2, sheet.Line("links")!.Total);
        // n° 977 : 4 points de propulsion = portée 120.
        Assert.Equal(120, ModuleDesigner.Compute(Family("launcher"), Design("launcher", 1)).Line("range")!.Total);
        // La cybernétique prend le reste : charge et propulsion ne dépassent pas 10 points.
        Assert.Contains(ModuleDesigner.Compute(Family("launcher"), Dimensioned("launcher", 1, ("payloadShare", 7), ("propulsionShare", 4))).Issues,
            i => i.Contains("dépassent"));
        // Rechargement au cran léger + : 25 % d'impulses en moins par salve, masse +25 % (n° 975).
        var fast = ModuleDesigner.Compute(Family("launcher"), Design("launcher", 1, ("reloading", 1)));
        Assert.Equal(1.5, fast.Line("reload")!.Total!.Value, 6);
        Assert.Equal(25, fast.Line("mass")!.Total!.Value, 6);
    }

    [Fact]
    public void Management_modules_match_their_starting_values()
    {
        // n° 944 : un croiseur s'en sort avec un Pont de 2 emplacements (8 de commandement, 6 demandés pour 30 emplacements).
        var bridge = ModuleDesigner.Compute(Family("bridge"), Design("bridge", 2));
        Assert.Equal(80, bridge.Line("command")!.Total);
        // n° 979 : consoles par dimension, 2 pilotage / 1 réparation / 1 tir par emplacement (Retenu CODE).
        Assert.Equal(4, bridge.Line("pilot")!.Total);
        Assert.Equal(2, bridge.Line("fire")!.Total);
        Assert.Equal(6, bridge.Crew);
        // n° 946, 950 : le traitement déplace des points entre armes et cibles.
        var central = ModuleDesigner.Compute(Family("central"), Design("central", 1, ("processing", 2)));
        Assert.Equal(60, central.Line("targets")!.Total!.Value, 6);
        Assert.Equal(20, central.Line("weapons")!.Total!.Value, 6);
        Assert.Equal(60, ModuleDesigner.Compute(Family("staff"), Design("staff", 1)).Line("group")!.Total);
        Assert.Equal(4, ModuleDesigner.Compute(Family("workshop"), Design("workshop", 1)).Sailors);
        Assert.Equal(10, ModuleDesigner.Compute(Family("tower"), Design("tower", 1)).Line("bays")!.Total);
    }

    [Fact]
    public void Families_file_rejects_unknown_formula_identifiers()
    {
        string json = """
        { "groups": [ { "id": "g", "label": "G", "ready": true } ],
          "families": [ { "id": "f", "label": "F", "group": "g", "arc": 0, "sectors": [], "sailors": 1, "specialists": 0,
            "decisions": "", "dimensions": [ { "id": "calibre", "label": "C", "min": 1, "max": 10, "default": 2 } ],
            "minSize": "ceil(calibre * tubes)",
            "properties": [ { "id": "a", "label": "A", "formula": "b * 2" }, { "id": "b", "label": "B", "perSlot": 1 } ],
            "scale": [], "sliders": [] } ] }
        """;
        var ex = Assert.Throws<CatalogException>(() => CatalogLoader.LoadModuleFamilies(json));
        Assert.Contains(ex.Errors, e => e.Contains("tubes"));
        Assert.Contains(ex.Errors, e => e.Contains("calculé plus bas b"));
    }

    [Fact]
    public void Crew_and_parasite_modules_match_the_review()
    {
        // n° 1003 : 3 emplacements dont 1 de cabines = 40 couchettes et 6 cabines.
        var quarters = ModuleDesigner.Compute(Family("quarters"), Dimensioned("quarters", 3, ("cabinSlots", 1)));
        Assert.Equal(40, quarters.Line("bunks")!.Total);
        Assert.Equal(6, quarters.Line("cabins")!.Total);
        Assert.Contains(ModuleDesigner.Compute(Family("quarters"), Dimensioned("quarters", 1, ("cabinSlots", 2))).Issues, i => i.Contains("Quartiers"));
        // n° 999 : une compagnie d'environ 120 hommes tient en 4 emplacements (3 de soldats, 1 d'officiers).
        var barracks = ModuleDesigner.Compute(Family("barracks"), Dimensioned("barracks", 4, ("officerSlots", 1)));
        Assert.Equal(120, barracks.Line("soldiers")!.Total);
        Assert.Equal(8, barracks.Line("officers")!.Total);
        // n° 1004, 1005 : Foyer au cran lourd « loisirs » = loisirs ×1,5, lits ×0,5.
        var foyer = ModuleDesigner.Compute(Family("foyer"), Design("foyer", 1, ("care", 2)));
        Assert.Equal(30, foyer.Line("leisure")!.Total!.Value, 6);
        Assert.Equal(2.5, foyer.Line("beds")!.Total!.Value, 6);
        // n° 993 : hangar de 2 emplacements = 4 places, 4 traitées par impulse.
        var hangar = ModuleDesigner.Compute(Family("hangar"), Design("hangar", 2));
        Assert.Equal(4, hangar.Line("places")!.Total);
        Assert.Equal(4, hangar.Line("throughput")!.Total);
        Assert.Equal(2, hangar.Sailors); // n° 1010 : énergie 1, masse 1, 1 marin
        Assert.Equal(20, hangar.Line("mass")!.Total);
        // n° 1009 : Tour, 2 opérations et 10 parasites encadrés par emplacement.
        var tower = ModuleDesigner.Compute(Family("tower"), Design("tower", 1));
        Assert.Equal(2, tower.Line("operations")!.Total);
        Assert.Equal(10, tower.Line("bays")!.Total);
        Assert.Equal(0, quarters.Crew); // n° 1011
    }

    [Fact]
    public void Storage_resource_is_chosen_at_design_time()
    {
        // n° 1026 : le Rack porte munitions (1 000) ou ordonnance (100, rapport TEST n° 11), le Magasin rations ou kits (100), une ressource par modèle.
        var ammo = ModuleDesigner.Compute(Family("rack"), Design("rack", 1) with { Resource = "munitions" });
        var ordnance = ModuleDesigner.Compute(Family("rack"), Design("rack", 1) with { Resource = "ordonnance" });
        Assert.Equal(("munitions", 1000.0), (ammo.Storage!.Resource, ammo.Storage.Capacity!.Value));
        Assert.Equal(("ordonnance", 100.0), (ordnance.Storage!.Resource, ordnance.Storage.Capacity!.Value));
        Assert.True(ammo.Storage.Volatile);
        var parts = ModuleDesigner.Compute(Family("store"), Design("store", 2) with { Resource = "kits" });
        Assert.Equal(200, parts.Storage!.Capacity);
        Assert.False(parts.Storage.Volatile);
        Assert.Equal("rations", ModuleDesigner.Compute(Family("store"), Design("store", 1)).Storage!.Resource);
    }

    [Fact]
    public void Civil_hold_capacity_is_still_to_be_set_and_foreign_resource_is_refused()
    {
        var hold = ModuleDesigner.Compute(Family("hold"), Design("hold", 1));
        Assert.Null(hold.Storage!.Capacity);
        Assert.Empty(hold.Issues);
        Assert.Contains(ModuleDesigner.Compute(Family("rack"), Design("rack", 1) with { Resource = "rations" }).Issues,
            i => i.Contains("rations", StringComparison.Ordinal));
    }
}
