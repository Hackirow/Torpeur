namespace SpaceOpera.Core.Scenes;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Orchestrateur (n° 1798) : le seul à parler à tous. Il fait tourner l'horloge sur l'état de partie, et à la fin de
/// chaque cycle il joue les scènes que les interruptions de ce cycle appellent, selon la table des scènes. Horloge,
/// systèmes de cycle et scènes ne se connaissent pas entre eux.
/// <para>
/// Scènes d'un même cycle (n° 1807) : elles se jouent « en même temps ». Toutes préparent leur entrée avant qu'aucune
/// n'applique sa sortie : elles lisent donc le même instantané de l'état de partie. Les sorties s'appliquent ensuite
/// par lieu, dans l'ordre des systèmes de la situation ; deux sorties qui touchent un même objet s'appliquent dans un
/// ordre tiré par <see cref="Rng"/> à la graine de la partie, et ce tirage va au journal. Les interruptions d'un même
/// lieu au même cycle qui appellent la même scène sont fusionnées en un seul appel.
/// </para>
/// </summary>
public sealed class Orchestrator
{
    public const string Phase = "Orchestrator";

    private readonly IReadOnlyDictionary<string, IScene> _scenes;
    private readonly SceneRoutes _routes;

    public Orchestrator(World world, IReadOnlyList<ICycleSystem> systems, SceneRoutes routes, IReadOnlyList<IScene> scenes,
        InterruptOptions? options = null)
    {
        World = world;
        _routes = routes;
        _scenes = scenes.ToDictionary(s => s.Name, StringComparer.Ordinal);
        foreach (var route in routes.Routes.Where(r => !_scenes.ContainsKey(r.Scene)))
            throw new ArgumentException($"la table des scènes appelle une scène inconnue : {route.Scene}", nameof(routes));
        Clock = new StrategicClock(systems, options, PlayScenes);
        Clock.StartAt(world.Cycle);
    }

    public World World { get; }

    public StrategicClock Clock { get; }

    /// <summary>Journal commun : horloge, systèmes de cycle et scènes y écrivent.</summary>
    public BattleJournal Journal => Clock.Journal;

    /// <summary>Joue un pas de décision ; l'état de partie garde le prochain cycle à jouer.</summary>
    public TurnReport Advance(TurnStep step)
    {
        var report = Clock.Advance(step);
        World.Cycle = Clock.Cycle;
        return report;
    }

    private void PlayScenes(long cycle, IReadOnlyList<Interrupt> interrupts)
    {
        var calls = CallsFor(cycle, interrupts);
        if (calls.Count == 0) return;

        // 1. Toutes les scènes préparent leur entrée sur le même état : c'est l'instantané.
        var inputs = calls.Select(call => (Scene: _scenes[call.Scene], Input: _scenes[call.Scene].Prepare(World, call))).ToList();

        // 2. Chaque scène se joue seule, sans accès à l'état de partie.
        var outputs = new List<(IScene Scene, SceneOutput Output, EventId Called)>();
        foreach (var (scene, input) in inputs)
        {
            var called = Journal.Add(Cycle(cycle), Phase, "SceneCalled:" + scene.Name, PlaceIndex(input.Call.Place), -1, null,
                input.Call.Subjects.Count);
            outputs.Add((scene, scene.Play(input, Journal), called));
        }

        // 3. Les sorties s'appliquent dans l'ordre établi, puis vont au journal avec leur appel pour cause.
        foreach (var (scene, output, called) in ApplicationOrder(cycle, outputs))
        {
            scene.Apply(World, output, Journal);
            Journal.Add(Cycle(cycle), Phase, "SceneApplied:" + scene.Name, PlaceIndex(output.Call.Place), -1, called);
        }
    }

