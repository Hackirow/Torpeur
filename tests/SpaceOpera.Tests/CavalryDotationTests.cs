namespace SpaceOpera.Tests;

using SpaceOpera.Core.Design;

/// <summary>Dotation de cavalerie (CAV, n° 1154, 1163, 1166) : escadron léger sur roues, triangle Vitesse / Reconnaissance / Armement.</summary>
public class CavalryDotationTests
{
    private static ModuleFamilyDef Family => TestData.Catalog.ModuleFamilies.Family("cavalry");

    private static ModuleSheet Sheet((string Id, int Value)[]? sliders = null, (string Id, int Value)[]? dims = null) =>
        ModuleDesigner.Compute(Family, new ModuleDesign("cavalry", "Escadron", 1,
            (sliders ?? []).ToDictionary(s => s.Id, s => s.Value), Dimensions: (dims ?? []).ToDictionary(d => d.Id, d => d.Value)));

    private static double V(ModuleSheet s, string id) => s.Line(id)!.Total!.Value;

    [Fact]
    public void Light_wheeled_squadron_matches_level_zero_values()
    {
        // n° 1163 : Choc 40, Feu 50, Défense 40, Reco 70, Camouflage 40, Pénétration 30, Protection 30, Manœuvre 80, poids 40,
        // Cohésion 50, Communications 40, Détection 50 ; personnel 60 ; 60 rations par tour, 1 par homme (n° 1199).
        var s = Sheet();
        Assert.Empty(s.Issues);
        Assert.Equal(new double[] { 40, 50, 40, 70, 40, 30, 30, 80, 40, 50, 40, 50, 60 },
            new[] { "shock", "fire", "defense", "recon", "camouflage", "penetration", "protection", "maneuver", "weight", "cohesion", "communications", "detectionValue", "rations" }.Select(id => V(s, id)));
        Assert.Equal(60, s.Sailors + s.Specialists + (int)V(s, "officers"));
        Assert.Equal((100.0, 100.0), (V(s, "ammoCarried"), V(s, "fuelCarried"))); // n° 1108, 1137
        Assert.Equal("roues", ModuleDesigner.OptionLabel(Family.Dimensions!.First(d => d.Id == "movement"), s.Design));
    }

    [Fact]
    public void The_triangle_moves_its_attributes_and_is_capped_at_eight()
    {
        // n° 1166 : Vitesse Manœuvre +20 ; Reconnaissance Reco +20 et Détection +10 ; Armement Feu +10 et Pénétration +20 ; poids +10 par cran.
        var s = Sheet(dims: [("speed", 2), ("scouting", 2), ("arms", 4)]);
        Assert.Empty(s.Issues);
        Assert.Equal((60.0, 50.0, 40.0, 70.0, 70.0, 40.0), (V(s, "maneuver"), V(s, "recon"), V(s, "detectionValue"), V(s, "fire"), V(s, "penetration"), V(s, "weight")));
        Assert.Contains(Sheet(dims: [("arms", 3)]).Issues, i => i.Contains("> 8"));
    }
}
