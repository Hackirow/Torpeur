namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Movement;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;

/// <summary>Une force de la nation, telle que sa vue la montre : une copie.</summary>
/// <param name="Destination">Système où elle va, ou null si elle est à quai.</param>
/// <param name="CyclesLeft">Cycles jusqu'à sa destination ; 0 à quai.</param>
public sealed record OwnForce(string Id, string? Location, string? Destination, int CyclesLeft, int DiveSpeed, int ColonyShips,
    IReadOnlyList<Ship> Ships)
{
    public bool IsUnderway => Location is null;
}

/// <summary>
/// Vue d'une nation (n° 1926) : tout ce qu'une nation synthétique a le droit de lire pour décider. Ses forces et ses
/// colonies, la carte et les provinces (publiques), les relations, et le dernier état connu et daté du reste. Une
/// force ou une colonie étrangère se voit dans un système où la nation a une force ou une province. L'état de partie
/// reste privé : la décision ne peut donc pas tricher, même par erreur.
/// </summary>
public sealed class NationView
{
    private readonly World _world;
    private readonly NationMemory _memory;

    private NationView(World world, Nation nation, NationMemory memory)
    {
        _world = world;
        _memory = memory;
        Nation = nation.Id;
        Temper = nation.Judgement ?? NationTemper.Balanced;
        Capital = world.System(nation.Capital);
        Forces = [.. world.Forces.Where(f => f.Nation == nation.Id).Select(f => new OwnForce(f.Id, f.Location,
            f.IsUnderway ? f.Route[^1].Target : null, f.IsUnderway ? f.CyclesLeft + f.Route.Skip(1).Sum(l => l.Cycles) : 0,
            f.DiveSpeed, f.ColonyShips, [.. world.ShipsOf(f).Where(s => s.Fate == ShipFate.InService).Select(s => s.Copy())]))];
        OwnColonies = world.Colonies.Where(c => c.Nation == nation.Id).Select(c => c.System).ToHashSet(StringComparer.Ordinal);
    }

    public string Nation { get; }
    /// <summary>Tempérament qui règle la décision : pour une chaotique, son humeur du moment (n° 2046).</summary>
    public NationTemper Temper { get; }
    public StarSystem Capital { get; }
    public long Cycle => _world.Cycle;
    public IReadOnlyList<StarSystem> Systems => _world.Systems;
    public IReadOnlyList<OwnForce> Forces { get; }
    public IReadOnlySet<string> OwnColonies { get; }
    /// <summary>Objectifs retenus à la décision précédente.</summary>
    public IReadOnlyList<Objective> Current => _memory.Objectives;
    public IReadOnlyList<Sighting> Sightings => _memory.Sightings;
    public IReadOnlyList<KnownColony> KnownColonies => _memory.Colonies;

    /// <summary>Dernier cycle où la nation a vu ce système ; null si elle ne l'a jamais vu.</summary>
    public long? LastSeen(string system) => _memory.Seen.TryGetValue(system, out long cycle) ? cycle : null;

    /// <summary>L'autre nation est-elle une alliée ? Les traités et les ligues sont publics.</summary>
    public bool IsAlly(string other) => other == Nation || NavalScene.PostureOf(_world, Nation, other) == SidePosture.Ally;

    /// <summary>Durée d'un trajet, en cycles ; 0 sur place.</summary>
    public int CyclesBetween(string from, string to, int diveSpeed) => RoutePlanner.Plan(_world, from, to, diveSpeed).Sum(l => l.Cycles);

    /// <summary>Lit l'état de partie pour une nation : met sa mémoire à jour avec ce qu'elle voit, puis rend sa vue.</summary>
    public static NationView Of(World world, Nation nation)
    {
        var memory = nation.Memory ??= new NationMemory();
        foreach (var system in world.Systems)
        {
            // Une colonie devenue province n'est plus à disputer : les provinces sont publiques.
            if (!system.IsWild) memory.Colonies.RemoveAll(c => c.System == system.Id);
            var present = world.ForcesIn(system.Id).ToList();
            if (system.Owner != nation.Id && present.All(f => f.Nation != nation.Id)) continue;

            memory.Seen[system.Id] = world.Cycle;
            memory.Sightings.RemoveAll(s => s.System == system.Id);
            foreach (var force in present.Where(f => f.Nation != nation.Id))
            {
                memory.Sightings.RemoveAll(s => s.Force == force.Id);
                memory.Sightings.Add(new Sighting(force.Id, force.Nation, system.Id, world.Cycle,
                    [.. world.ShipsOf(force).Where(s => s.Fate == ShipFate.InService).Select(s => s.Design)]));
            }
            memory.Colonies.RemoveAll(c => c.System == system.Id);
            memory.Colonies.AddRange(world.Colonies.Where(c => c.System == system.Id && c.Nation != nation.Id)
                .Select(c => new KnownColony(c.System, c.Nation, world.Cycle)));
        }
        return new NationView(world, nation, memory);
    }
}
