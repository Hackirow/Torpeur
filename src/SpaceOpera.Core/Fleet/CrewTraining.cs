namespace SpaceOpera.Core.Fleet;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Entraînement des équipages (n° 1622, 1700, 1819) : système de cycle isolé, 2 points par cycle jusqu'au plafond
/// de l'équipage, de 10 à 30 (30 par défaut) ; au-delà, seul le combat fait progresser. La liste des vaisseaux à
/// l'entraînement (caserne, arsenal) vient de l'appelant ; l'orchestrateur le joue en sixième des sept systèmes
/// (n° 1818), ce que ce système ne fixe pas lui-même.
/// </summary>
public sealed class CrewTraining(Func<IEnumerable<Ship>> trainees) : ICycleSystem
{
    /// <summary>
    /// Entraînement branché sur l'état de partie. S'entraînent les vaisseaux d'une force à quai chez elle : dans un
    /// système, et ce système est une province de sa nation. Une force en route ou à l'étranger ne s'entraîne pas.
    /// </summary>
    public static CrewTraining For(State.World world) => new(() => world.Forces
        .Where(f => f.Location is not null && world.System(f.Location).Owner == f.Nation)
        .SelectMany(world.ShipsOf));

    public const int PointsPerCycle = 2, MinCap = 10, MaxCap = 30, DefaultCap = MaxCap;

    public string Name => "Training";

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        foreach (var ship in trainees().Where(s => s.Fate == ShipFate.InService).OrderBy(s => s.Id))
        {
            int before = ship.Crew.Experience;
            int cap = Math.Clamp(ship.Crew.TrainingCap, MinCap, MaxCap);
            if (before >= cap) continue;
            ship.Crew.Experience = Math.Min(cap, before + PointsPerCycle);
            journal.Add((int)Math.Min(int.MaxValue, cycle), Name, "CrewTrained", ship.Id, -1, null,
                ship.Crew.Experience - before, ship.Crew.Experience);
        }
    }
}
