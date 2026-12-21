namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Data;

/// <summary>Arme de prédilection à 50/25/25 (n° 1617).</summary>
public class FavoredSharesTests
{
    [Theory]
    [InlineData("escort.ref1", 3, 6, 3)]
    [InlineData("cruiser.ref1", 6, 6, 12)]
    [InlineData("battleship.ref1", 24, 12, 12)]
    public void Reference_classes_follow_the_50_25_25_rule(string id, int cannon, int ray, int launcher)
    {
        var design = TestData.Catalog.Designs[id];
        var volumes = DesignValidator.WeaponVolumes(design, TestData.Catalog);
        Assert.Equal(cannon, volumes[WeaponFamily.Cannon]);
        Assert.Equal(ray, volumes[WeaponFamily.Ray]);
        Assert.Equal(launcher, volumes[WeaponFamily.Launcher]);
        Assert.Empty(DesignValidator.ValidateFavored(design, TestData.Catalog));
    }

    [Fact]
    public void A_class_that_changes_its_favored_family_must_change_its_weapons()
    {
        // Croiseur canonnier par doctrine de nation : le plan de référence ne suffit plus.
        var gunCruiser = TestData.Catalog.Designs["cruiser.ref1"] with { Favored = WeaponFamily.Cannon };
        Assert.Contains(DesignValidator.ValidateFavored(gunCruiser, TestData.Catalog), i => i.Contains("Cannon"));
    }

    [Fact]
    public void Classes_without_a_favored_family_are_not_checked()
    {
        foreach (var id in new[] { "patrol.ref1", "carrier.ref2", "bastion.ref1" })
            Assert.Empty(DesignValidator.ValidateFavored(TestData.Catalog.Designs[id], TestData.Catalog));
    }
}
