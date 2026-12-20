namespace SpaceOpera.Core.Definitions;

using SpaceOpera.Core.Geometry;

/// <summary>
/// Classes de station militaire (n° 660, 671) : forts à la Vauban de 4, 5 ou 6 bastions.
/// La taille de l'icône sur la carte suit la taille du modèle.
/// </summary>
public enum StationClass { Bastion, Fort, Citadelle }

/// <summary>
/// Stations (n° 1367, remplace 687 et 689) : trois flancs A, B, C et un cœur, pas de propulsion. Chaque flanc tient
/// deux faces voisines de l'hexagone et peut porter un déflecteur. La station ne se déplace pas, tourne par sixièmes
/// de tour (n° 1361) et sert les armes de tous ses flancs.
/// Retenu (CODE) : les flancs réutilisent les secteurs du vaisseau, A = <see cref="Sector.Bow"/>,
/// B = <see cref="Sector.Starboard"/>, C = <see cref="Sector.Port"/> ; une station n'a pas de secteur de poupe.
/// </summary>
public static class Stations
{
    /// <summary>
    /// Cap initial d'une station : la première face du flanc A, au nord-ouest. Le flanc A regarde donc le haut de la
    /// carte (faces nord-ouest et nord-est), B le sud-est, C le sud-ouest. Elle tourne ensuite par sixièmes de tour.
    /// </summary>
    public const int Facing = 5;

    /// <summary>Les trois flancs, dans le sens horaire à partir du cap.</summary>
    public static readonly Sector[] Flanks = [Sector.Bow, Sector.Starboard, Sector.Port];

    public static int Bastions(StationClass c) => c switch
    {
        StationClass.Bastion => 4,
        StationClass.Fort => 5,
        _ => 6,
    };

    /// <summary>Secteur d'un nom de flanc du JSON (a, b, c), ou null.</summary>
    public static Sector? FromFlank(string name) => name.ToLowerInvariant() switch
    {
        "a" => Sector.Bow,
        "b" => Sector.Starboard,
        "c" => Sector.Port,
        _ => null,
    };

    /// <summary>Nom affiché d'un secteur de station.</summary>
    public static string FlankName(Sector sector) => sector switch
    {
        Sector.Bow => "Flanc A",
        Sector.Starboard => "Flanc B",
        Sector.Port => "Flanc C",
        _ => "Cœur",
    };

    /// <summary>Flanc que porte une face, pour une station dont le cap est <paramref name="facing"/> : deux faces par flanc.</summary>
    public static Sector FlankOfFace(int facing, int face) => Flanks[Hex.NormalizeFace(face - facing) / 2];

    /// <summary>
    /// Flanc exposé à une menace venant de <paramref name="threat"/>. Retenu (CODE), provisoire : sur la limite entre
    /// deux flancs, la première face dans l'ordre des faces l'emporte ; une menace dans le même hexagone (contact à
    /// portée 0, n° 1368) touche le flanc A.
    /// </summary>
    public static Sector ExposedFlank(Hex position, int facing, Hex threat)
    {
        var faces = position.FacesToward(threat);
        return faces.Count == 0 ? Sector.Bow : FlankOfFace(facing, faces[0]);
    }
}
