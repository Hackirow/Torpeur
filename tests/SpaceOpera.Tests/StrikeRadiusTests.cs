namespace SpaceOpera.Tests;

using SpaceOpera.Data;

/// <summary>N° 1659 : rayon de frappe du bombardier au moins double de la plus longue portée de bord.</summary>
public class StrikeRadiusTests
{
    [Fact]
    public void Reference_bomber_reaches_twice_the_launcher_range()
    {
        var bomber = TestData.Catalog.Parasites["bomber.mk1"];
        Assert.Equal(400, bomber.StrikeRadius, 6);
        Assert.Empty(DesignValidator.ValidateStrikeRadius(TestData.Catalog));
    }

    [Fact]
    public void Short_bomber_is_rejected()
    {
        var bomber = TestData.Catalog.Parasites["bomber.mk1"];
        var parasites = TestData.Catalog.Parasites.ToDictionary(kv => kv.Key, kv => kv.Value);
        parasites[bomber.Id] = bomber with { EnduranceImpulses = 20 };
        var catalog = new Catalog { Components = TestData.Catalog.Components, Designs = TestData.Catalog.Designs, Weapons = TestData.Catalog.Weapons, Parasites = parasites };
        Assert.Contains(DesignValidator.ValidateStrikeRadius(catalog), e => e.Contains("bomber.mk1") && e.Contains("1659"));
    }
}
