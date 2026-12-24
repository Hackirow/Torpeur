namespace SpaceOpera.Core.State;

/// <summary>Étoile d'un système (n° 1844). La binaire est traitée comme une seule source de lumière.</summary>
public enum StarKind { Red, Yellow, White, Blue, Binary }

/// <summary>Élément d'un système (n° 1835, 1845). La géante gazeuse compte comme une planète ; la lune partage l'orbite de son astre.</summary>
public enum BodyKind { Planet, Moon, AsteroidField, GasGiant }

/// <summary>Zone d'une orbite, selon son rang et l'étoile (n° 1844).</summary>
public enum OrbitZone { Hot, Temperate, Cold }

/// <summary>Type d'un corps (n° 420, 1847) : il donnera la part de chaque biome.</summary>
public enum BodyType { Temperate, Oceanic, Arid, Volcanic, Frozen, Barren, AsteroidField, GasGiant }

/// <summary>Biome naturel et stable d'un district (n° 1553).</summary>
public enum Biome { Plain, Forest, Mountain, Desert, Ice, Swamp, Volcanic, Water }

/// <summary>Part d'un biome sur un corps, en % de ses districts (n° 1847, 1856).</summary>
public sealed record BiomeShare(Biome Biome, int Share);

/// <summary>
/// Élément d'un système : planète, lune, champ d'astéroïdes ou géante gazeuse (n° 1845 à 1847). Le rang d'orbite se
/// compte depuis l'étoile. Taille, richesse et gravité valent 0 quand la règle n'en donne pas (géante gazeuse, taille
/// et gravité d'un champ d'astéroïdes).
/// </summary>
public sealed record Body(string Id, BodyKind Kind, int Rank, OrbitZone Zone, BodyType Type)
{
    /// <summary>Diamètre en districts (n° 402) : 8 à 16 pour une planète, 6 ou 8 pour une lune.</summary>
    public int Size { get; init; }
    /// <summary>Richesse en minéral, sur 100.</summary>
    public int Richness { get; init; }
    /// <summary>Gravité, sur 100, calculée par la taille et la richesse (n° 1846).</summary>
    public int Gravity { get; init; }
    /// <summary>Sans atmosphère : ni vent, ni fertilité, ni protection contre les tirs depuis l'espace (n° 1846).</summary>
    public bool Atmosphere { get; init; }
    /// <summary>Part de chaque biome, en %, total 100 ; vide pour une géante gazeuse, qui n'a aucun district (n° 1847).</summary>
    public IReadOnlyList<BiomeShare> Biomes { get; init; } = [];

    public int ShareOf(Biome biome) => Biomes.FirstOrDefault(b => b.Biome == biome)?.Share ?? 0;
}
