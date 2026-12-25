namespace SpaceOpera.Core.Movement;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Déplacements, premier des sept systèmes de cycle (n° 1818). Un ordre de mouvement fixe le trajet d'une force ;
/// chaque cycle, les forces en route avancent d'un cycle sur leur étape. Une force en route ne peut être ni jointe ni
/// redirigée (n° 179). À l'arrivée, le système lève une interruption d'arrivée ; si des forces d'autres nations sont
/// dans le même système, ou si une force y passe en feu libre (n° 1930), il lève un contact par force présente, que l'orchestrateur réunit en une scène (n° 1807).
/// Dire si ce contact est une bataille revient à la diplomatie (n° 1826), pas à ce système.
/// </summary>
public sealed class MovementSystem(World world) : ICycleSystem
{
    public string Name => "Movement";

    /// <summary>
    /// Ordre de mouvement : la force quitte son système pour <paramref name="destination"/>. Rend false, sans rien
    /// changer, si la force est déjà en route ou déjà sur place.
    /// </summary>
    /// <param name="departAt">Cycle du départ ; déjà venu ou non donné : elle part tout de suite.</param>
    public bool Order(string forceId, string destination, BattleJournal journal, long? departAt = null)
    {
        var force = world.Force(forceId);
        if (force.IsUnderway || force.Location is null || force.Location == destination) return false;
        if (departAt is { } later && later > world.Cycle)
        {
            var planned = new PlannedMove(destination, later);
            if (force.Planned == planned) return true;
            force.Planned = planned;
            journal.Add(Cycle(world.Cycle), Name, "DeparturePlanned", Index(force), SystemIndex(destination), null, later);
            return true;
        }
        Depart(force, destination, world.Cycle, journal);
        return true;
    }

    private void Depart(Force force, string destination, long cycle, BattleJournal journal)
    {
        var legs = RoutePlanner.Plan(world, force.Location!, destination, force.DiveSpeed);
        force.Planned = null;
        journal.Add(Cycle(cycle), Name, "ForceDeparted", Index(force), SystemIndex(force.Location!), null,
            SystemIndex(destination), legs.Sum(l => l.Cycles));
        force.Route.AddRange(legs);
        force.CyclesLeft = legs[0].Cycles;
        force.Location = null;
        foreach (var ship in world.ShipsOf(force)) ship.Location = null;
    }

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        // Les départs prévus pour ce cycle : la force avance dès maintenant, comme après un ordre immédiat.
        foreach (var force in world.Forces.Where(f => f.Planned is { } p && p.DepartAt <= cycle && f.Location is not null && f.Location != p.Destination))
            Depart(force, force.Planned!.Destination, cycle, journal);

        var arrivals = new List<Force>();
        foreach (var force in world.Forces.Where(f => f.IsUnderway))
        {
            if (--force.CyclesLeft > 0) continue;
            var done = force.Route[0];
            force.Route.RemoveAt(0);
            if (force.Route.Count > 0)
            {
                force.CyclesLeft = force.Route[0].Cycles;
                journal.Add(Cycle(cycle), Name, "LegCompleted:" + done.Kind, Index(force), -1, null, force.Route.Count);
                continue;
            }
            force.Location = done.Target;
            force.ArrivedAt = cycle;
            foreach (var ship in world.ShipsOf(force)) ship.Location = done.Target;
            journal.Add(Cycle(cycle), Name, "ForceArrived", Index(force), SystemIndex(done.Target), null);
            arrivals.Add(force);
        }

        foreach (var force in arrivals)
            raise(new Interrupt(InterruptKind.Arrival, cycle, Index(force), force.Name, force.Location));

        // Contact : un système où plusieurs nations sont présentes, et où une force vient d'arriver ou de passer en
        // feu libre (n° 1930).
        var seekers = world.Forces.Where(f => f.SeeksContact && f.Location is not null).ToList();
        foreach (var force in seekers) force.SeeksContact = false;
        foreach (var place in arrivals.Concat(seekers).Select(f => f.Location!).Distinct().OrderBy(SystemIndex))
        {
            var present = world.ForcesIn(place).ToList();
            if (present.Select(f => f.Nation).Distinct().Count() < 2) continue;
            foreach (var force in present)
                raise(new Interrupt(InterruptKind.Contact, cycle, Index(force), force.Name, place));
        }
    }

    private int Index(Force force) => world.Forces.IndexOf(force);

    private int SystemIndex(string id)
    {
        for (int i = 0; i < world.Systems.Count; i++)
            if (world.Systems[i].Id == id) return i;
        return -1;
    }

    private static int Cycle(long cycle) => (int)Math.Min(int.MaxValue, cycle);
}
