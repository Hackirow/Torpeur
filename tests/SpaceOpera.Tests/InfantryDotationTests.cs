namespace SpaceOpera.Tests;

using SpaceOpera.Core.Design;

/// <summary>Dotation d'infanterie (n° 1099-1111) : valeurs de niveau 0, dimensions Appui et Protection individuelle, prix.</summary>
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
        // n° 1108 : Choc 6, Feu 4 (portée 2), Défense 6, Reco 4, Camouflage 6, Pénétration 2, Destruction 3, Protection 2,
        // Manœuvre 3, poids 2 ; 90 soldats, 8 experts, 2 officiers ; 100 rations, 10 munitions ; 4 points (n° 1110).
        var s = Sheet();
        Assert.Empty(s.Issues);
        Assert.Equal(new double[] { 6, 4, 2, 6, 4, 6, 2, 3, 2, 3, 2, 10, 100, 2, 4 },
            new[] { "shock", "fire", "range", "defense", "recon", "camouflage", "penetration", "destruction", "protection", "maneuver", "weight", "ammoCarried", "rations", "officers", "price" }.Select(id => V(s, id)));
        Assert.Equal((90, 8), (s.Sailors, s.Specialists));
    }

    [Fact]
    public void Support_and_armor_follow_the_review()
    {
        // Appui 2 : Feu +4, Pénétration +2, Choc −2, poids +2 ; protection 3 = exosquelette, Manœuvre 3 ; prix +1 par cran.
        var s = Sheet(dims: [("support", 2), ("armor", 3)]);
        Assert.Equal((8.0, 4.0, 4.0, 5.0, 7.0, 3.0, 9.0), (V(s, "fire"), V(s, "penetration"), V(s, "shock"), V(s, "protection"), V(s, "weight"), V(s, "maneuver"), V(s, "price")));
        Assert.Equal(1.0, V(Sheet(dims: [("armor", 2)]), "maneuver"));
    }

    [Fact]
    public void Sliders_do_not_change_the_price_and_framing_adds_experts()
    {
        var s = Sheet(sliders: [("posture", 2), (ModuleDesigner.Automation, 2)]);
        Assert.Equal(4.0, V(s, "price"));
        Assert.Equal(6.0, V(s, "fire"));
        Assert.Equal(12, s.Specialists);
        Assert.Equal(98, s.Sailors + s.Specialists);
        Assert.DoesNotContain(ModuleDesigner.SlidersOf(Family), sl => sl.Label == "Automatisation");
    }
}
