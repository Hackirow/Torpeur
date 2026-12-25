namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Scène navale de la tranche 2 : contrat de bataille, postures, défenseur, issue appliquée (n° 1791, 1795, 1826, 1828).</summary>
public class NavalSceneTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly IReadOnlyDictionary<string, BuildingDef> Defs = BuildingLoader.Load(Path.Combine(DataDir, "buildings.json"));

    private static World Tranche2(bool war = false)
    {
        var world = SituationLoader.Load(Path.Combine(DataDir, "situations", "tranche2.json"));
        if (war) world.Relations.Add(new Relation { A = "nation-a", B = "nation-b", War = true });
        return world;
    }

    /// <summary>La boucle complète, avec la table des scènes du dépôt et le vrai moteur naval.</summary>
    private static Orchestrator Loop(World world) => StrategicLoop.Create(world, Defs,
        routes: SceneRoutesLoader.Load(Path.Combine(DataDir, "scenes.json")),
        scenes: [new NavalScene(new NavalEngine(TestData.Catalog))]);

    /// <summary>Envoie la force de A chez B et joue jusqu'au cycle qui suit son arrivée.</summary>
    private static Orchestrator SendAToB(World world)
    {
        var loop = Loop(world);
        Assert.True(StrategicLoop.OrderMove(loop, "force-a", "b1"));
        while (world.Forces.Any(f => f.IsUnderway)) loop.Advance(TurnStep.Cycle);
        loop.Advance(TurnStep.Cycle);
        return loop;
    }

    private static SceneCall CallAt(World world, string place) =>
        new(NavalScene.SceneName, InterruptKind.Contact, world.Cycle, place, []);

    /// <summary>Faux moteur naval : il rend l'issue qu'on lui donne, pour tester la scène sans jouer de bataille.</summary>
    private sealed class FakeEngine(Func<BattleRequest, BattleResult> fight) : INavalEngine
    {
        public BattleResult Fight(BattleRequest request) => fight(request);
    }

    [Fact]
    public void The_scene_table_sends_a_contact_to_the_naval_scene()
    {
        var routes = SceneRoutesLoader.Load(Path.Combine(DataDir, "scenes.json"));
        Assert.Equal(NavalScene.SceneName, routes.SceneFor(InterruptKind.Contact));
        Assert.Null(routes.SceneFor(InterruptKind.Shortage));
    }

    [Theory]
    [InlineData("""{ "routes": [ { "interrupt": "tempest", "scene": "naval" } ] }""")]
    [InlineData("""{ "routes": [ { "interrupt": "contact", "scene": "" } ] }""")]
    [InlineData("""{ "routes": [ { "interrupt": "contact", "scene": "naval" }, { "interrupt": "contact", "scene": "other" } ] }""")]
    public void A_wrong_scene_table_is_refused(string json) =>
        Assert.Throws<CatalogException>(() => SceneRoutesLoader.Parse(json));

    [Fact]
    public void Posture_follows_war_alliance_and_league()
    {
        var world = Tranche2();
        Assert.Equal(SidePosture.Neutral, NavalScene.PostureOf(world, "nation-a", "nation-b"));

        var relation = new Relation { A = "nation-a", B = "nation-b" };
        world.Relations.Add(relation);
        relation.Treaties.Add(TreatyKind.DefensiveAlliance);
        Assert.Equal(SidePosture.Ally, NavalScene.PostureOf(world, "nation-b", "nation-a"));

        // La guerre l'emporte sur tout traité.
        relation.War = true;
        Assert.Equal(SidePosture.Enemy, NavalScene.PostureOf(world, "nation-a", "nation-b"));

        // Deux membres d'une même ligue sont alliés.
        var league = world.Leagues[0];
        Assert.Equal(SidePosture.Ally, NavalScene.PostureOf(world, league.Members[0], league.Members[1]));
    }

    [Fact]
    public void The_defender_holds_the_system_or_was_there_before()
    {
        var scene = new NavalScene(new FakeEngine(_ => throw new InvalidOperationException()));

        // Chez B : B tient le système et sa force y est.
        var world = Tranche2(war: true);
        world.Force("force-a").Location = "b1";
        world.Force("force-a").ArrivedAt = world.Cycle;
        var request = (BattleRequest)scene.Prepare(world, CallAt(world, "b1"));
        Assert.Equal(1, request.Defender);
        Assert.True(request.Fights);
        Assert.Equal([0, 1], request.Sides);
        Assert.True(request.Forces.Single(f => f.Id == "force-a").Arrived);

        // Dans un système sauvage : celle qui était là avant.
        string wild = world.Systems.First(s => s.Owner is null).Id;
        world.Force("force-a").Location = wild;
        world.Force("force-b").Location = wild;
        world.Force("force-b").ArrivedAt = world.Cycle;
        world.Force("force-a").ArrivedAt = world.Cycle - 3;
        Assert.Equal(0, ((BattleRequest)scene.Prepare(world, CallAt(world, wild))).Defender);

        // Toutes arrivent au même cycle : personne ne défend.
        world.Force("force-a").ArrivedAt = world.Cycle;
        Assert.Null(((BattleRequest)scene.Prepare(world, CallAt(world, wild))).Defender);
    }

    [Fact]
    public void The_request_is_a_copy_of_the_game_state()
    {
        var world = Tranche2(war: true);
        world.Force("force-a").Location = "b1";
        var scene = new NavalScene(new FakeEngine(_ => throw new InvalidOperationException()));
        var request = (BattleRequest)scene.Prepare(world, CallAt(world, "b1"));

        request.Forces[0].Ships[0].Crew.Experience = 99;
        Assert.NotEqual(99, world.Ship(request.Forces[0].Ships[0].Id).Crew.Experience);
    }

    [Fact]
    public void Neutral_nations_meet_without_a_battle()
    {
        var world = Tranche2();
        var loop = SendAToB(world);

        Assert.Contains(loop.Journal.Events, e => e.Phase == NavalScene.Phase && e.Type == "NoBattle");
        Assert.DoesNotContain(loop.Journal.Events, e => e.Type.StartsWith("BattleFought", StringComparison.Ordinal));
        Assert.Equal(6, world.Ships.Count(s => s.Fate == ShipFate.InService));
        Assert.All(world.Ships, s => Assert.DoesNotContain(s.Career, c => c.Event == "battle"));
    }

    [Fact]
    public void Nations_at_war_fight_one_battle_and_keep_its_marks()
    {
        var world = Tranche2(war: true);
        var loop = SendAToB(world);

        var fought = Assert.Single(loop.Journal.Events, e => e.Type.StartsWith("BattleFought", StringComparison.Ordinal));
        Assert.Equal(1, fought.Target);     // B défend chez elle
        Assert.Equal(6, fought.Values[2]);  // six vaisseaux engagés
        Assert.Equal(2, loop.Journal.Events.Count(e => e.Type.StartsWith("SideResult", StringComparison.Ordinal)));

        // Chaque vaisseau a sa ligne de carrière ; l'expérience ne baisse jamais.
        Assert.All(world.Ships, s => Assert.Single(s.Career, c => c.Event == "battle"));
        // Un vaisseau perdu a quitté sa force ; une force vide a quitté la carte.
        var lost = world.Ships.Where(s => s.Fate != ShipFate.InService).ToList();
        Assert.NotEmpty(lost);
        Assert.All(lost, s => Assert.Null(s.Assignment));
        Assert.All(world.Forces, f => Assert.All(f.Ships, id => Assert.Equal(ShipFate.InService, world.Ship(id).Fate)));
        Assert.All(world.Forces, f => Assert.NotEmpty(f.Ships));
        Assert.Equal(lost.Count, loop.Journal.Events.Count(e => e.Type.StartsWith("ShipLost", StringComparison.Ordinal)));
        // Les avaries restent sur les vaisseaux qui survivent.
        Assert.Contains(world.Ships, s => s.Fate == ShipFate.InService && s.CellsLost.Length > 0);

        // La sauvegarde garde tout cela.
        var again = SituationLoader.Parse(SituationLoader.Save(world));
        Assert.Equal(SituationLoader.Save(world), SituationLoader.Save(again));
    }

    [Fact]
    public void The_same_war_gives_the_same_battle()
    {
        static string Play()
        {
            var world = Tranche2(war: true);
            return SendAToB(world).Journal.Fingerprint() + SituationLoader.Save(world);
        }
        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void The_fleet_minister_reports_the_battle()
    {
        var world = Tranche2(war: true);
        var loop = SendAToB(world);
        // Jusqu'à la fin du shift qui suit : le rapport de flotte est remis.
        do loop.Advance(TurnStep.Cycle); while (world.Cycle % 10 != 0);

        var report = world.Reports.Single(r => r.Nation == "nation-b" && r.Domain == ReportDomain.Fleet);
        Assert.Equal(1, report.Line("battles"));
        Assert.True(report.Line("losses-inflicted") > 0);
    }

    [Fact]
    public void An_outcome_is_applied_ship_by_ship()
    {
        var world = Tranche2(war: true);
        world.Force("force-a").Location = "b1";
        var journal = new BattleJournal();

        // Issue écrite à la main : le premier vaisseau de A est détruit, le deuxième survit touché, le reste est intact.
        var scene = new NavalScene(new FakeEngine(request =>
        {
            var ships = request.Forces.SelectMany(f => f.Ships).ToList();
            return new BattleResult(request.Call, [.. ships.Select(s => "ship:" + s.Id)])
            {
                PlaceIndex = request.PlaceIndex, Fought = true, Reason = "Test", Impulses = 10,
                Ships =
                [
                    new ShipAfter(1, [3, 0], [0, 5], new ShipBattleReport(1, 3, 2, 40, 10, ShipStatus.Destroyed)),
                    new ShipAfter(2, [1], [7], new ShipBattleReport(2, 1, 0, 5, 6, ShipStatus.Active)),
                ],
                Incidents = [new BattleIncident(0, 2)],
            };
        }));
        var call = CallAt(world, "b1");
        var output = scene.Play(scene.Prepare(world, call), journal);
        int before = world.Ship(2).Crew.Experience;
        scene.Apply(world, output, journal);

        Assert.Equal(ShipFate.Destroyed, world.Ship(1).Fate);
        Assert.DoesNotContain(1, world.Force("force-a").Ships);
        Assert.Equal([1], world.Ship(2).CellsLost);
        Assert.Equal([7], world.Ship(2).Stocks);
        Assert.Equal(before + 6 + ExperienceGain.SurvivalBonus, world.Ship(2).Crew.Experience);
        Assert.Equal(95, world.Ship(2).Crew.Size);
        // L'incident pèse dans la mémoire de A et de la troisième nation.
        var memory = world.RelationOf(world.Nations[0].Id, world.Nations[2].Id)!.Memory.Single();
        Assert.Equal(("incident", NavalScene.IncidentValue), (memory.Kind, memory.Value));
    }

    [Fact]
    public void The_engine_sets_the_defender_at_the_centre_and_each_arrival_in_its_zone()
    {
        var world = Tranche2(war: true);
        // Trois nations chez B : A arrive en guerre, la Mineure 1 arrive neutre.
        world.Force("force-a").Location = "b1";
        world.Force("force-a").ArrivedAt = world.Cycle;
        world.Ships.Add(new Ship { Id = 7, Design = "escort.ref1", Nation = 2, Assignment = "force-m", Location = "b1" });
        world.Forces.Add(new Force { Id = "force-m", Name = "Force M", Nation = world.Nations[2].Id, Location = "b1", Ships = [7], ArrivedAt = world.Cycle });

        var scene = new NavalScene(new FakeEngine(_ => throw new InvalidOperationException()));
        var request = (BattleRequest)scene.Prepare(world, CallAt(world, "b1"));
        var state = new NavalEngine(TestData.Catalog).Setup(request, out var durable);

        Assert.Equal([1, 2, 3, 4, 5, 6, 7], durable);
        Assert.Equal(new SideId(1), state.Defender);
        Assert.Equal([0, 2], state.Emergences.Select(z => z.Side.Value));
        Assert.Equal(SidePosture.Enemy, state.Relations.PostureOf(new SideId(0), new SideId(1)));
        Assert.Equal(SidePosture.Neutral, state.Relations.PostureOf(new SideId(1), new SideId(2)));
        // Le défenseur est au centre ; chaque arrivant à 300 de lui, de part et d'autre.
        var defender = state.Ships.First(s => s.Side.Value == 1).Position;
        Assert.All(state.Ships.Where(s => s.Side.Value != 1), s => Assert.InRange(Math.Sqrt(Math.Pow(s.Position.X - defender.X, 2) + Math.Pow(s.Position.Y - defender.Y, 2)), 290, 310));
        Assert.True(state.Ships.First(s => s.Side.Value == 0).Position.X < defender.X);
        Assert.True(state.Ships.First(s => s.Side.Value == 2).Position.X > defender.X);
        Assert.Equal(Core.Definitions.Mission.Defend, state.Squadrons.Single(q => q.Side.Value == 1).Mission);
    }
}
