namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Mode MJ et ce que chaque camp sait du journal (n° 852).</summary>
public class DisclosureTests
{
    /// <summary>Chaque scénario du catalogue, une graine, couche nation chez les deux camps (plans, replis).</summary>
    private static IEnumerable<(BattleReplay Replay, Disclosure Disclosure)> AllScenarios()
    {
        var catalog = TestData.Catalog;
        var book = ProfileBook.From(catalog);
        foreach (var scenario in catalog.Scenarios.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            var disclosure = new Disclosure();
            var replay = BattleRunner.Play(ScenarioBuilder.Build(catalog, scenario, 1), keepSnapshots: false,
                afterImpulse: (state, _) => disclosure.Observe(state),
                aiFor: side => new NationAi(side, book, catalog.Plans,
                    OpponentProfile.From(catalog.Doctrine(scenario.Squadrons.First(q => q.Side == side.Value).Doctrine))));
            yield return (replay, disclosure);
        }
    }

    [Fact]
    public void Every_event_type_of_the_catalog_scenarios_is_classified()
    {
        var missing = AllScenarios().SelectMany(x => x.Replay.Journal.Events).Select(e => e.Type)
            .Where(t => !Disclosure.IsClassified(t)).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "types à classer dans Disclosure : " + string.Join(", ", missing));
    }

    [Fact]
    public void Each_side_sees_part_of_the_journal_and_the_game_master_sees_it_all()
    {
        var (replay, disclosure) = AllScenarios().First();
        var events = replay.Journal.Events;
        var side0 = disclosure.Visible(events, new SideId(0), gameMaster: false).ToList();
        var side1 = disclosure.Visible(events, new SideId(1), gameMaster: false).ToList();
        Assert.Equal(events.Count, disclosure.Visible(events, new SideId(0), gameMaster: true).Count());
        Assert.InRange(side0.Count, 1, events.Count - 1);
        Assert.InRange(side1.Count, 1, events.Count - 1);
        // La fin de bataille se voit de tous ; les mouvements d'un vaisseau, de son seul camp.
        Assert.Contains(side0, e => e.Type == "BattleEnded");
        Assert.Contains(side1, e => e.Type == "BattleEnded");
        Assert.DoesNotContain(side0.Intersect(side1), e => e.Type == "Moved");
    }

    [Fact]
    public void Damage_inflicted_on_the_enemy_is_hidden_from_the_shooter_outside_game_master_mode()
    {
        var ship0 = ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "escort.ref1", default, 0);
        var ship1 = ShipBuilder.Create(TestData.Catalog, 1, 1, 1, "escort.ref1", default, 0);
        var disclosure = new Disclosure();
        disclosure.Observe(new BattleState { Seed = 1, Ships = [ship0, ship1] });
        var hit = new BattleEvent(new EventId(1), 3, "Fire", "Hit", 0, 1, null, []);
        var cell = new BattleEvent(new EventId(2), 3, "Damage", "CellDestroyed", -1, 1, new EventId(1), []);
        var contact = new BattleEvent(new EventId(3), 3, "Detection", "ContactLevel", 1, 0, null, []);
        Assert.True(disclosure.KnownTo(hit, new SideId(0)));
        Assert.True(disclosure.KnownTo(hit, new SideId(1)));
        Assert.False(disclosure.KnownTo(cell, new SideId(0)));
        Assert.True(disclosure.KnownTo(cell, new SideId(1)));
        Assert.False(disclosure.KnownTo(contact, new SideId(0))); // le camp 0 ne sait pas qu'il est détecté
        Assert.True(disclosure.KnownTo(contact, new SideId(1)));
        var unknown = new BattleEvent(new EventId(4), 3, "Rumor", "NewRule", 0, 0, null, []);
        Assert.False(disclosure.KnownTo(unknown, new SideId(0)));
    }

    [Theory]
    [InlineData(new[] { "1", "--mj" }, null, true)]
    [InlineData(new[] { "--DEBUG" }, null, true)]
    [InlineData(new[] { "--triche", "2" }, null, true)]
    [InlineData(new[] { "1" }, "1", true)]
    [InlineData(new[] { "1" }, "oui", true)]
    [InlineData(new[] { "1" }, "0", false)]
    [InlineData(new[] { "1" }, null, false)]
    public void Game_master_mode_is_an_application_parameter(string[] args, string? environment, bool expected)
    {
        var (on, others) = GameMasterMode.Parse(args, environment);
        Assert.Equal(expected, on);
        Assert.DoesNotContain(others, a => a.StartsWith("--", StringComparison.Ordinal));
    }
}
