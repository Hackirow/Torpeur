namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Data;

public class ValidationTests
{
    [Fact]
    public void Reference_catalogue_is_valid()
    {
        foreach (var d in TestData.Catalog.Designs.Values)
            Assert.Empty(DesignValidator.Validate(d, TestData.Catalog));
    }

    [Fact]
    public void Sector_over_budget_is_rejected()
    {
        var bad = WithBow(TestData.Catalog.Designs["patrol.ref1"], cells: 1);
        Assert.Contains(DesignValidator.Validate(bad, TestData.Catalog), e => e.Contains("budget"));
    }

    [Fact]
    public void Sector_may_keep_free_cells()
    {
        // JB, 16/12 : les cases libérées par la conduite de tir restent libres, marge pour l'équilibrage.
        var design = TestData.Catalog.Designs["patrol.ref1"];
        var roomy = WithBow(design, cells: design.Sectors[Sector.Bow].Cells + 2);
        Assert.DoesNotContain(DesignValidator.Validate(roomy, TestData.Catalog), e => e.Contains("budget"));
    }

    [Fact]
    public void Weapon_without_matching_mount_is_rejected()
    {
        var design = TestData.Catalog.Designs["patrol.ref1"];
        var stern = design.Sectors[Sector.Stern];
        var wrong = stern with { Components = stern.Components.Select(p => p.ComponentId == "satcannon.mk1" ? p with { Mount = Mount.Flank } : p).ToList() };
        var bad = design with { Sectors = new Dictionary<Sector, SectorLayout>(design.Sectors) { [Sector.Stern] = wrong } };
        Assert.Contains(DesignValidator.Validate(bad, TestData.Catalog), e => e.Contains("montage"));
    }

    [Theory]
    [InlineData(Sector.Bow, Mount.Chase, true)]
    [InlineData(Sector.Stern, Mount.Retreat, true)]
    [InlineData(Sector.Port, Mount.Flank, true)]
    [InlineData(Sector.Starboard, Mount.Flank, true)]
    [InlineData(Sector.Bow, Mount.Flank, false)]
    [InlineData(Sector.Core, Mount.Flank, false)]
    public void Mounts_follow_their_sector(Sector sector, Mount mount, bool expected)
        => Assert.Equal(expected, DesignValidator.MountFits(sector, mount));

    private static ShipDesign WithBow(ShipDesign d, int cells) =>
        d with { Sectors = new Dictionary<Sector, SectorLayout>(d.Sectors) { [Sector.Bow] = d.Sectors[Sector.Bow] with { Cells = cells } } };
}
