namespace SpaceOpera.Tests;

using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Boucle complète de la tranche 2 : tous les systèmes de cycle ensemble (n° 1792, 1795, 1818).</summary>
public class StrategicLoopTests
{
    private static readonly IReadOnlyDictionary<string, BuildingDef> Defs =
        BuildingLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "buildings.json"));

    private static World Tranche2() =>
        SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));

    /// <summary>Joue la boucle sur un nombre de cycles, sans s'arrêter aux interruptions, et rend l'orchestrateur.</summary>
    private static Orchestrator Play(World world, int cycles, params (string Force, string To)[] orders)
    {
        var loop = StrategicLoop.Create(world, Defs, TestData.Market);
        foreach (var (force, to) in orders) Assert.True(StrategicLoop.OrderMove(loop, force, to));
        long end = world.Cycle + cycles;
        while (world.Cycle < end) loop.Advance(TurnStep.Cycle);
        return loop;
    }

    /// <summary>Empreinte d'un journal : chaque événement, dans l'ordre, avec sa cause et ses valeurs.</summary>
    private static string Fingerprint(Orchestrator loop) => string.Join("\n", loop.Journal.Events.Select(e =>
        $"{e.Impulse}|{e.Phase}|{e.Type}|{e.Source}|{e.Target}|{e.Cause?.Value}|{string.Join(",", e.Values)}"));

    [Fact]
    public void The_systems_play_in_the_order_of_the_decision()
    {
        var names = StrategicLoop.Systems(Tranche2(), Defs, TestData.Market).Select(s => s.Name);
        Assert.Equal(["Movement", "Production", "Market", "Colonisation", "Diplomacy", "Training", "Reports"], names);
    }

    [Fact]
    public void The_same_situation_and_orders_give_the_same_game()
    {
        var first = Tranche2();
        var second = Tranche2();
        var a = Play(first, 60, ("force-a", "c6"), ("force-b", "b6"));
        var b = Play(second, 60, ("force-a", "c6"), ("force-b", "b6"));

        Assert.Equal(SituationLoader.Save(first), SituationLoader.Save(second));
        Assert.Equal(Fingerprint(a), Fingerprint(b));
    }

    [Fact]
    public void A_game_saved_and_resumed_ends_like_a_game_played_straight()
    {
        var straight = Tranche2();
        Play(straight, 60, ("force-a", "c6"));

        var world = Tranche2();
        Play(world, 23, ("force-a", "c6"));
        var resumed = SituationLoader.Parse(SituationLoader.Save(world));
        Play(resumed, 37);

        Assert.Equal(SituationLoader.Save(straight), SituationLoader.Save(resumed));
    }

    [Fact]
    public void Over_six_shifts_the_domains_meet_in_one_state()
    {
        var world = Tranche2();
        var loop = Play(world, 60, ("force-a", "c6"), ("force-b", "b6"));

        // Déplacements et colonisation : chaque nation a fondé une province avec son vaisseau colonial.
        Assert.Equal("nation-a", world.System("c6").Owner);
        Assert.Equal("nation-b", world.System("b6").Owner);
        Assert.Equal(2, world.Regions.Count(r => r.Nation == "nation-a"));
        // Production et marché : la planète de B manque d'organique, A lui en vend et s'enrichit.
        Assert.True(world.Nation("nation-a").Money > 10_000);
        // L'argent ne se crée ni ne se perd : il passe d'un trésor à l'autre, ou à la caisse de la ligue (n° 1868).
        Assert.True(world.Leagues[0].Treasury > 0);
        Assert.Equal(26_000, world.Nations.Sum(n => n.Money) + world.Leagues.Sum(l => l.Treasury));
        Assert.Contains(loop.Journal.Events, e => e.Type == "TradeArrived:organic");
        // Entraînement : la force de B est à quai dans sa nouvelle province, qui n'a pas d'école. Son plafond y est donc
        // de 10 (n° 1936) ; un équipage déjà au-dessus garde son expérience.
        Assert.All(world.ShipsOf(world.Force("force-b")), s => Assert.Equal(CrewTraining.BaseCap, s.Crew.TrainingCap));
        Assert.Equal([20, 10, 10], world.ShipsOf(world.Force("force-b")).Select(s => s.Crew.Experience));
        // L'état de partie reste une situation valide.
        Assert.Empty(SituationValidator.Validate(world));
        Assert.Equal(60, world.Cycle);
    }
}
