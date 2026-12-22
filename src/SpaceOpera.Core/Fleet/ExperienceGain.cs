namespace SpaceOpera.Core.Fleet;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Journal;

/// <summary>
/// Gain d'expérience d'une bataille (n° 1700) : intensité (0 à 10) + 2 si le vaisseau survit ; environ dix
/// batailles dures mènent de Rodée à Illustre. Plafond 100 (n° 1621).
/// </summary>
public static class ExperienceGain
{
    public const int SurvivalBonus = 2;

    public static int Of(ShipBattleReport report) =>
        report.Intensity + (report.Status is ShipStatus.Active or ShipStatus.Escaped ? SurvivalBonus : 0);

    /// <summary>
    /// Reporte le bilan sur le vaisseau durable : expérience, effectif, cases et sort ; une ligne de carrière
    /// « battle » et l'événement ExperienceGained (vaisseau ; gain, expérience, rang) au journal.
    /// </summary>
    public static void Apply(Ship ship, ShipBattleReport report, long cycle, BattleJournal journal, EventId? cause = null)
    {
        int gain = Of(report);
        ship.Crew.Experience = Math.Min(CrewExperience.Max, ship.Crew.Experience + gain);
        ship.Crew.Size = Math.Max(0, ship.Crew.Size - report.CrewLost);
        ship.Fate = report.Status switch
        {
            ShipStatus.Destroyed => ShipFate.Destroyed,
            ShipStatus.Wreck => ShipFate.Wreck,
            _ => ship.Fate,
        };
        ship.Career.Add(new CareerEntry(cycle, "battle", gain));
        journal.Add((int)Math.Min(int.MaxValue, cycle), "Fleet", "ExperienceGained", ship.Id, -1, cause,
            gain, ship.Crew.Experience, (int)CrewExperience.RankOf(ship.Crew.Experience));
    }
}
