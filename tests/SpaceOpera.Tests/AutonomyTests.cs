using SpaceOpera.Core.Definitions;
using SpaceOpera.Data;

namespace SpaceOpera.Tests;

public class AutonomyTests
{
    private static readonly Catalog C = TestData.Catalog;

    [Fact]
    public void Generator_burn_follows_the_power_produced()
    {
        // Rapport TEST n° 11 : 5 condensat par emplacement de 120 charges et par step, au prorata de la puissance.
        Assert.Equal(30, Autonomy.FuelPerStep(720));
        Assert.Equal(27.6, Autonomy.FuelPerStep(720 * 0.92), 6);
    }

    [Fact]
    public void A_cruiser_holds_a_full_engagement_on_its_tanks()
    {
        // n° 1223 : un engagement dure au plus 3 cycles (60 steps) ; le croiseur le tient à pleine puissance sur ses réservoirs.
        // Les 10 cycles du n° 1227 (qui remplace le n° 1224) attendent la bascule des classes.
        var cruiser = Autonomy.Of(C, "cruiser.ref1");
        Assert.NotNull(cruiser.GeneratorSteps);
        Assert.True(cruiser.GeneratorSteps >= Autonomy.EngagementSteps, $"{cruiser.GeneratorSteps} steps à pleine puissance");
    }

    [Fact]
    public void Net_sorties_keep_the_generator_fed_for_a_full_engagement()
    {
        // Remarque de TEST : le générateur puise dans le même réservoir. carrier.ref2 : (6 000 − 60 × 30) ÷ 220 = 19,1 sorties (hangar 6 chasseurs, 6 bombardiers, 2 reconnaissances).
        var carrier = Autonomy.Of(C, "carrier.ref2");
        Assert.Equal(19.1, carrier.NetSorties!.Value, 1);
        // carrier.ref1 : (2 000 − 1 800) ÷ 240 = 0,8, soit moins d'une sortie complète après un engagement.
        Assert.True(Autonomy.Of(C, "carrier.ref1").NetSorties < 1);
    }

    [Fact]
    public void Every_design_reads_its_stocks()
    {
        foreach (var line in Autonomy.Of(C))
        {
            Assert.True(line.CannonImpulses is null || line.Ammo > 0, line.DesignId);
            Assert.True(line.FullSorties is null || line.FullSorties > 0, line.DesignId);
        }
    }
}
