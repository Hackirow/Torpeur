namespace SpaceOpera.Core.Fleet;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Journal;

/// <summary>
/// Bilan d'un vaisseau à l'issue d'une bataille (n° 1815) : cases et stocks perdus, pertes d'équipage, intensité de
/// 0 à 10 (n° 1700) et statut final.
/// </summary>
public sealed record ShipBattleReport(int ShipId, int CellsLost, int StocksUsed, int CrewLost, int Intensity, ShipStatus Status)
{
    public const int EngagedPoints = 5, HitPoints = 5;

    /// <summary>Événements où le vaisseau tire ou est visé : il est engagé.</summary>
    private static readonly HashSet<string> FireEvents =
        new(["Hit", "Miss", "ShieldHit", "ArmorStopped", "MissileLaunched", "ParasitesLaunched"], StringComparer.Ordinal);
    /// <summary>Coups reçus qui le touchent, même arrêtés par le bouclier ou l'armure.</summary>
    private static readonly HashSet<string> HitEvents = new(["Hit", "ShieldHit", "ArmorStopped"], StringComparer.Ordinal);

    /// <summary>
    /// Bilan d'un vaisseau entre son état au départ et son état final. Intensité, Retenu (CODE) pour le n° 1700
    /// (« part de l'unité engagée et touchée ») : 5 points si le vaisseau a tiré ou a été visé, plus 5 × la part
    /// de ses cases perdues arrondie au-dessus, au moins 1 s'il a reçu un coup.
    /// </summary>
    public static ShipBattleReport From(ShipState before, ShipState after, BattleJournal journal)
    {
        int id = after.Id.Value;
        int cells = before.Components.Sum(c => c.Def.Volume);
        int lost = after.Components.Sum(c => c.CellsLost) - before.Components.Sum(c => c.CellsLost);
        int used = before.Components.Sum(c => c.Stock) - after.Components.Sum(c => c.Stock);
        int crewLost = before.Components.Sum(c => c.CrewPresent) - after.Components.Sum(c => c.CrewPresent);
        bool engaged = journal.Events.Any(e => FireEvents.Contains(e.Type) && (e.Source == id || e.Target == id));
        bool hit = journal.Events.Any(e => HitEvents.Contains(e.Type) && e.Target == id);
        int touched = cells == 0 ? 0 : (HitPoints * Math.Max(0, lost) + cells - 1) / cells;
        if (hit) touched = Math.Max(1, touched);
        int intensity = (engaged ? EngagedPoints : 0) + Math.Min(HitPoints, touched);
        return new ShipBattleReport(id, Math.Max(0, lost), Math.Max(0, used), Math.Max(0, crewLost), intensity, after.Status);
    }
}
