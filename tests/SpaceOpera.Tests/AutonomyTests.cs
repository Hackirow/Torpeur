using SpaceOpera.Core.Definitions;
using SpaceOpera.Data;

namespace SpaceOpera.Tests;

public class AutonomyTests
{
    private static readonly Catalog C = TestData.Catalog;

    [Fact]
    public void Generator_burn_follows_the_power_produced()
    {
        // Rapport TEST n° 11 : 5 condensat par emplacement de 12 charges et par heure, au prorata de la puissance.
        Assert.Equal(30, Autonomy.FuelPerHour(72));
        Assert.Equal(27.6, Autonomy.FuelPerHour(72 * 0.92), 6);
    }

    [Fact]
    public void A_cruiser_holds_a_full_engagement_on_its_tanks()
    {
        // n° 795 : un croiseur tient 72 h sur ses réservoirs, à la puissance mesurée en bataille (92 % du maximum).
        var cruiser = Autonomy.Of(C, "cruiser.ref1");
        Assert.NotNull(cruiser.GeneratorHours);
        Assert.True(cruiser.GeneratorHours / 0.92 >= 72, $"{cruiser.GeneratorHours} h à pleine puissance");
    }

    [Fact]
    public void Net_sorties_keep_the_generator_fed_for_a_full_engagement()
    {
        // Remarque de TEST : le générateur puise dans le même réservoir. carrier.ref2 : (6 000 − 2 160) ÷ 220 = 17,5 sorties.
        var carrier = Autonomy.Of(C, "carrier.ref2");
        Assert.Equal(17.5, carrier.NetSorties!.Value, 1);
        Assert.Equal(0, Autonomy.Of(C, "carrier.ref1").NetSorties);
    }

    [Fact]
    public void Every_design_reads_its_stocks()
    {
        foreach (var line in Autonomy.Of(C))
        {
            Assert.True(line.CannonRounds is null || line.Ammo > 0, line.DesignId);
            Assert.True(line.FullSorties is null || line.FullSorties > 0, line.DesignId);
        }
    }
}
