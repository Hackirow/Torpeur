namespace SpaceOpera.Ui;

using Avalonia.Media;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;

/// <summary>
/// Couleurs de la direction artistique (n° 389, 390, 393) : vue des capteurs sur faux-noir, textes en faux-blanc,
/// camps par la couleur de l'empire, alerte en rose vif, sélection en chartreuse.
/// </summary>
public static class Palette
{
    public static readonly Color FauxNoir = Color.Parse("#10161B");
    public static readonly Color FauxBlanc = Color.Parse("#ECE9E0");
    public static readonly Color Chartreuse = Color.Parse("#A8D600");
    public static readonly Color Rose = Color.Parse("#FF3D7F");

    /// <summary>Empires (n° 319) : Sévérane, Hollmark, Rudna, Sipéhr ; barbares au-delà.</summary>
    public static readonly Color[] Empires =
    [
        Color.Parse("#7A1F3D"), Color.Parse("#157A73"), Color.Parse("#C2551C"), Color.Parse("#3A3A8F"),
    ];
    public static readonly Color Barbarians = Color.Parse("#7D7468");

    public static Color OfSide(SideId side) => side.Value >= 0 && side.Value < Empires.Length ? Empires[side.Value] : Barbarians;

    /// <summary>État d'un secteur sur la fiche (n° 549, 551) : vert, orange, rouge, noir.</summary>
    public static Color Of(SectorCondition condition) => condition switch
    {
        SectorCondition.Intact => Color.Parse("#3FA34D"),
        SectorCondition.Damaged => Color.Parse("#E8902A"),
        SectorCondition.Critical => Color.Parse("#D6402B"),
        _ => Colors.Black,
    };

    public static IBrush Brush(Color c) => new SolidColorBrush(c);
}

/// <summary>Lettres des types de coques (n° 334) ; parasites C, B, N.</summary>
public static class HullLetters
{
    public static string Of(HullCategory hull) => hull switch
    {
        HullCategory.Battleship => "B",
        HullCategory.Cruiser => "C",
        HullCategory.Escort => "E",
        HullCategory.Carrier => "P",
        HullCategory.Transport => "T",
        HullCategory.Patrol => "L",
        HullCategory.Fighter => "C",
        HullCategory.Bomber => "B",
        HullCategory.Shuttle => "N",
        _ => "?",
    };

    public static string Of(ParasiteRole role) => role switch
    {
        ParasiteRole.Fighter => "C",
        ParasiteRole.Bomber => "B",
        ParasiteRole.Recon => "R", // reconnaissance (JB, 8/12 : R plutôt que E, pris par l'escorteur)
        _ => "N",
    };
}
