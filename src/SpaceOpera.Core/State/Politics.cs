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

    /// <summary>Trésor de la nation, en argent. L'unité de départ est le travail d'une personne pendant un shift (n° 1839).</summary>
    public long Money { get; set; }
    /// <summary>Exercices : choix de la nation, payé en condensat, qui relève le plafond d'entraînement à quai (n° 1936).</summary>
    public bool Exercises { get; set; }
    /// <summary>Part de son excédent, sur 100, que la nation dédie à l'export. Avec la part d'import, elle fait office d'accord commercial (n° 1838).</summary>
    public int ExportShare { get; set; }
    /// <summary>Part de sa demande, sur 100, que la nation tolère de couvrir par l'import (n° 1838).</summary>
    public int ImportShare { get; set; }
    /// <summary>Revenu du dernier shift : ce que les ventes de la nation lui ont rapporté (n° 1868). Salaires, impôts et taxes viendront en tranche 3.</summary>
    public long Revenue { get; set; }
    /// <summary>Tempérament, si un Synthétique incarne la Charge de cette nation (n° 1926) ; null si personne ne décide pour elle.</summary>
    public NationTemper? Temper { get; set; }
    /// <summary>
    /// Tempérament qui règle ses choix en ce moment : le sien, ou l'humeur du moment pour une chaotique (n° 2046). Tant
    /// qu'aucune humeur n'est tirée, une chaotique juge comme l'équilibrée.
    /// </summary>
    public NationTemper? Judgement => Temper == NationTemper.Chaotic ? Memory?.Mood ?? NationTemper.Balanced : Temper;
    /// <summary>Cycle de la dernière décision du Synthétique.</summary>
    public long? DecidedAt { get; set; }
    /// <summary>Ce que le Synthétique retient d'une décision à l'autre ; null tant qu'il n'a rien décidé.</summary>
    public NationMemory? Memory { get; set; }
}

/// <summary>
/// Région : échelon politique d'une nation dans une constellation, avec sa capitale (n° 1797). Une province seule
/// dans une constellation forme sa propre région et en est la capitale.
/// </summary>
public sealed record Region(string Nation, string Constellation, string Capital);

/// <summary>Ligue de nations mineures (n° 1765, 1808), avec sa caisse commune, que la porte-parole engage (n° 1801).</summary>
public sealed record League(string Id, string Name, IReadOnlyList<string> Members)
{
    /// <summary>Caisse commune, en argent : chaque membre y verse une part de son revenu en fin de shift (n° 1868).</summary>
    public long Treasury { get; set; }
}
