namespace SpaceOpera.Core.Definitions;

/// <summary>
/// Définition en jeu, courte et écrite pour le joueur (n° 882), rédigée par LORE et reprise dans les infobulles.
/// <see cref="Id"/> : clé anglaise en minuscules, par famille (<c>hull.cruiser</c>, <c>weapon.ray</c>).
/// </summary>
public sealed record GlossaryTerm(string Id, string Term, string Definition);

public static class Glossary
{
    /// <summary>Longueur maximale d'une définition, pour tenir dans une infobulle.</summary>
    public const int MaxDefinitionLength = 160;

    public static string KeyOf(HullCategory hull) => "hull." + hull.ToString().ToLowerInvariant();
    public static string KeyOf(WeaponFamily family) => "weapon." + family.ToString().ToLowerInvariant();
}
