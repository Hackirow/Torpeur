namespace SpaceOpera.Ui;

using Avalonia.Media;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;

/// <summary>
/// Couleurs de la direction artistique (n° 389, 390, 393) : vue des capteurs sur faux-noir, textes en faux-blanc,
/// camps par la couleur de la nation, alerte en rose vif, sélection en chartreuse.
/// </summary>
public static class Palette
{
    public static readonly Color FauxNoir = Color.Parse("#10161B");
    public static readonly Color FauxBlanc = Color.Parse("#ECE9E0");
    public static readonly Color Chartreuse = Color.Parse("#A8D600");
    public static readonly Color Rose = Color.Parse("#FF3D7F");

    /// <summary>Nations (n° 319, 1645) : Sévérane, Hollmark, Rudna, Sipéhr ; barbares au-delà.</summary>
    public static readonly Color[] Nations =
    [
        Color.Parse("#7A1F3D"), Color.Parse("#157A73"), Color.Parse("#C2551C"), Color.Parse("#3A3A8F"),
    ];
    public static readonly Color Barbarians = Color.Parse("#7D7468");

    /// <summary>Palette contrastée en option (n° 1424, Okabe et Ito), par emplacement du pool.</summary>
    public static readonly Color[] Contrasted =
    [
        Color.Parse("#E69F00"), Color.Parse("#56B4E9"), Color.Parse("#F0E442"),
        Color.Parse("#0072B2"), Color.Parse("#D55E00"), Color.Parse("#CC79A7"),
    ];

    /// <summary>Emplacement du pool des nations (n° 1354, 1645) : six emplacements ; le camp en tient lieu dans les scénarios.</summary>
    public static int SlotOf(SideId side) => ((side.Value % Contrasted.Length) + Contrasted.Length) % Contrasted.Length;

    public static Color OfSide(SideId side) => DisplayOptions.Contrast
        ? Contrasted[SlotOf(side)]
        : side.Value >= 0 && side.Value < Nations.Length ? Nations[side.Value] : Barbarians;

    /// <summary>Fond de l'écran : faux-noir (capteurs, par défaut) ou faux-blanc (option clair).</summary>
    public static Color Background => DisplayOptions.Light ? FauxBlanc : FauxNoir;
    /// <summary>Encre des traits et des textes posés sur le fond.</summary>
    public static Color Ink => DisplayOptions.Light ? FauxNoir : FauxBlanc;

    /// <summary>Encre d'une lettre posée sur un aplat : faux-noir sur une teinte claire, faux-blanc sinon (planche 2).</summary>
    public static Color InkOn(Color fill) =>
        (0.2126 * fill.R + 0.7152 * fill.G + 0.0722 * fill.B) / 255 > 0.5 ? FauxNoir : FauxBlanc;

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
