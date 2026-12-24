namespace SpaceOpera.Core.State;

/// <summary>Domaine d'un rapport de ministre en tranche 2 (n° 1869).</summary>
public enum ReportDomain { Economy, Diplomacy, Colonies, Fleet }

/// <summary>
/// Rapport d'un ministre à sa nation (n° 382, 1869). Il est tiré du journal : chaque fait est une somme ou un compte
/// d'événements du shift, sous une clé stable (« sold:meal », « shortages »…). Il porte sa source et ses trois dates.
/// En tranche 2 il est sans biais, et il est rédigé puis reçu au dernier cycle du shift : les délais viendront avec
/// les communications, le biais avec les personnages.
/// </summary>
public sealed class Report
{
    /// <summary>Identifiant de la nation qui reçoit le rapport.</summary>
    public required string Nation { get; init; }
    public required ReportDomain Domain { get; init; }
    /// <summary>Qui rapporte. En tranche 2, le ministère du domaine.</summary>
    public required string Source { get; init; }
    /// <summary>Date des faits : premier cycle que le rapport couvre.</summary>
    public long Facts { get; init; }
    /// <summary>Date de rédaction : cycle où le rapport est clos. Null tant qu'il est en cours d'écriture.</summary>
    public long? Written { get; set; }
    /// <summary>Date de réception par la dirigeante. Null tant qu'il n'est pas remis.</summary>
    public long? Received { get; set; }
    /// <summary>Les faits, par clé, dans l'ordre des clés.</summary>
    public SortedDictionary<string, long> Lines { get; init; } = new(StringComparer.Ordinal);

    public void Add(string key, long value) => Lines[key] = Lines.GetValueOrDefault(key) + value;

    public long Line(string key) => Lines.GetValueOrDefault(key);
}
