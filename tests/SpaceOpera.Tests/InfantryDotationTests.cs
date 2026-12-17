namespace SpaceOpera.Tests;

using SpaceOpera.Core.Design;

/// <summary>Dotation d'infanterie (n° 1099-1111, 1172) : valeurs de niveau 0, triangle Assaut / Appui / Protection individuelle, prix.</summary>
public class InfantryDotationTests
{
    private static ModuleFamilyDef Family => TestData.Catalog.ModuleFamilies.Family("infantry");

    private static ModuleSheet Sheet((string Id, int Value)[]? sliders = null, (string Id, int Value)[]? dims = null) =>
        ModuleDesigner.Compute(Family, new ModuleDesign("infantry", "Compagnie", 1,
            (sliders ?? []).ToDictionary(s => s.Id, s => s.Value), Dimensions: (dims ?? []).ToDictionary(d => d.Id, d => d.Value)));

    private static double V(ModuleSheet s, string id) => s.Line(id)!.Total!.Value;

    [Fact]
    public void Line_company_matches_level_zero_values()
    {
        // n° 1108 en base 100 (n° 1113) : Choc 60, Feu 40 (portée 2), Défense 60, Reco 40, Camouflage 60, Pénétration 20,
        // Protection 20, Manœuvre 30, poids 20 ; 90 soldats, 8 experts, 2 officiers ; 100 rations par tour, 1 par homme (n° 1199), 100 munitions emportées ; 4 points (n° 1110).
        var s = Sheet();
        Assert.Empty(s.Issues);
        Assert.Equal(new double[] { 60, 40, 2, 60, 40, 60, 20, 20, 30, 20, 100, 100, 2, 4 },
            new[] { "shock", "fire", "range", "defense", "recon", "camouflage", "penetration", "protection", "maneuver", "weight", "ammoCarried", "rations", "officers", "value" }.Select(id => V(s, id)));
        Assert.Equal((90, 8), (s.Sailors, s.Specialists));
    }

    [Fact]
    public void The_triangle_follows_the_common_rule()
    {
        // n° 1172 : Assaut Choc +20, Appui Feu +20, Protection +20, poids +10 par cran ; somme plafonnée à 8 ; le prix ne bouge pas.
        var s = Sheet(dims: [("assault", 2), ("support", 2), ("armor", 4)]);
        Assert.Empty(s.Issues);
        Assert.Equal((40.0, 20.0, 60.0, 20.0, 30.0, 4.0), (V(s, "shock"), V(s, "fire"), V(s, "protection"), V(s, "weight"), V(s, "maneuver"), V(s, "value")));
        Assert.Contains(Sheet(dims: [("armor", 3)]).Issues, i => i.Contains("> 8"));
    }

    [Fact]
    public void Sliders_do_not_change_the_value_and_framing_adds_experts()
    {
        var s = Sheet(sliders: [("posture", 2), (ModuleDesigner.Automation, 2)]);
        Assert.Equal(4.0, V(s, "value"));
        Assert.Equal(60.0, V(s, "fire"));
        Assert.Equal(12, s.Specialists);
        Assert.Equal(98, s.Sailors + s.Specialists);
        Assert.DoesNotContain(ModuleDesigner.SlidersOf(Family), sl => sl.Label == "Automatisation");
    }

    [Fact]
    public void Cohesion_communications_and_detection_follow_the_common_values()
    {
        // n° 1124 : Cohésion 60, Communications et Détection 40, +25 % par cran ; l'Encadrement relève la Cohésion (n° 1114).
        var s = Sheet();
        Assert.Equal((60.0, 40.0, 40.0), (V(s, "cohesion"), V(s, "communications"), V(s, "detectionValue")));
        var t = Sheet(sliders: [(ModuleDesigner.Automation, 1)], dims: [("comms", 4), ("detection", 2)]);
        Assert.Equal((75.0, 70.0, 50.0), (V(t, "cohesion"), V(t, "communications"), V(t, "detectionValue")));
    }
}
