namespace SpaceOpera.Core.Geometry;

using SpaceOpera.Core.Definitions;

/// <summary>
/// Secteurs d'un vaisseau sur l'hexagone (n° 1359, transpose le n° 291) : le vaisseau regarde vers une face. La proue
/// est la face avant, la poupe la face arrière ; tribord prend les deux faces suivantes dans le sens horaire, bâbord
/// les deux autres.
/// </summary>
public static class HexArcs
{
    /// <summary>Secteur que porte une face, pour un vaisseau qui regarde vers <paramref name="facing"/>.</summary>
    public static Sector SectorOfFace(int facing, int face)
    {
        int relative = Hex.NormalizeFace(face - facing);
        if (relative == 0) return Sector.Bow;
        if (relative == 3) return Sector.Stern;
        return relative < 3 ? Sector.Starboard : Sector.Port;
    }

    /// <summary>
    /// Secteur exposé à une menace venant de <paramref name="threat"/>. Sur la limite entre deux faces, le flanc
    /// l'emporte sur la proue et sur la poupe (convention du n° 291). Retenu (CODE) : une menace dans le même hexagone
    /// (contact à portée 0, n° 1368) touche tribord.
    /// </summary>
    public static Sector ExposedSector(Hex position, int facing, Hex threat)
    {
        var faces = position.FacesToward(threat);
        if (faces.Count == 0) return Sector.Starboard;
        var first = SectorOfFace(facing, faces[0]);
        if (faces.Count == 1 || first is Sector.Port or Sector.Starboard) return first;
        return SectorOfFace(facing, faces[1]);
    }

    /// <summary>
    /// Flanc dont le déflecteur reçoit un tir venant de <paramref name="threat"/> (n° 1360) : le déflecteur couvre les
    /// deux faces de son flanc ; null par la proue ou la poupe, qui restent sans bouclier.
    /// </summary>
    public static Sector? ShieldSide(Hex position, int facing, Hex threat)
    {
        var sector = ExposedSector(position, facing, threat);
        return sector is Sector.Port or Sector.Starboard ? sector : null;
    }

    // Faces relatives au cap, par ordre d'ouverture de l'arc (n° 1405, Retenu CODE) : un arc de n faces prend les n
    // premières. Un arc qui s'élargit d'un seul côté le fait vers l'avant, puis vers tribord.
    private static readonly int[] Front = [0, 1, 5, 2, 4, 3];
    private static readonly int[] Back = [3, 2, 4, 1, 5, 0];
    private static readonly int[] StarboardOrder = [1, 2, 0, 3, 5, 4];
    private static readonly int[] PortOrder = [5, 4, 0, 3, 1, 2];

    /// <summary>
    /// Faces couvertes par un module (n° 1405), en masque de 6 bits sur les faces absolues. Vaisseau : une arme en
    /// chasse et un module de proue ou du cœur s'ouvrent depuis la proue, en retraite ou à la poupe depuis la poupe, sur
    /// un flanc depuis ses deux faces. Station (n° 1367) : un module de flanc s'ouvre depuis les deux faces de son flanc,
    /// un module du cœur depuis la proue. La taille vient de <paramref name="size"/>, selon que le module est sur un flanc.
    /// </summary>
    public static int CoveredFaces(int facing, Sector sector, Mount? mount, bool station, ArcSize size)
    {
        int[] order;
        bool flank;
        if (station && sector != Sector.Core)
        {
            int f = Array.IndexOf(Stations.Flanks, sector) * 2;
            order = [f, f + 1, f - 1, f + 2, f + 3, f - 2];
            flank = true;
        }
        else
        {
            var side = mount switch { Mount.Chase => Sector.Bow, Mount.Retreat => Sector.Stern, _ => sector };
            (order, flank) = side switch
            {
                Sector.Starboard => (StarboardOrder, true),
                Sector.Port => (PortOrder, true),
                Sector.Stern => (Back, false),
                _ => (Front, false),
            };
        }
        int mask = 0;
        for (int i = 0; i < size.Of(flank); i++) mask |= 1 << Hex.NormalizeFace(facing + order[i]);
        return mask;
    }

    /// <summary>
    /// Vrai si <paramref name="target"/> est dans les faces <paramref name="mask"/> : une cible sur la limite entre deux
    /// faces est dedans si l'une l'est ; le même hexagone l'est toujours (contact, n° 1368).
    /// </summary>
    public static bool Covers(Hex position, int mask, Hex target)
    {
        var faces = position.FacesToward(target);
        if (faces.Count == 0) return true;
        foreach (int face in faces)
            if ((mask & (1 << face)) != 0) return true;
        return false;
    }

    /// <summary>
    /// Vrai si <paramref name="target"/> est dans un arc de <paramref name="width"/> faces centré sur la face
    /// <paramref name="center"/> : 1 face en chasse ou en retraite, 3 faces pour les senseurs et les lanceurs (n° 1360).
    /// Une cible sur la limite de l'arc est dedans. Le même hexagone est toujours dans l'arc.
    /// </summary>
    public static bool InArc(Hex position, int center, int width, Hex target)
    {
        var faces = position.FacesToward(target);
        if (faces.Count == 0) return true;
        int half = (width - 1) / 2;
        foreach (int face in faces)
        {
            int relative = Hex.NormalizeFace(face - center);
            if (relative <= half || relative >= Hex.Faces - half) return true;
        }
        return false;
    }
}
