namespace SpaceOpera.Tests;

using SpaceOpera.Core.Design;

/// <summary>Dotation blindée (ex-cavalerie, n° 1117-1125, 1153) : escadron moyen chenillé de niveau 0, triangle Canon/Moteur/Blindage, Gabarit, Emport, équipage.</summary>
public class ArmoredDotationTests
{
    private static ModuleFamilyDef Family => TestData.Catalog.ModuleFamilies.Family("armored");

    private static ModuleSheet Sheet((string Id, int Value)[]? sliders = null, (string Id, int Value)[]? dims = null) =>
        ModuleDesigner.Compute(Family, new ModuleDesign("armored", "Escadron", 1,
            (sliders ?? []).ToDictionary(s => s.Id, s => s.Value), Dimensions: (dims ?? []).ToDictionary(d => d.Id, d => d.Value)));

    private static double V(ModuleSheet s, string id) => s.Line(id)!.Total!.Value;

    [Fact]
    public void Medium_tracked_squadron_matches_level_zero_values()
    {
        // n° 1123 : Choc 80, Feu 50, Défense 50, Reco 40, Camouflage 20, Pénétration 60, Protection 60 (Destruction retirée, n° 1162),
        // Manœuvre 60, poids 80 ; 40 soldats, 8 experts, 2 officiers ; 1 point de munitions par compagnie (n° 1164), 10 condensat par mouvement (n° 1201), 50 rations par tour, 1 par homme (n° 1199), 10 munitions emportées ; Cohésion 50 (n° 1124).
        var s = Sheet();
        Assert.Empty(s.Issues);
        Assert.Null(s.Line("carried")); // Emport retiré (n° 1160)
        Assert.Equal(new double[] { 80, 50, 50, 50, 40, 20, 60, 60, 60, 80, 10, 100, 10, 50, 2 },
            new[] { "shock", "fire", "defense", "cohesion", "recon", "camouflage", "penetration", "protection", "maneuver", "weight", "ammoPerCombat", "ammoCarried", "fuelPerMove", "rations", "officers" }.Select(id => V(s, id)));
        Assert.Equal((40, 8), (s.Sailors, s.Specialists));
        Assert.Equal("chenilles", ModuleDesigner.OptionLabel(Family.Dimensions!.First(d => d.Id == "movement"), s.Design));
        // n° 1136, 1137 : 8 points, 10 de condensat emporté ; plus de pièces sur les dotations (n° 1141).
        Assert.Equal((8.0, 100.0), (V(s, "value"), V(s, "fuelCarried"))); // 10 mouvements (rapport TEST n° 11)
        Assert.Null(s.Line("parts"));
    }

    [Fact]
    public void The_gauge_caps_the_sum_of_canon_engine_and_armor()
    {
        Assert.Contains(Sheet(dims: [("canon", 4)]).Issues, i => i.Contains("Gabarit"));
        Assert.Empty(Sheet(dims: [("canon", 4), ("gauge", 2)]).Issues);
        Assert.Contains(Sheet(dims: [("gauge", 0)]).Issues, i => i.Contains("Gabarit"));
        var heavy = Sheet(dims: [("gauge", 2), ("canon", 4), ("armor", 3)]);
        Assert.Equal((80.0, 80.0, 60.0, 100.0), (V(heavy, "penetration"), V(heavy, "protection"), V(heavy, "defense"), V(heavy, "weight")));
    }

    [Fact]
    public void Automation_cuts_the_crew_and_rations_and_framing_keeps_the_total()
    {
        // n° 1121 : 1 homme par véhicule = 10 hommes dont 2 officiers ; experts au prorata (Retenu CODE).
        var s = Sheet(dims: [("crewPerVehicle", 1)]);
        Assert.Equal((8, 1, 10.0, 12.0), (s.Sailors + s.Specialists, s.Specialists, V(s, "rations"), V(s, "value"))); // 1 ration par homme, officiers compris (n° 1199)
        var f = Sheet(sliders: [(ModuleDesigner.Automation, 2)]);
        Assert.Equal((48, 12, 75.0), (f.Sailors + f.Specialists, f.Specialists, V(f, "cohesion")));
    }

    [Fact]
    public void Movement_types_follow_the_review()
    {
        // n° 1139, 1159 : chenilles, roues ou lévitation ; lévitation Manœuvre +20, Protection −10 ; chenilles et roues neutres hors terrain.
        var hover = Sheet(dims: [("movement", 2)]);
        Assert.Equal((80.0, 50.0, 10.0), (V(hover, "maneuver"), V(hover, "protection"), V(hover, "fuelPerMove"))); // ×2 suspendu (n° 1164)
        Assert.Contains(Sheet(dims: [("movement", 3)]).Issues, i => i.Contains("Mouvement")); // marcheur lourd retiré (n° 1159)
        Assert.Equal(60.0, V(Sheet(dims: [("movement", 0)]), "maneuver"));
    }
}
