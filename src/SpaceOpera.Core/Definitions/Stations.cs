namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Classes de station militaire (n° 660, 671) : forts à la Vauban de 4, 5 ou 6 bastions.
/// La taille de l'icône sur la carte suit la taille du modèle.
/// </summary>
public enum StationClass { Bastion, Fort, Citadelle }

/// <summary>
/// Stations (n° 687, 689) : quatre secteurs cardinaux et un cœur commun, un déflecteur par côté, pas de propulsion.
/// Retenu (CODE) : les secteurs cardinaux réutilisent les quatre arcs du vaisseau, la station gardant un cap fixe
/// vers le nord : nord = proue, est = tribord, sud = poupe, ouest = bâbord. Les arcs de 90° (n° 291) restent bornés
/// par les diagonales. Une station ne tourne pas, ne bascule pas et sert les armes de ses quatre côtés.
/// </summary>
public static class Stations
{
    /// <summary>Cap initial d'une station : la proue (le nord) vers +Y, le haut de la carte. Elle tourne ensuite par quarts de tour (n° 758).</summary>
    public const double Heading = Math.PI / 2;

    public static int Bastions(StationClass c) => c switch
    {
        StationClass.Bastion => 4,
        StationClass.Fort => 5,
        _ => 6,
    };

    /// <summary>Secteur d'un nom cardinal du JSON (north, east, south, west), ou null.</summary>
    public static Sector? FromCardinal(string name) => name.ToLowerInvariant() switch
    {
        "north" => Sector.Bow,
        "east" => Sector.Starboard,
        "south" => Sector.Stern,
        "west" => Sector.Port,
        _ => null,
    };

    /// <summary>Nom cardinal affiché d'un secteur de station.</summary>
    public static string CardinalName(Sector sector) => sector switch
    {
        Sector.Bow => "Nord",
        Sector.Starboard => "Est",
        Sector.Stern => "Sud",
        Sector.Port => "Ouest",
        _ => "Cœur",
    };

    /// <summary>
    /// Nom cardinal du côté où se trouve un secteur une fois la station tournée (n° 758) : un quart de tour en sens
    /// direct amène le nord (la proue) à l'ouest.
    /// </summary>
    public static string CardinalName(Sector sector, double heading)
    {
        if (sector == Sector.Core) return CardinalName(sector);
        int quarters = (int)Math.Round((heading - Heading) / (Math.PI / 2));
        int index = sector switch { Sector.Bow => 0, Sector.Starboard => 1, Sector.Stern => 2, _ => 3 };
        return CardinalName((((index - quarters) % 4 + 4) % 4) switch
        {
            0 => Sector.Bow, 1 => Sector.Starboard, 2 => Sector.Stern, _ => Sector.Port,
        });
    }

    /// <summary>Montage déduit du secteur pour une arme de station : chasse au nord, retraite au sud, flanc à l'est et à l'ouest.</summary>
    public static Mount MountOf(Sector sector) => sector switch
    {
        Sector.Bow => Mount.Chase,
        Sector.Stern => Mount.Retreat,
        _ => Mount.Flank,
    };
}
