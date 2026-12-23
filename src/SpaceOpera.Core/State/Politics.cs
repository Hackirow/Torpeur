namespace SpaceOpera.Core.State;

/// <summary>Rang d'une nation : grande nation jouée, ou nation mineure (n° 1753).</summary>
public enum NationKind { Major, Minor }

/// <summary>
/// Nation : l'État (n° 1645), échelon de la galaxie, avec sa capitale (n° 1797), un système. Sa position sur les six
/// axes des valeurs (n° 1577), de −2 à +2 par axe (n° 1579), dans l'ordre : Juridique, Économique, Diplomatique,
/// Sociologique, Historique, Faucon ↔ Colombe. Elle viendra des lois en vigueur ; d'ici là, la situation la donne.
/// </summary>
public sealed record Nation(string Id, string Name, NationKind Kind, string Capital, IReadOnlyList<int>? Position = null)
{
    public const int Axes = 6;
}

/// <summary>
/// Région : échelon politique d'une nation dans une constellation, avec sa capitale (n° 1797). Une province seule
/// dans une constellation forme sa propre région et en est la capitale.
/// </summary>
public sealed record Region(string Nation, string Constellation, string Capital);

/// <summary>Ligue de nations mineures (n° 1765, 1808). Sa caisse commune (n° 1801) viendra avec la diplomatie.</summary>
public sealed record League(string Id, string Name, IReadOnlyList<string> Members);
