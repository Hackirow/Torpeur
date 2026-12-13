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
        Assert.Equal(24, sheet.Line("power")!.Total);
        Assert.Equal(12, sheet.Line("storage")!.Total);
        Assert.Equal(4, sheet.Line("mass")!.Total);
        Assert.Equal(4, sheet.Crew);
        Assert.Null(sheet.Line("consumption")!.Total); // à fixer (n° 795)
        Assert.Empty(sheet.Issues);
    }

    [Fact]
    public void Generator_scale_caps_at_plus_four()
    {
        // n° 797 : 6 emplacements = 16 par emplacement, 96 au total ; plafond +4 au-delà.
        Assert.Equal(96, ModuleDesigner.Compute(Family("generator"), Design("generator", 6)).Line("power")!.Total);
        Assert.Equal(16, ModuleDesigner.Compute(Family("generator"), Design("generator", 8)).Line("power")!.PerSlot);
    }

    [Fact]
    public void Sliders_apply_their_percentages()
    {
        // n° 961 : accumulateurs au cran lourd + (X = 50) = −50 % de puissance, +100 % de stockage.
        var sheet = ModuleDesigner.Compute(Family("generator"), Design("generator", 2, ("accumulators", 2)));
        Assert.Equal(12, sheet.Line("power")!.Total);
        Assert.Equal(24, sheet.Line("storage")!.Total);
        // n° 804-805 : propulseur de 3 emplacements, +20 % ; surpuissance au cran léger + = +25 % de poussée, +50 % d'énergie.
        var thruster = ModuleDesigner.Compute(Family("thruster"), Design("thruster", 3, ("surge", 1)));
        Assert.Equal(10 * 1.2 * 1.25 * 3, thruster.Line("thrust")!.Total!.Value, 6);
        Assert.Equal(2 * 1.5 * 3, thruster.Line("energy")!.Total!.Value, 6);
    }

    [Fact]
    public void Notches_run_from_minus_two_to_plus_two()
    {
        // Pôle moins : effets inversés (léger − = −25 % de puissance, −50 % de consommation).
        Assert.Equal(24 * 0.75, ModuleDesigner.Compute(Family("generator"), Design("generator", 2, ("overdrive", -1))).Line("power")!.Total!.Value, 6);
        var sheet = ModuleDesigner.Compute(Family("generator"), Design("generator", 2, ("overdrive", 3)));
        Assert.Contains(sheet.Issues, i => i.Contains("Surrégime"));
        Assert.Equal(24 * 1.5, sheet.Line("power")!.Total!.Value, 6);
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
        Assert.Equal(new RangeBand(6, 12, 24, 20, 10, 5), sheet.Band);
        Assert.Equal(sheet.Line("power")!.Total, sheet.Line("signature")!.Total);
        Assert.Equal(10, sheet.Line("resolution")!.Total); // taux, non multiplié
    }

    [Fact]
    public void Storage_safety_trades_capacity_for_survival()
    {
        // n° 867, 874 : réservoir de 3 emplacements, sécurité au 2e cran (25 %) → capacité 225, survie 2 × 25 − 10 = 40 %.
        var sheet = ModuleDesigner.Compute(Family("tank"), Design("tank", 3, (ModuleDesigner.Safety, 2)));
        Assert.Equal(new StorageSheet("condensat", 225, 40, 3 + 225 / 50.0), sheet.Storage);
        // Cinq crans seulement : 0, 12, 25, 37, 50 %.
        Assert.Contains(ModuleDesigner.Compute(Family("rack"), Design("rack", 1, (ModuleDesigner.Safety, 5))).Issues,
            i => i.Contains("Sécurité"));
    }

    [Fact]
    public void Central_notch_is_the_default()
    {
        // n° 972 : sans choix, cran neutre ; la sécurité logistique vaut alors 25 %.
        var tank = ModuleDesigner.Compute(Family("tank"), Design("tank", 1));
        Assert.Equal(75, tank.Storage!.Capacity);
        Assert.Equal(50, tank.Storage.SurvivalPercent);
        Assert.Equal(24, ModuleDesigner.Compute(Family("generator"), Design("generator", 2)).Line("power")!.Total);
    }

    [Fact]
    public void Generator_signature_is_a_tenth_of_its_output()
    {
        // n° 964 : signature du générateur = production ÷ 10.
        Assert.Equal(2.4, ModuleDesigner.Compute(Family("generator"), Design("generator", 2)).Line("signature")!.Total!.Value, 6);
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
}
