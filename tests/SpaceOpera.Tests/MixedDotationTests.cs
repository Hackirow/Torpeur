namespace SpaceOpera.Tests;

using SpaceOpera.Core.Design;

/// <summary>Dotations mixtes (n° 1149, 1158, 1159, 1165, 1172) : valeurs de départ au réglage de référence, triangles, modes de mouvement.</summary>
public class MixedDotationTests
{
    private static readonly string[] Attributes = ["shock", "fire", "defense", "recon", "camouflage", "penetration", "protection", "maneuver", "weight", "cohesion", "range"];

    private static ModuleSheet Sheet(string family, (string Id, int Value)[]? dims = null) =>
        ModuleDesigner.Compute(TestData.Catalog.ModuleFamilies.Family(family), new ModuleDesign(family, "Mixte", 1,
            new Dictionary<string, int>(), Dimensions: (dims ?? []).ToDictionary(d => d.Id, d => d.Value)));

    private static double V(ModuleSheet s, string id) => s.Line(id)!.Total!.Value;

    [Theory]
    [InlineData("mechanized", new double[] { 70, 50, 60, 40, 30, 40, 50, 60, 70, 60, 2 }, 100)]
    [InlineData("armoredCavalry", new double[] { 60, 60, 50, 60, 30, 50, 50, 70, 60, 50, 2 }, 60)]
    [InlineData("armoredArtillery", new double[] { 20, 80, 50, 20, 20, 50, 50, 50, 80, 50, 3 }, 80)]
    [InlineData("selfPropelled", new double[] { 10, 70, 30, 30, 40, 40, 20, 70, 50, 50, 3 }, 80)]
    [InlineData("assaultTroops", new double[] { 70, 60, 70, 30, 50, 40, 30, 20, 40, 70, 2 }, 100)]
    public void Reference_setting_matches_the_starting_values(string family, double[] expected, double rations)
    {
        // n° 1165 : curseurs au centre ; Communications et Détection 40 ; 1 point de munitions, 10 condensat par mouvement motorisé (n° 1201) ; 1 ration par homme et par tour (n° 1199).
        var s = Sheet(family);
        Assert.Empty(s.Issues);
        Assert.Equal(expected, Attributes.Select(id => V(s, id)));
        Assert.Equal((40.0, 40.0, rations, 10.0), (V(s, "communications"), V(s, "detectionValue"), V(s, "rations"), V(s, "ammoPerCombat")));
    }

    [Fact]
    public void Only_motorized_mixed_dotations_burn_condensate()
    {
        Assert.Equal(10.0, V(Sheet("mechanized"), "fuelPerMove")); // n° 1201
        Assert.Null(Sheet("assaultTroops").Line("fuelPerMove")); // INF+ART reste à la Marche (n° 1159, 1165)
        Assert.Null(TestData.Catalog.ModuleFamilies.Family("assaultTroops").Dimensions!.FirstOrDefault(d => d.Id == "movement"));
    }

    [Fact]
    public void Axes_add_twenty_to_their_attribute_and_ten_to_the_weight()
    {
        // n° 1172 : INF+BLD Transport = Manœuvre, Appui feu = Feu, Plateforme = Choc.
        var s = Sheet("mechanized", [("transport", 2), ("fireSupport", 2), ("platform", 4)]);
        Assert.Empty(s.Issues);
        Assert.Equal((40.0, 30.0, 110.0, 70.0), (V(s, "maneuver"), V(s, "fire"), V(s, "shock"), V(s, "weight")));
        // ART+CAV : Couverture = Portée (2, 3, 3, 4), Raid et Accompagnement = Manœuvre.
        var c = Sheet("selfPropelled", [("raid", 2), ("cover", 4), ("escort", 2)]);
        Assert.Equal((4.0, 50.0), (V(c, "range"), V(c, "maneuver")));
        Assert.Contains(Sheet("armoredCavalry", [("screen", 3)]).Issues, i => i.Contains("> 8"));
    }

    [Fact]
    public void Levitation_follows_the_movement_rule()
    {
        // n° 1139 : lévitation Manœuvre +20, Protection −10 ; modes du parent motorisé (n° 1159).
        var s = Sheet("mechanized", [("movement", 2)]);
        Assert.Equal((80.0, 40.0), (V(s, "maneuver"), V(s, "protection")));
        Assert.Equal(["roues", "lévitation"], TestData.Catalog.ModuleFamilies.Family("selfPropelled").Dimensions!.First(d => d.Id == "movement").Options);
    }

    [Fact]
    public void Ground_dotations_have_no_module_protection()
    {
        // La protection en cases (n° 1058, 1065) vaut pour les modules ; les dotations ont leur attribut Protection.
        foreach (var family in TestData.Catalog.ModuleFamilies.Families.Where(f => f.Ground))
            Assert.DoesNotContain(ModuleDesigner.DimensionsOf(family), d => d.Id == ModuleDesigner.Protection);
        Assert.Equal(0, Sheet("mechanized").ProtectionCells);
    }

    [Fact]
    public void Combat_values_follow_the_v1_table()
    {
        // n° 1182 : valeur de combat (et non prix, n° 1175) ; le triangle ne la change pas, +1 par cran de Communications ou de Détection au-delà du premier.
        // La dotation de commandement (SIG, n° 1174) est reconnue à sa propriété, pas à son identifiant.
        string signal = TestData.Catalog.ModuleFamilies.Families.Single(f => f.Properties.Any(p => p.Id == "toeCompanies")).Id;
        var expected = new (string Family, double Value)[]
        {
            ("infantry", 4), ("cavalry", 6), ("armored", 8), ("artillery", 6), (signal, 3), ("medical", 3), ("repair", 3), ("train", 2),
            ("mechanized", 8), ("armoredCavalry", 9), ("armoredArtillery", 9), ("selfPropelled", 8), ("assaultTroops", 6),
        };
        foreach (var (family, value) in expected) Assert.Equal(value, V(Sheet(family), "value"));
        Assert.Equal(8.0, V(Sheet("mechanized", [("transport", 4), ("fireSupport", 2), ("platform", 2)]), "value"));
        Assert.Equal(12.0, V(Sheet("mechanized", [("comms", 3), ("detection", 3)]), "value"));
        Assert.All(TestData.Catalog.ModuleFamilies.Families, f => Assert.DoesNotContain(f.Properties, p => p.Id == "price" || p.Label == "Prix"));
    }

    [Fact]
    public void Mixed_batteries_keep_the_precision_saturation_slider()
    {
        // n° 1184 : ART+BLD et ART+CAV gardent Précision ↔ Saturation.
        foreach (var family in new[] { "armoredArtillery", "selfPropelled" })
        {
            var s = ModuleDesigner.Compute(TestData.Catalog.ModuleFamilies.Family(family), new ModuleDesign(family, "Mixte", 1, new Dictionary<string, int> { ["aim"] = 2 }));
            Assert.Equal((75.0, 25.0), (V(s, "saturation"), V(s, "precision")));
        }
    }
}
