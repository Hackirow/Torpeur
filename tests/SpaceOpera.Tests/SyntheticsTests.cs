namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Colonisation;
using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Les Synthétiques sur la carte : vue, notes, concentration, réserve et boucle complète (n° 1926 à 1932, 1954, 1955).</summary>
public class SyntheticsTests
{
    private static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "data");
    private static readonly IReadOnlyDictionary<string, BuildingDef> Defs = BuildingLoader.Load(Path.Combine(DataDir, "buildings.json"));
    private static readonly StrategicMind Mind = new(TestData.Catalog);

    private static World Situation(string id, NationTemper a, NationTemper b)
    {
        var world = SituationLoader.Load(Path.Combine(DataDir, "situations", id + ".json"));
        world.Nation("nation-a").Temper = a;
        world.Nation("nation-b").Temper = b;
        return world;
    }

    private static World Trial(NationTemper a, NationTemper b = NationTemper.Balanced) => Situation("tranche2-synthetics", a, b);

    private static Orchestrator Loop(World world) => StrategicLoop.Create(world, Defs, TestData.Market,
        routes: SceneRoutesLoader.Load(Path.Combine(DataDir, "scenes.json")),
        scenes: [new NavalScene(new NavalEngine(TestData.Catalog))]);

    private static void Put(World world, string force, string system)
    {
        world.Force(force).Location = system;
        foreach (var ship in world.ShipsOf(world.Force(force))) ship.Location = system;
    }

    private static StrategicDecision DecideFor(World world, string nation) => Mind.Decide(NationView.Of(world, world.Nation(nation)));

    /// <summary>Le tableau calculé à la main dans la page Synthétiques, sur la carte de la tranche 2.</summary>
    [Theory]
    [InlineData(NationTemper.Prudent, "nation-a", "a6", 83.5, 43)]
    [InlineData(NationTemper.Prudent, "nation-b", "b6", 83.5, 45.5)]
    [InlineData(NationTemper.Balanced, "nation-a", "a6", 73, 61.5)]
    [InlineData(NationTemper.Balanced, "nation-b", "b6", 73, 69)]
    [InlineData(NationTemper.Aggressive, "nation-a", "a6", 72.5, 70)]
    [InlineData(NationTemper.Aggressive, "nation-b", "b6", 72.5, 82.5)]
    public void Scores_match_the_table_of_the_design_page(NationTemper temper, string nation, string home, double homeScore, double centreScore)
    {
        var ranked = DecideFor(Situation("tranche2", temper, temper), nation).Ranked;
        Assert.Equal(homeScore, ranked.Single(c => c.Place.Id == home).Score, 6);
        Assert.Equal(centreScore, ranked.Single(c => c.Place.Id == "c6").Score, 6);
    }

    [Theory]
    [InlineData(NationTemper.Prudent, 1)]
    [InlineData(NationTemper.Balanced, 2)]
    [InlineData(NationTemper.Aggressive, 3)]
    public void A_temper_sets_the_number_of_objectives(NationTemper temper, int expected)
    {
        var decision = DecideFor(Trial(temper), "nation-a");
        Assert.Equal(expected, decision.Retained.Count);
        // Aucune force ne reste sans ordre.
        Assert.Equal(["force-a1", "force-a2", "force-a3"], decision.Orders.Select(o => o.Force).Order());
    }

    [Fact]
    public void A_chaotic_nation_draws_a_mood_each_phase_and_judges_like_it()
    {
        var world = Trial(NationTemper.Chaotic);
        var nation = world.Nation("nation-a");
        var loop = Loop(world);
        var synthetics = new Synthetics(TestData.Catalog);
        var moods = new List<NationTemper>();
        for (int phase = 0; phase < 60; phase++)
        {
            world.Cycle = phase * 40;
            synthetics.Decide(loop);
            var mood = nation.Judgement!.Value;
            moods.Add(mood);
            // L'humeur tient toute la phase, et donne toutes les valeurs du tempérament imité.
            world.Cycle += 39;
            synthetics.Decide(loop);
            Assert.Equal(mood, nation.Judgement);
            var asMood = DecideFor(world, "nation-a");
            nation.Temper = mood;
            Assert.Equal(asMood.Ranked.Select(c => (c.Place.Id, c.Score)), DecideFor(world, "nation-a").Ranked.Select(c => (c.Place.Id, c.Score)));
            Assert.Equal(asMood.Orders, DecideFor(world, "nation-a").Orders);
            nation.Temper = NationTemper.Chaotic;
        }
        // À parts égales : 20 attendus sur 60, chacune.
        Assert.All(new[] { NationTemper.Prudent, NationTemper.Balanced, NationTemper.Aggressive }, m => Assert.InRange(moods.Count(x => x == m), 10, 30));

        // Le journal note chaque changement, et rien quand le tirage redonne la même humeur.
        int changes = 1 + moods.Zip(moods.Skip(1)).Count(p => p.First != p.Second);
        Assert.Equal(changes, loop.Journal.Events.Count(e => e.Type.StartsWith("MoodChanged:", StringComparison.Ordinal)));
    }

    [Fact]
    public void Other_tempers_have_no_mood()
    {
        var world = Trial(NationTemper.Prudent, NationTemper.Aggressive);
        var loop = Loop(world);
        new Synthetics(TestData.Catalog).Decide(loop);
        Assert.Equal((NationTemper.Prudent, NationTemper.Aggressive), (world.Nation("nation-a").Judgement, world.Nation("nation-b").Judgement));
        Assert.Null(world.Nation("nation-a").Memory!.Mood);
        Assert.DoesNotContain(loop.Journal.Events, e => e.Type.StartsWith("MoodChanged", StringComparison.Ordinal));
    }

    [Fact]
    public void A_foreign_force_is_seen_only_where_the_nation_stands()
    {
        var world = Trial(NationTemper.Balanced);
        Put(world, "force-b1", "c6");
        Assert.Empty(NationView.Of(world, world.Nation("nation-a")).Sightings);

        Put(world, "force-a1", "c6");
        var seen = Assert.Single(NationView.Of(world, world.Nation("nation-a")).Sightings);
        Assert.Equal(("force-b1", "c6", 3), (seen.Force, seen.System, seen.Designs.Count));

        // Partie, la nation garde le dernier état connu, avec sa date.
        Put(world, "force-a1", "a1");
        Put(world, "force-b1", "b1");
        world.Cycle = 5;
        Assert.Equal(0, Assert.Single(NationView.Of(world, world.Nation("nation-a")).Sightings).Cycle);
    }

    [Theory]
    [InlineData(NationTemper.Prudent, false)]   // à forces égales, la prudente veut 65 : elle attend
    [InlineData(NationTemper.Aggressive, true)] // l'agressive se contente de 35 : elle attaque
    public void Equal_forces_stop_the_prudent_not_the_aggressive(NationTemper temper, bool engages)
    {
        var world = Trial(temper);
        Put(world, "force-a1", "c6");
        Put(world, "force-b1", "c6");
        world.Colonies.Add(new Colony { System = "c6", Nation = "nation-b", CyclesLeft = 8 });
        var order = DecideFor(world, "nation-a").Orders.Single(o => o.Force == "force-a1");
        Assert.Equal(engages ? Engagement.Free : Engagement.ReturnFire, order.Engagement);
        Assert.Equal(engages, order.Destination is null);
    }

    [Fact]
    public void Joined_forces_arrive_on_the_same_cycle_or_wait()
    {
        // Des forces de B vues au centre : une seule force de A ne suffit pas, il en faut deux.
        var world = Trial(NationTemper.Balanced);
        Put(world, "force-a1", "a2");
        // Seul le centre reste sauvage : aucun autre objectif ne disperse les forces.
        world.System("a6").Owner = world.System("a7").Owner = "nation-a";
        world.System("b6").Owner = world.System("b7").Owner = "nation-b";
        world.Nation("nation-a").Memory = new NationMemory
        {
            Sightings =
            [
                new Sighting("force-b1", "nation-b", "c6", 0, ["escort.ref1", "escort.ref1"]),
                new Sighting("force-b2", "nation-b", "c6", 0, ["cruiser.ref1", "escort.ref1"]),
            ],
            Objectives = [new Objective(ObjectiveKind.Colonise, "c6", 100)],
        };
        world.Forces.RemoveAll(f => f.ColonyShips == 0 && f.Nation == "nation-a");
        world.Force("force-a2").ColonyShips = 1;
        var view = NationView.Of(world, world.Nation("nation-a"));
        var decision = Mind.Decide(view);
        // La réserve d'un tiers retient l'une des deux forces : l'objectif attend, sans renfort au compte-gouttes.
        Assert.Contains(decision.Waiting, c => c.Place.Id == "c6");
        Assert.DoesNotContain(decision.Orders, o => o.Destination == "c6");

        // Sans réserve, les deux partent, la plus proche plus tard.
        world.Nation("nation-a").Temper = NationTemper.Aggressive;
        world.Nation("nation-a").Memory!.Sightings.Add(new Sighting("force-b3", "nation-b", "c6", 0, ["cruiser.ref1"]));
        view = NationView.Of(world, world.Nation("nation-a"));
        var sent = Mind.Decide(view).Orders.Where(o => o.Destination == "c6").ToList();
        Assert.Equal(2, sent.Count);
        Assert.Single(sent.Select(o => o.DepartAt + view.CyclesBetween(world.Force(o.Force).Location!, "c6", 1)).Distinct());
        Assert.Equal(2, sent.Select(o => o.DepartAt).Distinct().Count());
    }

    [Fact]
    public void A_force_already_there_waits_for_the_others_before_firing()
    {
        // Trois forces de B tiennent une colonie au centre ; A y a déjà une force, trop faible seule.
        var world = Trial(NationTemper.Aggressive);
        foreach (string force in new[] { "force-a1", "force-b1", "force-b2", "force-b3" }) Put(world, force, "c6");
        world.Forces.RemoveAll(f => f.Id == "force-a3");
        // Aucun autre système sauvage : le centre est le seul objectif.
        foreach (var wild in world.Systems.Where(s => s.IsWild && s.Id != "c6")) wild.Owner = "nation-b";
        world.Colonies.Add(new Colony { System = "c6", Nation = "nation-b", CyclesLeft = 8 });

        var orders = DecideFor(world, "nation-a").Orders;
        var sent = orders.Where(o => o.Destination == "c6").ToList();
        Assert.NotEmpty(sent);
        Assert.All(sent, o => Assert.Equal(Engagement.Free, o.Engagement));
        // Le feu libre viendra des renforts, à leur arrivée : une bataille réunit toutes les forces du système.
        var there = orders.Single(o => o.Force == "force-a1");
        Assert.Equal((null, Engagement.ReturnFire), (there.Destination, there.Engagement));
    }

    [Fact]
    public void A_suicidal_objective_is_dropped()
    {
        var world = Trial(NationTemper.Aggressive);
        world.Nation("nation-a").Memory = new NationMemory
        {
            Sightings = [new Sighting("force-b1", "nation-b", "c6", 0, [.. Enumerable.Repeat("cruiser.ref1", 20)])],
        };
        Assert.DoesNotContain(DecideFor(world, "nation-a").Ranked, c => c.Place.Id == "c6");
    }

    [Theory]
    [InlineData(NationTemper.Prudent, 1)]
    [InlineData(NationTemper.Balanced, 2)]
    public void The_reserve_stays_in_the_home_constellation(NationTemper temper, int away)
    {
        // Les deux sauvages de chez soi sont pris : il ne reste à vouloir que des lieux lointains.
        var world = Trial(temper);
        world.System("a6").Owner = "nation-a";
        world.System("a7").Owner = "nation-a";
        var orders = DecideFor(world, "nation-a").Orders;
        Assert.Equal(away, orders.Count(o => o.Destination is { } d && world.System(d).Constellation != "alpha"));
    }

    [Fact]
    public void Synthetics_settle_fight_and_write_their_choices()
    {
        var world = Trial(NationTemper.Balanced, NationTemper.Aggressive);
        var loop = Loop(world);
        new Synthetics(TestData.Catalog).Play(loop, 60);

        Assert.True(world.ProvincesOf("nation-a").Count() + world.ProvincesOf("nation-b").Count() > 12);
        Assert.Contains(loop.Journal.Events, e => e.Type.StartsWith("BattleFought", StringComparison.Ordinal));
        var choice = loop.Journal.Events.First(e => e.Phase == Synthetics.Phase);
        Assert.Equal("ObjectiveChosen:Colonise", choice.Type);
        Assert.True(choice.Values.Count >= 3);
        // On ne se bat jamais dans une province (n° 1930).
        Assert.DoesNotContain(world.Relations, r => r.War);
    }

    [Theory]
    [InlineData("missing:meal", 5, 0, 40, 60)]   // un besoin non couvert : import en hausse, export en baisse
    [InlineData("produced:meal", 5, 0, 60, 50)]  // rien ne manque : l'export remonte
    [InlineData("missing:service", 5, 0, 60, 50)] // un service ne s'importe pas : son manque ne change rien
    [InlineData("missing:meal", 5, 200, 40, 40)] // le trésor fond : l'import baisse, même en pénurie
    public void Shares_follow_the_economy_report(string line, long value, long spent, int export, int import)
    {
        var nation = Trial(NationTemper.Balanced).Nation("nation-a") with { Money = 1000, ExportShare = 50, ImportShare = 50 };
        var report = new Report { Nation = nation.Id, Domain = ReportDomain.Economy, Source = "ministry:economy" };
        report.Add(line, value);
        report.Add("spent", spent);
        Assert.Equal((export, import), Statecraft.Shares(nation, report));
    }

    [Fact]
    public void Rivals_sign_then_break_non_aggression_before_firing()
    {
        var world = Trial(NationTemper.Balanced, NationTemper.Aggressive);
        var loop = Loop(world);
        var synthetics = new Synthetics(TestData.Catalog);
        synthetics.Decide(loop);
        // Au départ, personne ne dispute rien : la non-agression est ouverte (37 contre 25) et les deux signent.
        Assert.Contains(TreatyKind.NonAggression, world.RelationOf("nation-a", "nation-b")!.Treaties);

        synthetics.Play(loop, 120);
        var events = loop.Journal.Events.ToList();
        int broken = events.FindIndex(e => e.Type == "TreatyBroken:NonAggression");
        int free = events.FindIndex(e => e.Type == "EngagementSet:Free");
        int battle = events.FindIndex(e => e.Type.StartsWith("BattleFought", StringComparison.Ordinal));
        Assert.True(0 <= broken && broken < free && free < battle, $"rupture {broken}, feu libre {free}, bataille {battle}");
    }

    [Fact]
    public void A_nation_refuses_every_treaty_to_a_rival_it_disputes_a_place_with()
    {
        var world = Trial(NationTemper.Balanced);
        world.Nation("nation-a").Memory = new NationMemory
        {
            Objectives = [new Objective(ObjectiveKind.Colonise, "c6", 60)],
            Sightings = [new Sighting("force-b", "nation-b", "c6", 0, [])],
        };
        Statecraft.Sign(Loop(world));
        // Le lieu est disputé à B seul : A signe toujours avec la mineure.
        Assert.DoesNotContain(world.Relations, r => r.Links("nation-a", "nation-b") && r.Treaties.Count > 0);
        Assert.Contains(TreatyKind.NonAggression, world.RelationOf("nation-a", "mineure-1")!.Treaties);
    }

    [Fact]
    public void Nothing_is_signed_for_a_nation_without_a_synthetic()
    {
        var world = Trial(NationTemper.Balanced);
        world.Nation("nation-b").Temper = null; // la joueuse : c'est à elle de répondre
        Statecraft.Sign(Loop(world));
        Assert.Empty(world.RelationOf("nation-a", "nation-b")?.Treaties ?? []);
        Assert.Empty(world.RelationOf("nation-b", "mineure-1")?.Treaties ?? []);
    }

    [Fact]
    public void Minors_only_trade_and_sign()
    {
        var world = Trial(NationTemper.Balanced);
        var loop = Loop(world);
        new Synthetics(TestData.Catalog).Play(loop, 20);
        Assert.Contains(loop.Journal.Events, e => e.Type == "SharesSet" && world.Nations[e.Source].Kind == NationKind.Minor);
        Assert.Contains(TreatyKind.NonAggression, world.RelationOf("nation-a", "mineure-1")!.Treaties);
        Assert.All(world.Nations.Where(n => n.Kind == NationKind.Minor), n => Assert.Null(n.Memory));
    }

    [Theory]
    [InlineData(NationTemper.Balanced)]
    [InlineData(NationTemper.Chaotic)] // son humeur est dans la sauvegarde, et une phase commence au cycle 40
    public void A_saved_game_goes_on_as_if_never_stopped(NationTemper temper)
    {
        var synthetics = new Synthetics(TestData.Catalog);
        var whole = Trial(temper, NationTemper.Aggressive);
        synthetics.Play(Loop(whole), 40);

        var first = Trial(temper, NationTemper.Aggressive);
        synthetics.Play(Loop(first), 20);
        var second = SituationLoader.Parse(SituationLoader.Save(first));
        synthetics.Play(Loop(second), 40);
        Assert.Equal(SituationLoader.Save(whole), SituationLoader.Save(second));
    }

    [Fact]
    public void Chance_picks_the_founder_when_two_forces_arrive_together()
    {
        var founders = new HashSet<string>();
        for (int cycle = 0; cycle < 20; cycle++)
        {
            var world = Trial(NationTemper.Balanced);
            Put(world, "force-a1", "c6");
            Put(world, "force-b1", "c6");
            var journal = new SpaceOpera.Core.Journal.BattleJournal();
            new ColonisationSystem(world).RunCycle(cycle, journal, _ => { });
            founders.Add(Assert.Single(world.Colonies).Nation);
            // Le tirage est au journal, et la fondation l'a pour cause.
            var drawn = journal.Events.Single(e => e.Type == "FoundingDrawn");
            Assert.Equal(drawn.Id, journal.Events.Single(e => e.Type == "ColonyFounded").Cause);
        }
        Assert.Equal(2, founders.Count);
    }

    [Fact]
    public void The_same_seed_gives_the_same_game()
    {
        var tournament = new SpaceOpera.Bench.Tournament(DataDir, "tranche2-synthetics");
        static string Of(SpaceOpera.Bench.GameResult g) => $"{g.Winner} {g.ProvincesA} {g.ProvincesB} {g.ValueA} {g.ValueB} {string.Join(",", g.Levers.Order())} {g.Choices}";
        Assert.Equal(Of(tournament.PlayOne(NationTemper.Balanced, NationTemper.Aggressive, 7, 6)),
            Of(tournament.PlayOne(NationTemper.Balanced, NationTemper.Aggressive, 7, 6)));
    }
}
