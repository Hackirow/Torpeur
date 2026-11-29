namespace SpaceOpera.Tests;

using SpaceOpera.Core.Random;

/// <summary>Aléa compté par usage (n° 297, P12).</summary>
public class RngTests
{
    [Fact]
    public void Same_key_gives_same_draw()
        => Assert.Equal(Rng.Draw(42, DrawPurpose.Hit, 3, 7, 0), Rng.Draw(42, DrawPurpose.Hit, 3, 7, 0));

    [Fact]
    public void Each_key_component_changes_the_draw()
    {
        ulong reference = Rng.Draw(42, DrawPurpose.Hit, 3, 7, 0);
        Assert.NotEqual(reference, Rng.Draw(43, DrawPurpose.Hit, 3, 7, 0));
        Assert.NotEqual(reference, Rng.Draw(42, DrawPurpose.Damage, 3, 7, 0));
        Assert.NotEqual(reference, Rng.Draw(42, DrawPurpose.Hit, 4, 7, 0));
        Assert.NotEqual(reference, Rng.Draw(42, DrawPurpose.Hit, 3, 8, 0));
        Assert.NotEqual(reference, Rng.Draw(42, DrawPurpose.Hit, 3, 7, 1));
    }

    [Fact]
    public void Known_value_is_stable_across_versions()
    {
        // Valeur dorée : si elle change, toutes les batailles enregistrées changent.
        Assert.Equal(GoldenDraw, Rng.Draw(1, DrawPurpose.Hit, 1, 1, 1));
    }

    private const ulong GoldenDraw = 13544617766638884673UL; // fixée au premier passage, voir ci-dessous

    [Fact]
    public void Uniform_is_roughly_uniform()
    {
        const int n = 100_000;
        var buckets = new int[10];
        for (int i = 0; i < n; i++) buckets[(int)(Rng.Uniform(5, DrawPurpose.Scenario, 0, 0, i) * 10)]++;
        double chi2 = buckets.Sum(b => Math.Pow(b - n / 10.0, 2) / (n / 10.0));
        Assert.True(chi2 < 27.9, $"khi-deux {chi2:0.0} pour 9 degrés de liberté"); // seuil à 0,1 %
    }

    [Fact]
    public void Below_stays_in_range()
    {
        for (int i = 0; i < 10_000; i++)
        {
            int x = Rng.Below(9, DrawPurpose.Cell, 2, 3, i, 7);
            Assert.InRange(x, 0, 6);
        }
    }
}
