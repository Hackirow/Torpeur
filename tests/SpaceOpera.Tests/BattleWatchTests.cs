namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Bench;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Conduite des nations pendant un tournoi (n° 2057) : attaques lancées, attaques engagées, lourdes pertes.</summary>
public class BattleWatchTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly IReadOnlyDictionary<string, BuildingDef> Defs = BuildingLoader.Load(Path.Combine(DataDir, "buildings.json"));

    private static World Trial(NationTemper a, NationTemper b)
    {
        var world = SituationLoader.Load(Path.Combine(DataDir, "situations", "tranche2-synthetics.json"));
        (world.Nation("nation-a").Temper, world.Nation("nation-b").Temper) = (a, b);
        return world;
    }

    /// <summary>Une force de A et une de B, égales, face à face dans le système sauvage du centre.</summary>
    private static World FaceToFace(NationTemper a, Engagement ruleA, bool aArrives, Engagement ruleB, bool bArrives)
    {
        var world = Trial(a, NationTemper.Balanced);
        foreach (var (id, rule, arrives) in new[] { ("force-a1", ruleA, aArrives), ("force-b1", ruleB, bArrives) })
        {
            var force = world.Force(id);
            (force.Location, force.Engagement, force.ArrivedAt) = ("c6", rule, arrives ? world.Cycle : null);
        }
        return world;
    }

    private static BattleRequest RequestAt(World world, string place) =>
        (BattleRequest)new NavalScene(new FakeEngine(_ => throw new InvalidOperationException()))
            .Prepare(world, new SceneCall(NavalScene.SceneName, InterruptKind.Contact, world.Cycle, place, []));

    /// <summary>Faux moteur naval : il rend l'issue qu'on lui donne.</summary>
    private sealed class FakeEngine(Func<BattleRequest, BattleResult> fight) : INavalEngine
    {
        public BattleResult Fight(BattleRequest request) => fight(request);
    }

    /// <summary>Issue où les vaisseaux donnés sont détruits, et les autres intacts.</summary>
    private static BattleResult Destroying(BattleRequest request, IReadOnlySet<int> lost) => new(request.Call, [])
    {
        Fought = true,
        Ships = [.. request.Forces.SelectMany(f => f.Ships).Select(s => new ShipAfter(s.Id, s.CellsLost, s.Stocks,
            new ShipBattleReport(s.Id, 0, 0, 0, 0, lost.Contains(s.Id) ? ShipStatus.Destroyed : ShipStatus.Active)))],
    };

    [Theory]
    [InlineData(Engagement.Free, true, Engagement.ReturnFire, false, true, false)] // A arrive en feu libre : elle attaque
    [InlineData(Engagement.Free, false, Engagement.Free, true, false, true)]       // A attendait B en feu libre : B attaque
    [InlineData(Engagement.Free, false, Engagement.ReturnFire, true, true, false)] // B passe en riposte : A lui tire dessus
    [InlineData(Engagement.Free, true, Engagement.Free, true, true, true)]         // elles arrivent ensemble, en feu libre
    public void A_side_in_free_fire_attacks_unless_the_attacker_comes_to_it(Engagement ruleA, bool aArrives,
        Engagement ruleB, bool bArrives, bool aAttacks, bool bAttacks)
    {
        var request = RequestAt(FaceToFace(NationTemper.Balanced, ruleA, aArrives, ruleB, bArrives), "c6");
        Assert.Equal((aAttacks, bAttacks), (BattleWatch.IsAttacker(request, 0), BattleWatch.IsAttacker(request, 1)));
    }

    [Theory]
    [InlineData(NationTemper.Prudent, Engagement.Free, 1)]       // à forces égales, elle veut 65 et perçoit moins
    [InlineData(NationTemper.Aggressive, Engagement.Free, 0)]    // 35 lui suffit
    [InlineData(NationTemper.Prudent, Engagement.ReturnFire, 0)] // une riposte n'est pas une attaque
    public void An_attack_engaged_under_the_wanted_advantage_is_counted(NationTemper temper, Engagement rule, int expected)
    {
        var world = FaceToFace(temper, rule, aArrives: true, Engagement.ReturnFire, bArrives: false);
        BattleRequest? passed = null;
        var watch = new BattleWatch(new FakeEngine(r => { passed = r; return Destroying(r, new HashSet<int>()); }), TestData.Catalog, world);
        var request = RequestAt(world, "c6");
        watch.Fight(request);

        Assert.Same(request, passed); // le témoin ne change rien à la demande
        Assert.Equal(expected, watch.Overtaken.GetValueOrDefault(0));
        Assert.Equal(0, watch.Overtaken.GetValueOrDefault(1));
        Assert.Empty(watch.HalfLost);
    }

    [Theory]
    [InlineData(true, false)]  // la nation garde ses autres forces : la perte reste sous la moitié
    [InlineData(false, true)]  // elle n'avait que cette force : elle a tout perdu
    public void Heavy_losses_are_judged_on_the_whole_nation(bool keepsOthers, bool halfLost)
    {
        var world = FaceToFace(NationTemper.Aggressive, Engagement.Free, aArrives: true, Engagement.ReturnFire, bArrives: false);
        if (!keepsOthers) world.Forces.RemoveAll(f => f.Nation == "nation-a" && f.Id != "force-a1");
        var watch = new BattleWatch(new FakeEngine(r => Destroying(r, world.Force("force-a1").Ships.ToHashSet())), TestData.Catalog, world);
        watch.Fight(RequestAt(world, "c6"));
        Assert.Equal(halfLost, watch.HalfLost.Contains(0));
        Assert.DoesNotContain(1, watch.HalfLost);
    }

    [Fact]
    public void An_attack_is_written_once_with_the_perceived_and_the_wanted_advantage()
    {
        // B installe une colonie au centre, gardée par une force ; A, téméraire, y est déjà avec une force égale.
        var world = FaceToFace(NationTemper.Aggressive, Engagement.ReturnFire, aArrives: false, Engagement.ReturnFire, bArrives: false);
        world.Nation("nation-b").Temper = null;
        world.Colonies.Add(new Colony { System = "c6", Nation = "nation-b", CyclesLeft = 8 });
        var loop = StrategicLoop.Create(world, Defs, TestData.Market);
        var synthetics = new Synthetics(TestData.Catalog);
        synthetics.Decide(loop);
        synthetics.Decide(loop); // la même attaque se poursuit : elle ne s'écrit pas deux fois

        int centre = world.Systems.TakeWhile(s => s.Id != "c6").Count();
        var attack = Assert.Single(loop.Journal.Events, e => e.Type == Synthetics.AttackLaunched && e.Target == centre);
        Assert.Equal(0, attack.Source);
        Assert.Equal(35, attack.Values[1]);
        Assert.InRange(attack.Values[0], 35, 100);
    }

    [Fact]
    public void The_tournament_shows_the_conduct_of_each_temper_and_judges_it()
    {
        static GameResult Game(int seed, Conduct a, Conduct b) =>
            new(NationTemper.Prudent, NationTemper.Balanced, seed, 0, 6, 6, 100, 100, new HashSet<string>(), "x") { ConductA = a, ConductB = b };
        static string Print(params GameResult[] games)
        {
            var output = new StringWriter();
            Tournament.Print(games, output);
            return output.ToString();
        }

        string failed = Print(Game(1, new Conduct(2, 1, 1), new Conduct(3, HalfLost: true)), Game(2, new Conduct(1), new Conduct()));
        Assert.Matches("A Prudent .*attaques 6, dont 1 lancées et 1 engagées .* moitié perdue 50 %", failed);
        Assert.Matches("conduite Prudent +attaques 3, dont 1 lancées et 1 engagées .* moitié perdue 0 %", failed);
        Assert.Matches("conduite Balanced +attaques 3, dont 0 lancées et 0 engagées .* moitié perdue 50 %", failed);
        Assert.Matches("attaques lancées sous l'avantage voulu : 1 : RATÉ", failed);
        Assert.Matches("moitié de la valeur perdue en une bataille : 50 % des parties : RATÉ", failed);

        // Une partie sur quatre, c'est encore permis ; une attaque que la situation a rattrapée n'est pas un défaut.
        string held = Print(Game(1, new Conduct(1, 0, 1), new Conduct(HalfLost: true)), Game(2, new(), new()), Game(3, new(), new()), Game(4, new(), new()));
        Assert.Matches("attaques lancées sous l'avantage voulu : 0 : tenu", held);
        Assert.Matches("moitié de la valeur perdue en une bataille : 25 % des parties : tenu", held);
    }
}
