namespace SpaceOpera.Tests;

using SpaceOpera.Core.Design;

/// <summary>Dotation d'artillerie (n° 1127-1132) : batterie moyenne tractée de niveau 0, triangle Portée / Puissance / Mobilité (n° 1172), spécialités.</summary>
public class ArtilleryDotationTests
{
    private static ModuleFamilyDef Family => TestData.Catalog.ModuleFamilies.Family("artillery");

    private static ModuleSheet Sheet((string Id, int Value)[]? sliders = null, (string Id, int Value)[]? dims = null) =>
        ModuleDesigner.Compute(Family, new ModuleDesign("artillery", "Batterie", 1,
            (sliders ?? []).ToDictionary(s => s.Id, s => s.Value), Dimensions: (dims ?? []).ToDictionary(d => d.Id, d => d.Value)));

    private static double V(ModuleSheet s, string id) => s.Line(id)!.Total!.Value;

    [Fact]
    public void Medium_towed_battery_matches_level_zero_values()
    {
        // n° 1131 : portée 3, Choc 10, Feu 80, Défense 30, Reco 20, Camouflage 40, Pénétration 50, Protection 20 (Destruction retirée, n° 1162),
        // Manœuvre 30, poids 60, Cohésion 50, Communications et Détection 40 ; 64/14/2 ; 1 point de munitions par compagnie (n° 1164), 10 condensat par mouvement (n° 1201), 80 rations par tour, 1 par homme (n° 1199), 10 munitions emportées.
        var s = Sheet();
        Assert.Empty(s.Issues);
        Assert.Equal(new double[] { 3, 10, 80, 30, 20, 40, 50, 20, 30, 60, 50, 40, 40, 80, 10, 100, 10, 2 },
            new[] { "range", "shock", "fire", "defense", "recon", "camouflage", "penetration", "protection", "maneuver", "weight", "cohesion", "communications", "detectionValue", "rations", "ammoPerCombat", "ammoCarried", "fuelPerMove", "officers" }.Select(id => V(s, id)));
        Assert.Equal((64, 14), (s.Sailors, s.Specialists));
        Assert.Null(s.Line("parts")); // n° 1141
        Assert.Equal(6.0, V(s, "value")); // n° 1144
    }

    [Fact]
    public void The_triangle_sets_range_power_and_mobility()
    {
        // n° 1172 : Portée 2, 3, 3, 4 cases ; Puissance Feu +20 et Pénétration +10 ; Mobilité Manœuvre +20 ; poids +10 par cran.
        Assert.Equal(new double[] { 2, 3, 3, 4 }, new[] { 1, 2, 3, 4 }.Select(n => V(Sheet(dims: [("reach", n), ("power", 2)]), "range")));
        var s = Sheet(dims: [("reach", 1), ("power", 4), ("mobility", 3)]);
        Assert.Empty(s.Issues);
        Assert.Equal((100.0, 60.0, 50.0, 60.0), (V(s, "fire"), V(s, "penetration"), V(s, "maneuver"), V(s, "weight")));
        Assert.Contains(Sheet(dims: [("mobility", 3)]).Issues, i => i.Contains("> 8"));
        Assert.DoesNotContain(ModuleDesigner.SlidersOf(Family), sl => sl.Id == "reach"); // la Portée devient un axe
        var saturating = Sheet(sliders: [("aim", 2)]);
        Assert.Equal((75.0, 25.0), (V(saturating, "saturation"), V(saturating, "precision")));
    }

    [Fact]
    public void Specialties_impose_their_settings()
    {
        // n° 1132 : mortier à pied portée 2 ; lance-roquettes Saturation max, 3 munitions ; plus de TOW en V1 (n° 1148).
        Assert.Contains(Sheet(dims: [("specialty", 1)]).Issues, i => i.Contains("mortier"));
        Assert.Contains(Sheet(dims: [("movement", 2)]).Issues, i => i.Contains("Mouvement")); // marche ou roues tractées (n° 1159)
        var mortar = Sheet(dims: [("specialty", 1), ("movement", 0), ("reach", 4), ("power", 2)]);
        Assert.Empty(mortar.Issues);
        Assert.Equal((2.0, 0.0), (V(mortar, "range"), V(mortar, "fuelPerMove")));
        Assert.Contains(Sheet(dims: [("specialty", 2)]).Issues, i => i.Contains("Saturation"));
        var rockets = Sheet(dims: [("specialty", 2)], sliders: [("aim", 2)]);
        Assert.Empty(rockets.Issues);
        Assert.Equal(10.0, V(rockets, "ammoPerCombat")); // 3 munitions suspendues (n° 1164)
        Assert.Equal(["obusier", "mortier", "lance-roquettes"], Family.Dimensions!.First(d => d.Id == "specialty").Options);
    }
}
