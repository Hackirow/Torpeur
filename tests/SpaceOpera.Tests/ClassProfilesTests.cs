namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Definitions;

/// <summary>Profils de valeur des classes sur 100, lus dans le catalogue (n° 730).</summary>
public class ClassProfilesTests
{
    private static readonly ProfileBook Book = ProfileBook.From(TestData.Catalog);

    [Fact]
    public void Every_design_has_a_profile_and_the_best_of_the_catalog_is_worth_100_on_each_axis()
    {
        Assert.Equal(TestData.Catalog.Designs.Count, Book.All.Count);
        for (int axis = 0; axis < ClassProfile.AxisNames.Count; axis++)
        {
            Assert.Equal(100, Book.All.Max(p => p.Axes[axis]));
            Assert.All(Book.All, p => Assert.InRange(p.Axes[axis], 0, 100));
        }
    }

    [Fact]
    public void Profiles_tell_the_classes_apart()
    {
        var battleship = Book.Of("battleship.ref1");
        var cruiser = Book.Of("cruiser.ref1");
        var escort = Book.Of("escort.ref1");
        Assert.True(battleship.FireVsCruiser > cruiser.FireVsCruiser && cruiser.FireVsCruiser > escort.FireVsCruiser);
        Assert.True(battleship.Resistance > cruiser.Resistance && cruiser.Resistance > escort.Resistance);
        // Un porteur vaut par ses chasseurs contre les parasites ; une station ne bouge pas.
        Assert.Equal(100, Book.Of("carrier.ref1").FireVsParasites);
        Assert.Equal(0, Book.Of("fort.ref1").Mobility);
    }

    [Fact]
    public void A_hull_category_has_the_average_profile_of_its_designs()
    {
        var patrols = Book.All.Where(p => p.Hull == HullCategory.Patrol).ToList();
        var average = Book.Average(HullCategory.Patrol)!;
        Assert.Equal((int)Math.Round(patrols.Average(p => p.Endurance)), average.Endurance);
        Assert.Null(Book.Average(HullCategory.Liner));
    }

    [Fact]
    public void Profiles_are_the_same_on_every_reading_of_the_catalog()
    {
        Assert.Equal(Book.All, ProfileBook.From(TestData.Catalog).All);
    }
}
