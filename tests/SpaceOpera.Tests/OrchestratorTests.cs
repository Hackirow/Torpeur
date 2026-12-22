namespace SpaceOpera.Tests;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Orchestrateur et scènes (n° 1789, 1791, 1798, 1807).</summary>
public class OrchestratorTests
{
    private static World Tranche2() =>
        SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));

    /// <summary>Système d'essai : lève les interruptions données à leur cycle.</summary>
    private sealed class Raiser(params Interrupt[] interrupts) : ICycleSystem
    {
        public string Name => "raiser";

        public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
        {
            foreach (var i in interrupts.Where(i => i.Cycle == cycle)) raise(i);
        }
    }

    private sealed record ProbeInput(SceneCall Call, string? OwnerSeen) : SceneInput(Call);

    private sealed record ProbeOutput(SceneCall Call, IReadOnlyList<string> Touches, string? OwnerSeen) : SceneOutput(Call, Touches);

    /// <summary>
    /// Scène d'essai : lit le propriétaire du lieu à la préparation, puis, à l'application, donne le lieu à
    /// <paramref name="newOwner"/> et note son passage dans <paramref name="log"/>.
    /// </summary>
    private sealed class Probe(string name, List<string> log, string? newOwner = null, params string[] touches) : IScene
    {
        public List<SceneCall> Calls { get; } = [];
        public List<string?> OwnersSeen { get; } = [];
        public string Name => name;

        public SceneInput Prepare(World snapshot, SceneCall call) =>
            new ProbeInput(call, call.Place is null ? null : snapshot.System(call.Place).Owner);

        public SceneOutput Play(SceneInput input, BattleJournal journal)
        {
            Calls.Add(input.Call);
            return new ProbeOutput(input.Call, touches, ((ProbeInput)input).OwnerSeen);
        }

        public void Apply(World world, SceneOutput output, BattleJournal journal)
        {
            OwnersSeen.Add(((ProbeOutput)output).OwnerSeen);
            if (newOwner is not null && output.Call.Place is not null) world.System(output.Call.Place).Owner = newOwner;
            log.Add(name);
        }
    }

    private static readonly InterruptKind Colonised = new("colonised");

    [Fact]
    public void An_interrupt_calls_the_scene_of_the_table_and_its_output_is_applied_and_journaled()
    {
        var log = new List<string>();
        var naval = new Probe("naval", log);
        var orchestrator = new Orchestrator(Tranche2(), [new Raiser(new Interrupt(InterruptKind.Battle, 2, 7, Place: "c6"),
            new Interrupt(InterruptKind.Contact, 2, 8, Place: "c6"))],
            new SceneRoutes([new SceneRoute("battle", "naval")]), [naval]);

        var report = orchestrator.Advance(TurnStep.Shift);

        Assert.Equal(3, report.CyclesPlayed);
        var call = Assert.Single(naval.Calls);
        Assert.Equal(("c6", 2L), (call.Place, call.Cycle));
        Assert.Equal(["naval"], log);
        Assert.Equal(3, orchestrator.World.Cycle);
        var called = orchestrator.Journal.Events.Single(e => e.Type == "SceneCalled:naval");
        Assert.Equal(called.Id, orchestrator.Journal.Events.Single(e => e.Type == "SceneApplied:naval").Cause);
    }

    [Fact]
    public void Three_forces_meeting_in_one_system_in_the_same_cycle_fight_one_battle()
    {
        var naval = new Probe("naval", []);
        var orchestrator = new Orchestrator(Tranche2(), [new Raiser(
            new Interrupt(InterruptKind.Battle, 0, 3, Place: "c6"),
            new Interrupt(InterruptKind.Battle, 0, 1, Place: "c6"),
            new Interrupt(InterruptKind.Battle, 0, 2, Place: "c6"),
            new Interrupt(InterruptKind.Battle, 0, 4, Place: "a6"))],
            new SceneRoutes([new SceneRoute("battle", "naval")]), [naval]);

        orchestrator.Advance(TurnStep.Cycle);

        Assert.Equal(2, naval.Calls.Count);
        Assert.Equal("a6", naval.Calls[0].Place);
        Assert.Equal([1, 2, 3], naval.Calls[1].Subjects);
    }

    [Fact]
    public void Scenes_of_one_cycle_read_the_same_snapshot()
    {
        var log = new List<string>();
        var colonise = new Probe("colonise", log, newOwner: "nation-a");
        var survey = new Probe("survey", log);
        var orchestrator = new Orchestrator(Tranche2(), [new Raiser(
            new Interrupt(Colonised, 0, 1, Place: "c6"), new Interrupt(InterruptKind.Contact, 0, 2, Place: "c6"))],
            new SceneRoutes([new SceneRoute("colonised", "colonise"), new SceneRoute("contact", "survey")]), [colonise, survey]);

        orchestrator.Advance(TurnStep.Cycle);

        Assert.Equal(["colonise", "survey"], log);
        Assert.Equal([null], survey.OwnersSeen);
        Assert.Equal("nation-a", orchestrator.World.System("c6").Owner);
    }

    [Fact]
    public void Outputs_touching_a_shared_object_apply_in_a_drawn_order_that_replays_with_the_seed()
    {
        static IReadOnlyList<string> Run(ulong seed)
        {
            var world = Tranche2();
            world = new World
            {
                Id = world.Id, Seed = seed, Constellations = world.Constellations, Systems = world.Systems,
                Tunnels = world.Tunnels, Nations = world.Nations, Regions = world.Regions, Leagues = world.Leagues,
                Forces = world.Forces,
            };
            var log = new List<string>();
            var orchestrator = new Orchestrator(world, [new Raiser(
                new Interrupt(InterruptKind.Battle, 0, 1, Place: "a6"), new Interrupt(InterruptKind.Diplomacy, 0, 1, Place: "c6"),
                new Interrupt(InterruptKind.Contact, 0, 2, Place: "b6"))],
                new SceneRoutes([new SceneRoute("battle", "naval"), new SceneRoute("diplomacy", "talks"), new SceneRoute("contact", "survey")]),
                [new Probe("naval", log, null, "ship:1"), new Probe("talks", log, null, "ship:1"), new Probe("survey", log, null, "ship:2")]);
            orchestrator.Advance(TurnStep.Cycle);
            return log;
        }

        var orders = Enumerable.Range(1, 20).Select(seed => string.Join(",", Run((ulong)seed))).ToList();
        Assert.Equal(orders, Enumerable.Range(1, 20).Select(seed => string.Join(",", Run((ulong)seed))));
        Assert.Contains("naval,talks,survey", orders);
        Assert.Contains("talks,naval,survey", orders);
        Assert.All(orders, o => Assert.EndsWith("survey", o));
    }

    [Fact]
    public void A_saved_game_resumes_at_its_cycle()
    {
        var world = Tranche2();
        world.Cycle = 15;
        var orchestrator = new Orchestrator(world, [], SceneRoutes.Empty, []);
        orchestrator.Advance(TurnStep.Shift);
        Assert.Equal(25, world.Cycle);
    }

    [Fact]
    public void A_table_naming_an_unknown_scene_is_refused()
    {
        Assert.Throws<ArgumentException>(() =>
            new Orchestrator(Tranche2(), [], new SceneRoutes([new SceneRoute("battle", "naval")]), []));
    }
}
