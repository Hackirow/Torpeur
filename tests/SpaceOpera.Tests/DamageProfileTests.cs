namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Data;

/// <summary>Trois valeurs de dégâts (n° 783) et identité de base des familles (n° 779).</summary>
public class DamageProfileTests
{
    private static WeaponDef Weapon(string id, WeaponFamily family, int shield, int pen, int hull, double range) =>
        new(id, family, shield, pen, hull, range, 0.7, 0, 0, 1, 0, false);

    [Theory]
    [InlineData(4, 4, DamageLeaning.Balanced)]
    [InlineData(5, 3, DamageLeaning.AntiShield)]
    [InlineData(2, 3, DamageLeaning.AntiHull)]
    public void Leaning_compares_shield_disruption_and_hull_destruction(int shield, int hull, DamageLeaning expected) =>
        Assert.Equal(expected, new DamageProfile(shield, 1, hull).Leaning);

    [Fact]
    public void Weapons_true_to_their_family_show_no_deviation()
    {
        var weapons = new[]
        {
            Weapon("l", WeaponFamily.Launcher, 4, 2, 4, 200),
            Weapon("c", WeaponFamily.Cannon, 4, 2, 3, 120),
            Weapon("r", WeaponFamily.Ray, 2, 3, 5, 60),
            Weapon("t", WeaponFamily.Torpedo, 1, 1, 9, 10), // hors du n° 779
        };
        Assert.Empty(WeaponIdentity.Deviations(weapons));
    }

    [Fact]
    public void Leaning_and_range_order_deviations_are_listed()
    {
        var weapons = new[]
        {
            Weapon("c", WeaponFamily.Cannon, 3, 3, 4, 80),
            Weapon("r", WeaponFamily.Ray, 2, 2, 3, 100),
        };
        var deviations = WeaponIdentity.Deviations(weapons);
        Assert.Equal(2, deviations.Count);
        Assert.Contains(deviations, d => d.StartsWith("c : penchant AntiHull", StringComparison.Ordinal));
        Assert.Contains(deviations, d => d.StartsWith("c (Cannon, portée 80) ne porte pas plus loin que r", StringComparison.Ordinal));
    }

    [Fact]
    public void Catalog_reads_the_new_names_and_the_legacy_ones()
    {
        const string json = """
        { "weapons": [
          {"id": "new", "family": "Cannon", "shieldDisruption": 5, "penetration": 2, "hullDestruction": 3, "range": 80, "accuracy": 0.6, "falloff": 0.5, "ammoPerShot": 1, "shotsPerImpulse": 1, "impulsesBetweenSalvos": 0, "canIntercept": false},
          {"id": "old", "family": "Cannon", "moduleDamage": 3, "shieldDamage": 5, "penetration": 2, "range": 80, "accuracy": 0.6, "falloff": 0.5, "ammoPerShot": 1, "shotsPerImpulse": 1, "impulsesBetweenSalvos": 0, "canIntercept": false}
        ] }
        """;
        var weapons = CatalogLoader.LoadWeapons(json);
        Assert.Equal(new DamageProfile(5, 2, 3), weapons["new"].Damage);
        Assert.Equal(weapons["new"].Damage, weapons["old"].Damage);
    }
}
