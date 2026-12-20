namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Classes de station militaire (n° 660, 671) : forts à la Vauban de 4, 5 ou 6 bastions.
/// La taille de l'icône sur la carte suit la taille du modèle.
/// </summary>
public enum StationClass { Bastion, Fort, Citadelle }

/// <summary>
/// Stations (n° 687, 689) : quatre secteurs cardinaux et un cœur commun, un déflecteur par côté, pas de propulsion.
/// Retenu (CODE), transitoire : les quatre côtés réutilisent les secteurs du vaisseau posés sur les faces de l'hexagone
/// (n° 1359), nord = proue (une face), est = tribord (deux faces), sud = poupe, ouest = bâbord. La station ne se
/// déplace pas, tourne par sixièmes de tour (n° 1361) et sert les armes de tous ses côtés. Les trois flancs de deux
/// faces du n° 1367 remplaceront ce découpage.
/// </summary>
public static class Stations
{
    /// <summary>
    /// Cap initial d'une station : la proue (le « nord ») vers la face nord-ouest. Elle tourne ensuite par sixièmes de
    /// tour (n° 758, 1361). Transitoire : les trois flancs du n° 1367 remplaceront les quatre côtés cardinaux.
    /// </summary>
    public const int Facing = 5;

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

    /// <summary>Montage déduit du secteur pour une arme de station : chasse au nord, retraite au sud, flanc à l'est et à l'ouest.</summary>
    public static Mount MountOf(Sector sector) => sector switch
    {
        Sector.Bow => Mount.Chase,
        Sector.Stern => Mount.Retreat,
        _ => Mount.Flank,
    };
}