    /// <summary>
    /// Appels de scène du cycle : une interruption sans scène dans la table n'en appelle aucune ; celles d'un même lieu
    /// qui appellent la même scène ne font qu'un appel. Ordre : lieu (ordre des systèmes), puis scène, puis objet.
    /// </summary>
    private List<SceneCall> CallsFor(long cycle, IReadOnlyList<Interrupt> interrupts)
    {
        var routed = interrupts
            .Select(i => (Interrupt: i, Scene: _routes.SceneFor(i.Kind)))
            .Where(x => x.Scene is not null)
            .ToList();
        var calls = new List<SceneCall>();
        foreach (var x in routed.Where(x => x.Interrupt.Place is null))
            calls.Add(new SceneCall(x.Scene!, x.Interrupt.Kind, cycle, null, [x.Interrupt.Subject]));
        foreach (var group in routed.Where(x => x.Interrupt.Place is not null).GroupBy(x => (x.Scene, x.Interrupt.Place)))
        {
            var first = group.First().Interrupt;
            calls.Add(new SceneCall(group.Key.Scene!, first.Kind, cycle, group.Key.Place,
                [.. group.Select(x => x.Interrupt.Subject).Distinct().Order()]));
        }
        return [.. calls
            .OrderBy(c => PlaceIndex(c.Place))
            .ThenBy(c => c.Scene, StringComparer.Ordinal)
            .ThenBy(c => c.Subjects.Count > 0 ? c.Subjects[0] : -1)];
    }

    /// <summary>
    /// Ordre d'application (n° 1807). On part de l'ordre des appels. Les sorties qui touchent un même objet, de proche
    /// en proche, forment un groupe ; au sein d'un groupe, l'ordre est tiré au hasard (mélange de Fisher-Yates) et
    /// chaque groupe garde les places qu'il occupait.
    /// </summary>
    private List<(IScene Scene, SceneOutput Output, EventId Called)> ApplicationOrder(long cycle,
        List<(IScene Scene, SceneOutput Output, EventId Called)> outputs)
    {
        var order = new List<(IScene Scene, SceneOutput Output, EventId Called)>(outputs);
        var groups = SharedGroups(outputs.Select(o => o.Output.Touches).ToList());
        for (int g = 0; g < groups.Count; g++)
        {
            var positions = groups[g];
            var members = positions.Select(p => outputs[p]).ToList();
            for (int k = members.Count - 1; k > 0; k--)
            {
                int pick = Rng.Below(World.Seed, DrawPurpose.SceneOrder, Cycle(cycle), g, k, k + 1);
                (members[k], members[pick]) = (members[pick], members[k]);
            }
            for (int k = 0; k < positions.Count; k++)
            {
                order[positions[k]] = members[k];
                Journal.Add(Cycle(cycle), Phase, "SceneOrderDrawn", PlaceIndex(members[k].Output.Call.Place), g, members[k].Called, k);
            }
        }
        return order;
    }

    /// <summary>Groupes de sorties liées par un objet commun, de proche en proche ; seuls les groupes de deux ou plus.</summary>
    private static List<List<int>> SharedGroups(IReadOnlyList<IReadOnlyList<string>> touches)
    {
        var groupOf = Enumerable.Range(0, touches.Count).ToArray();
        int Root(int i) => groupOf[i] == i ? i : groupOf[i] = Root(groupOf[i]);
        var owner = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < touches.Count; i++)
            foreach (var thing in touches[i])
                if (owner.TryGetValue(thing, out int other)) groupOf[Root(i)] = Root(other);
                else owner[thing] = i;
        return [.. Enumerable.Range(0, touches.Count)
            .GroupBy(Root)
            .Where(g => g.Count() > 1)
            .OrderBy(g => g.Min())
            .Select(g => g.Order().ToList())];
    }

    /// <summary>Rang du lieu dans la liste des systèmes de la situation ; -1 sans lieu.</summary>
    private int PlaceIndex(string? place)
    {
        if (place is null) return -1;
        for (int i = 0; i < World.Systems.Count; i++)
            if (World.Systems[i].Id == place) return i;
        return -1;
    }

    private static int Cycle(long cycle) => (int)Math.Min(int.MaxValue, cycle);
}
