namespace SpaceOpera.Core.Fleet;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Entraînement des équipages (n° 1622, 1700) : système de cycle isolé, 2 points par cycle jusqu'à 40 ; au-delà,
/// seul le combat fait progresser. La liste des vaisseaux à l'entraînement (caserne, arsenal) vient de l'appelant ;
/// l'ordre des systèmes de cycle n'est pas fixé ici (ARC-P18).
/// </summary>
public sealed class CrewTraining(Func<IEnumerable<Ship>> trainees) : ICycleSystem
{
    public const int PointsPerCycle = 2, Cap = 40;

    public string Name => "Training";

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        foreach (var ship in trainees().Where(s => s.Fate == ShipFate.InService).OrderBy(s => s.Id))
        {
            int before = ship.Crew.Experience;
            if (before >= Cap) continue;
            ship.Crew.Experience = Math.Min(Cap, before + PointsPerCycle);
            journal.Add((int)Math.Min(int.MaxValue, cycle), Name, "CrewTrained", ship.Id, -1, null,
                ship.Crew.Experience - before, ship.Crew.Experience);
        }
    }
}
