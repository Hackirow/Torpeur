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
    public static Sector SectorOfFace(int facing, bool rolled, int face)
    {
        int relative = Hex.NormalizeFace(face - facing);
        if (relative == 0) return Sector.Bow;
        if (relative == 3) return Sector.Stern;
        bool starboard = relative < 3;
        if (rolled) starboard = !starboard;
        return starboard ? Sector.Starboard : Sector.Port;
    }

    /// <summary>
    /// Secteur exposé à une menace venant de <paramref name="threat"/>. Sur la limite entre deux faces, le flanc
    /// l'emporte sur la proue et sur la poupe (convention du n° 291). Retenu (CODE) : une menace dans le même hexagone
    /// (stack, n° 1362) touche tribord, ou bâbord si le vaisseau est retourné.
    /// </summary>
    public static Sector ExposedSector(Hex position, int facing, bool rolled, Hex threat)
    {
        var faces = position.FacesToward(threat);
        if (faces.Count == 0) return rolled ? Sector.Port : Sector.Starboard;
        var first = SectorOfFace(facing, rolled, faces[0]);
        if (faces.Count == 1 || first is Sector.Port or Sector.Starboard) return first;
        return SectorOfFace(facing, rolled, faces[1]);
    }

    /// <summary>
    /// Flanc dont le déflecteur reçoit un tir venant de <paramref name="threat"/> (n° 1360) : le déflecteur couvre les
    /// deux faces de son flanc ; null par la proue ou la poupe, qui restent sans bouclier.
    /// </summary>
    public static Sector? ShieldSide(Hex position, int facing, bool rolled, Hex threat)
    {
        var sector = ExposedSector(position, facing, rolled, threat);
        return sector is Sector.Port or Sector.Starboard ? sector : null;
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
