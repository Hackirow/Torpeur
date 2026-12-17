namespace SpaceOpera.Tests;

using SpaceOpera.Core.Design;

/// <summary>Dotations de support (n° 1149, 1153, 1167-1172) : Signal (SIG, ex-QG, n° 1174), Santé, Maintenance, Train.</summary>
public class SupportDotationTests
{
    private static ModuleSheet Sheet(string family, (string Id, int Value)[]? dims = null) =>
        ModuleDesigner.Compute(TestData.Catalog.ModuleFamilies.Family(family), new ModuleDesign(family, "Support", 1,
            new Dictionary<string, int>(), Dimensions: (dims ?? []).ToDictionary(d => d.Id, d => d.Value)));

    private static double V(ModuleSheet s, string id) => s.Line(id)!.Total!.Value;

    [Theory]
    [InlineData("signal", 80)]
    [InlineData("medical", 40)]
    [InlineData("repair", 40)]
    [InlineData("train", 40)]
    public void Reference_setting_matches_the_starting_values(string family, double communications)
    {
        // n° 1171 : Choc 10, Feu 10, Défense 30, Reco 30, Camouflage 40, Pénétration 10, Protection 20, poids 30, Cohésion 40,
        // Communications 40 (80 pour le Signal), Détection 40 ; Manœuvre 30 à la Marche, 60 sur Roues.
        var s = Sheet(family);
        Assert.Empty(s.Issues);
        Assert.Equal(new double[] { 10, 10, 30, 30, 40, 10, 20, 30, 40, communications, 40, 60 },
            new[] { "shock", "fire", "defense", "recon", "camouflage", "penetration", "protection", "weight", "cohesion", "communications", "detectionValue", "maneuver" }.Select(id => V(s, id)));
        var walking = Sheet(family, [("movement", 0)]);
        Assert.Equal((30.0, 0.0), (V(walking, "maneuver"), V(walking, "fuelPerMove")));
    }

    [Fact]
    public void The_signal_radio_sets_the_size_of_the_toe()
    {
        // n° 1167, 1172 : 16 compagnies (un régiment) au réglage de référence, +4 par cran de Capacité (radio).
        Assert.Equal(new double[] { 8, 12, 16, 20 }, new[] { 1, 2, 3, 4 }.Select(n => V(Sheet("signal", [("capacity", n), ("quality", 2)]), "toeCompanies")));
        Assert.Null(TestData.Catalog.ModuleFamilies.Family("signal").Dimensions!.FirstOrDefault(d => d.Id == "comms")); // pas de compagnie de transmission
    }

    [Fact]
    public void Medical_and_maintenance_save_points_with_a_quality()
    {
        // n° 1168, 1172 : capacité = facteur de soutien 4, +1 par cran ; qualité 50 %, +10 % par cran ; Mobilité Manœuvre +20.
        var s = Sheet("medical", [("capacity", 4), ("quality", 2), ("mobility", 2)]);
        Assert.Equal((5.0, 40.0, 60.0, 30.0), (V(s, "savedPerTurn"), V(s, "successChance"), V(s, "maneuver"), V(s, "weight")));
        var r = Sheet("repair", [("mobility", 3), ("quality", 2)]);
        Assert.Equal((80.0, 1.0), (V(r, "maneuver"), V(r, "kitsPerRepair")));
    }

    [Fact]
    public void The_train_transports_two_points_per_notch()
    {
        // n° 1169, 1172, 1207 : Vitesse Manœuvre +20, Transport +200 rations, munitions et condensat, +2 kits, Protection +20.
        var s = Sheet("train", [("speed", 2), ("transport", 4), ("plating", 2)]);
        Assert.Equal(new double[] { 1200, 1200, 1200, 12 }, new[] { "rationsTransported", "ammoTransported", "fuelTransported", "kitsTransported" }.Select(id => V(s, id)));
        Assert.Equal((40.0, 20.0), (V(s, "maneuver"), V(s, "protection")));
        Assert.Contains(Sheet("train", [("plating", 3)]).Issues, i => i.Contains("> 8"));
    }
}
