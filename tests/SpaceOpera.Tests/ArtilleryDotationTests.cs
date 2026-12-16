namespace SpaceOpera.Tests;

using SpaceOpera.Core.Design;

/// <summary>Dotation d'artillerie (n° 1127-1132) : batterie moyenne tractée de niveau 0, trois axes, spécialités.</summary>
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
        // Manœuvre 30, poids 60, Cohésion 50, Communications et Détection 40 ; 64/14/2 ; 1 point de rations, de munitions et de condensat par compagnie (n° 1164), 10 munitions emportées.
        var s = Sheet();
        Assert.Empty(s.Issues);
        Assert.Equal(new double[] { 3, 10, 80, 30, 20, 40, 50, 20, 30, 60, 50, 40, 40, 1, 1, 10, 1, 2 },
            new[] { "range", "shock", "fire", "defense", "recon", "camouflage", "penetration", "protection", "maneuver", "weight", "cohesion", "communications", "detectionValue", "rations", "ammoPerCombat", "ammoCarried", "fuelPerMove", "officers" }.Select(id => V(s, id)));
        Assert.Equal((64, 14), (s.Sailors, s.Specialists));
        Assert.Null(s.Line("parts")); // n° 1141
        Assert.Equal(6.0, V(s, "price")); // n° 1144
    }

    [Fact]
    public void Reach_against_power_sets_the_range_and_the_inverse_power()
    {
        // n° 1129 : 2, 3, 3, 4, 4 cases du pôle Puissance au pôle Portée ; Feu en sens inverse.
        Assert.Equal(new double[] { 2, 3, 3, 4, 4 }, new[] { -2, -1, 0, 1, 2 }.Select(n => V(Sheet(sliders: [("reach", n)]), "range")));
        var far = Sheet(sliders: [("reach", 2)]);
        Assert.Equal(40.0, V(far, "fire"));
        Assert.Null(far.Line("destruction")); // Destruction retirée (n° 1162)
        var saturating = Sheet(sliders: [("aim", 2)]);
        Assert.Equal((75.0, 25.0), (V(saturating, "saturation"), V(saturating, "precision")));
    }

    [Fact]
    public void Specialties_impose_their_settings()
    {
        // n° 1132 : mortier à pied portée 2 ; lance-roquettes Saturation max, 3 munitions ; plus de TOW en V1 (n° 1148).
        Assert.Contains(Sheet(dims: [("specialty", 1)]).Issues, i => i.Contains("mortier"));
        Assert.Contains(Sheet(dims: [("movement", 2)]).Issues, i => i.Contains("Mouvement")); // marche ou roues tractées (n° 1159)
        var mortar = Sheet(dims: [("specialty", 1), ("movement", 0)], sliders: [("reach", 2)]);
        Assert.Empty(mortar.Issues);
        Assert.Equal((2.0, 0.0), (V(mortar, "range"), V(mortar, "fuelPerMove")));
        Assert.Contains(Sheet(dims: [("specialty", 2)]).Issues, i => i.Contains("Saturation"));
        var rockets = Sheet(dims: [("specialty", 2)], sliders: [("aim", 2)]);
        Assert.Empty(rockets.Issues);
        Assert.Equal(1.0, V(rockets, "ammoPerCombat")); // 3 munitions suspendues (n° 1164)
        Assert.Equal(["obusier", "mortier", "lance-roquettes"], Family.Dimensions!.First(d => d.Id == "specialty").Options);
    }
}
