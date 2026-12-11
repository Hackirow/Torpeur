namespace SpaceOpera.Tests;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Data;

/// <summary>Glossaire du joueur (n° 882), rédigé par LORE.</summary>
public class GlossaryTests
{
    [Fact]
    public void Glossary_covers_the_combat_hulls_and_weapon_families()
    {
        var catalog = TestData.Catalog;
        Assert.NotEmpty(catalog.Glossary);
        foreach (var hull in new[] { HullCategory.Escort, HullCategory.Cruiser, HullCategory.Battleship, HullCategory.Carrier })
            Assert.NotNull(catalog.Term(Glossary.KeyOf(hull)));
        foreach (var family in new[] { WeaponFamily.Cannon, WeaponFamily.Ray, WeaponFamily.Launcher })
            Assert.NotNull(catalog.Term(Glossary.KeyOf(family)));
        Assert.All(catalog.Glossary.Values, t => Assert.InRange(t.Definition.Length, 1, Glossary.MaxDefinitionLength));
    }

    [Fact]
    public void Duplicate_keys_and_long_definitions_are_rejected()
    {
        string json = $$"""
        { "terms": [
          {"id": "a", "term": "A", "definition": "un"},
          {"id": "a", "term": "A bis", "definition": "deux"},
          {"id": "b", "term": "B", "definition": "{{new string('x', 161)}}"}
        ] }
        """;
        var error = Assert.Throws<CatalogException>(() => CatalogLoader.LoadGlossary(json));
        Assert.Contains("clé en double a", error.Message);
        Assert.Contains("trop longue", error.Message);
    }
}
