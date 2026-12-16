namespace SpaceOpera.Tests;

using Microsoft.Data.Sqlite;
using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Data;
using SpaceOpera.Runner;

/// <summary>Scénarios en JSON et export SQLite des lots de duels.</summary>
public class ScenarioExportTests
{
    [Fact]
    public void Scenarios_load_with_their_squadrons_and_map()
    {
        var sc = TestData.Catalog.Scenario("duel.patrouille-escorte");
        Assert.Equal(1, sc.Defender);
        Assert.Equal(1000, sc.Seeds);
        Assert.Equal([new Vec2(-50, 0)], sc.ExitPoints);
        Assert.Equal(2, sc.Squadrons.Count);
        Assert.Equal(Mission.Defend, sc.Squadrons[1].Mission);
        Assert.Equal(180, sc.Squadrons[1].Ships[0].HeadingDegrees);
    }

    [Fact]
    public void Builder_numbers_ships_in_file_order_and_weighs_the_emergence()
    {
        var sc = TestData.Catalog.Scenario("duel.porteur-croiseur");
        var state = ScenarioBuilder.Build(TestData.Catalog, sc, 9);
        Assert.Equal([0, 1, 2], state.Ships.Select(s => s.Id.Value));
        Assert.Equal(Math.PI, state.Ships[2].Heading, 9);
        Assert.Equal(new SideId(1), state.Defender);
        Assert.Equal(state.Ships.Where(s => s.Side.Value == 0).Sum(s => s.Mass), state.Emergence!.Mass);
        Assert.NotEmpty(state.Ships[0].Hangar);
    }

    [Fact]
    public void Doctrine_override_applies_to_every_squadron_of_the_side()
    {
        var sc = TestData.Catalog.Scenario("duel.patrouille-escorte");
        var state = ScenarioBuilder.Build(TestData.Catalog, sc, 1, new Dictionary<int, string> { [1] = "prudente" });
        Assert.Equal(Posture.Cautious, state.Squadrons.Single(q => q.Side.Value == 1).Posture);
        Assert.Equal(Posture.Balanced, state.Squadrons.Single(q => q.Side.Value == 0).Posture);
    }

    [Fact]
    public void Demo_battle_is_the_scenario_from_the_file()
    {
        var a = DemoBattle.Run(4, TestData.Catalog);
        var b = BattleRunner.Play(TestData.Catalog, TestData.Catalog.Scenario(DemoBattle.ScenarioId), 4, keepSnapshots: false);
        Assert.Equal(a.Journal.Fingerprint(), b.Journal.Fingerprint());
    }

    [Fact]
    public void Validation_reports_unknown_design_and_budget_overrun()
    {
        var sc = TestData.Catalog.Scenario("duel.patrouille-escorte");
        var bad = sc with
        {
            Budget = 100,
            Squadrons = [sc.Squadrons[0], sc.Squadrons[1] with { Ships = [new ScenarioShip("nope", Vec2.Zero, 0)] }],
        };
        var errors = ScenarioBuilder.Validate(bad, TestData.Catalog).ToList();
        Assert.Contains(errors, e => e.Contains("modèle inconnu nope"));
        var overBudget = ScenarioBuilder.Validate(sc with { Budget = 150 }, TestData.Catalog).ToList();
        Assert.Contains(overBudget, e => e.Contains("camp 1 engage 344 points"));
        Assert.Empty(ScenarioBuilder.Validate(sc, TestData.Catalog));
    }

    [Fact]
    public void Sqlite_export_writes_battles_and_full_detail()
    {
        string path = Path.Combine(Path.GetTempPath(), $"torpeur-{Guid.NewGuid():N}.sqlite");
        try
        {
            var sc = TestData.Catalog.Scenario(DemoBattle.ScenarioId) with { RoundLimit = 5 };
            using (var export = new SqliteExport(path, full: true))
            {
                var state = ScenarioBuilder.Build(TestData.Catalog, sc, 1);
                var rounds = new List<BattleState>();
                var replay = BattleRunner.Play(state, keepSnapshots: false, afterRound: (s, _) => rounds.Add(s.Clone()));
                long id = export.AddBattle("test", sc.Id, 1, "{}", replay.Outcome, state, replay.Journal);
                foreach (var r in rounds) export.AddRound(id, r);
            }
            using var db = new SqliteConnection($"Data Source={path};Pooling=False");
            db.Open();
            long Count(string table)
            {
                using var cmd = db.CreateCommand();
                cmd.CommandText = $"SELECT COUNT(*) FROM {table}";
                return (long)cmd.ExecuteScalar()!;
            }
            Assert.Equal(1, Count("battles"));
            Assert.True(Count("events") > 0);
            Assert.Equal(6 * 7, Count("snapshots")); // départ + 5 rounds, 7 vaisseaux
            using var reason = db.CreateCommand();
            reason.CommandText = "SELECT reason, rounds FROM battles";
            using var row = reason.ExecuteReader();
            Assert.True(row.Read());
            Assert.Equal("RoundLimit", row.GetString(0));
            Assert.Equal(5, row.GetInt32(1));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
            File.Delete(path + "-wal");
            File.Delete(path + "-shm");
        }
    }

    [Fact]
    public void Engagement_duration_sets_round_limit()
    {
        var sc = TestData.Catalog.Scenario("duel.patrouille-escorte");
        Assert.Equal(24 * 60, sc.MaxRounds); // 24 h de rounds de 60 s (n° 654)
        Assert.Equal(72 * 120, (sc with { DurationHours = 72, RoundSeconds = 30 }).MaxRounds);
        Assert.Equal(5, (sc with { RoundLimit = 5 }).MaxRounds);
        Assert.Contains(ScenarioBuilder.Validate(sc with { DurationHours = 12 }, TestData.Catalog), e => e.Contains("n° 654"));
        var state = ScenarioBuilder.Build(TestData.Catalog, sc with { RoundSeconds = 30 }, 1);
        Assert.Equal(48 * 60, state.MaxRounds);
        Assert.Equal(30, state.RoundSeconds);
    }
}

