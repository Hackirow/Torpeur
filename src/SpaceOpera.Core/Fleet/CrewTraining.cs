namespace SpaceOpera.Core.Fleet;

using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Entraînement des équipages, sixième des sept systèmes de cycle (n° 1818). S'entraînent les équipages à quai chez
/// eux : dans un système qui est une province de leur nation. À chaque cycle, dans chaque système :
/// <list type="number">
/// <item>l'effectif est complété ; une recrue arrive à 0 point, et l'équipage prend la moyenne pondérée (n° 1622, 1940, 1941) ;</item>
/// <item>trois appuis relèvent le plafond : l'école, les exercices et les instructrices (n° 1936 à 1938) ;</item>
/// <item>l'équipage gagne 2 points, jusqu'à son plafond (n° 1700). Au-delà, seul le combat fait progresser.</item>
/// </list>
/// Un appui rare va d'abord aux équipages les plus avancés : ils finissent plus vite et libèrent la place.
/// </summary>
public sealed class CrewTraining(World world, IReadOnlyDictionary<string, BuildingDef> buildings) : ICycleSystem
{
    public const int PointsPerCycle = 2;
    /// <summary>Plafond à quai, sans aucun appui, puis ce que chaque appui ajoute (n° 1936).</summary>
    public const int BaseCap = 10, SchoolBonus = 10, ExerciseBonus = 5, InstructorBonus = 5;
    public const int MaxCap = BaseCap + SchoolBonus + ExerciseBonus + InstructorBonus;

    /// <summary>Ressource des exercices, et quantité par cycle et par 100 marins (n° 1938).</summary>
    public const string ExerciseResource = "condensate";
    public const int ExerciseCost = 20;

    /// <summary>Un équipage de rang Éprouvée (40 points) ou plus en instruit jusqu'à cinq (n° 1938).</summary>
    public const int InstructorExperience = 40, CrewsPerInstructor = 5;

    public string Name => "Training";

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        foreach (var system in world.Systems.Where(s => s.Owner is not null))
        {
            var docked = world.ForcesIn(system.Id).Where(f => f.Nation == system.Owner).SelectMany(world.ShipsOf)
                .Where(s => s.Fate == ShipFate.InService).OrderBy(s => s.Id).ToList();
            if (docked.Count == 0) continue;
            foreach (var ship in docked) Replenish(ship, cycle, journal);
            Train(system, docked, cycle, journal);
        }
    }

    private void Replenish(Ship ship, long cycle, BattleJournal journal)
    {
        var crew = ship.Crew;
        int recruits = crew.Complement - crew.Size;
        if (recruits <= 0) return;
        crew.Experience = crew.Experience * crew.Size / crew.Complement;
        crew.Size = crew.Complement;
        journal.Add(Int(cycle), Name, "CrewReplenished", ship.Id, -1, null, recruits, crew.Experience);
    }

    private void Train(StarSystem system, List<Ship> docked, long cycle, BattleJournal journal)
    {
        var planets = world.Planets.Where(p => p.System == system.Id).ToList();
        int places = planets.SelectMany(p => p.Buildings).Sum(Places);
        int lessons = docked.Count(s => s.Crew.Experience >= InstructorExperience) * CrewsPerInstructor;
        bool exercises = world.Nation(system.Owner!).Exercises;

        foreach (var ship in docked.Where(s => s.Crew.Experience < MaxCap).OrderByDescending(s => s.Crew.Experience).ThenBy(s => s.Id))
        {
            var crew = ship.Crew;
            // Les appuis possibles, puis le plafond qu'ils donnent ensemble. L'équipage ne prend un appui que s'il lui
            // permet de progresser : au plafond, il laisse la place d'école, l'instructrice et le condensat aux autres.
            bool school = places >= crew.Size, instructor = lessons > 0;
            long fuel = ((long)crew.Size * ExerciseCost + 99) / 100;
            bool exercise = exercises && planets.Sum(p => p.Stock(ExerciseResource)) >= fuel;
            int cap = BaseCap + (school ? SchoolBonus : 0) + (exercise ? ExerciseBonus : 0) + (instructor ? InstructorBonus : 0);
            if (cap != crew.TrainingCap)
            {
                crew.TrainingCap = cap;
                journal.Add(Int(cycle), Name, "TrainingCapSet", ship.Id, -1, null, cap, school ? 1 : 0, exercise ? 1 : 0, instructor ? 1 : 0);
            }
            if (crew.Experience >= cap) continue;

            if (school) places -= crew.Size;
            if (instructor) lessons--;
            if (exercise) Burn(planets, fuel, ship, cycle, journal);
            int before = crew.Experience;
            crew.Experience = Math.Min(cap, before + PointsPerCycle);
            journal.Add(Int(cycle), Name, "CrewTrained", ship.Id, -1, null, crew.Experience - before, crew.Experience);
        }
    }

    /// <summary>Marins qu'une école forme à la fois : ses équipes pourvues, au taux d'énergie du cycle (n° 1937).</summary>
    private int Places(Building building) => buildings[building.Kind].CrewPlaces * building.Teams * building.LastSupply / 100;

    private void Burn(List<Planet> planets, long fuel, Ship ship, long cycle, BattleJournal journal)
    {
        journal.Add(Int(cycle), Name, "ExerciseFuelBurnt", ship.Id, -1, null, fuel);
        foreach (var planet in planets)
        {
            long taken = Math.Min(fuel, planet.Stock(ExerciseResource));
            if (taken <= 0) continue;
            planet.Add(ExerciseResource, -taken);
            fuel -= taken;
        }
    }

    private static int Int(long cycle) => (int)Math.Min(int.MaxValue, cycle);
}
