namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Strategy;
using SpaceOpera.Data;

/// <summary>Vaisseau durable (n° 1815), gain d'expérience par bataille et entraînement par cycle (n° 1700, 1622).</summary>
public class CrewGainTests
{
    private static Ship Durable(int experience = CrewExperience.Default) =>
        new() { Id = 1, Design = "cruiser.ref1", Nation = 0, Crew = { Size = 100, Experience = experience } };

    [Fact]
    public void A_durable_ship_brings_its_crew_and_damage_into_battle_and_keeps_them_after()
    {
        var catalog = TestData.Catalog;
        var durable = Durable(65);
        durable.CellsLost = [1];
        var state = ShipBuilder.FromFleet(catalog, durable, 0, 0, 0, Vec2.Zero, 0);
        Assert.Equal(65, state.Experience);
        Assert.Equal(1, state.Components[0].CellsLost);
        Assert.Equal(1, state.DestroyedCells[state.Components[0].Sector]);

        state.Components[1].CellsAlive--;
        durable.Keep(state);
        Assert.Equal(1, durable.CellsLost[0]);
        Assert.Equal(1, durable.CellsLost[1]);
        Assert.Equal(state.Components.Length, durable.Stocks.Length);
    }

    [Fact]
    public void A_battle_gives_each_ship_an_intensity_from_zero_to_ten()
    {
        var catalog = TestData.Catalog;
        var state = ScenarioBuilder.Build(catalog, catalog.Scenario(DemoBattle.ScenarioId), 3);
        var before = state.Clone();
        var journal = BattleRunner.Play(state, keepSnapshots: false).Journal;
        var reports = state.Ships.Select(after => ShipBattleReport.From(before.Ships.Single(s => s.Id == after.Id), after, journal)).ToList();
        Assert.All(reports, r => Assert.InRange(r.Intensity, 0, 10));
        Assert.Contains(reports, r => r.Intensity >= ShipBattleReport.EngagedPoints);
        Assert.All(reports.Where(r => r.CellsLost > 0), r => Assert.True(r.Intensity > ShipBattleReport.EngagedPoints));
    }

    [Theory]
    [InlineData(7, ShipStatus.Active, 9)]
    [InlineData(7, ShipStatus.Escaped, 9)]
    [InlineData(7, ShipStatus.Wreck, 7)]
    public void Survival_adds_two_points(int intensity, ShipStatus status, int gain) =>
        Assert.Equal(gain, ExperienceGain.Of(new ShipBattleReport(1, 0, 0, 0, intensity, status)));

    [Fact]
    public void The_gain_is_kept_journaled_and_capped()
    {
        var ship = Durable(95);
        var journal = new BattleJournal();
        ExperienceGain.Apply(ship, new ShipBattleReport(1, 3, 0, 12, 10, ShipStatus.Active), 40, journal);
        Assert.Equal(100, ship.Crew.Experience);
        Assert.Equal(88, ship.Crew.Size);
        Assert.Equal(new CareerEntry(40, "battle", 12), Assert.Single(ship.Career));
        var e = Assert.Single(journal.Events);
        Assert.Equal("ExperienceGained", e.Type);
        Assert.Equal([12, 100, (int)ExperienceRank.Illustrious], e.Values.Select(v => (int)v));

        ExperienceGain.Apply(ship, new ShipBattleReport(1, 9, 0, 0, 10, ShipStatus.Destroyed), 41, journal);
        Assert.Equal(ShipFate.Destroyed, ship.Fate);
    }

    [Fact]
    public void About_ten_hard_battles_lead_from_seasoned_to_illustrious()
    {
        var ship = Durable();
        int battles = 0;
        while (CrewExperience.RankOf(ship.Crew.Experience) != ExperienceRank.Illustrious)
        {
            ExperienceGain.Apply(ship, new ShipBattleReport(1, 0, 0, 0, 5, ShipStatus.Active), battles, new BattleJournal());
            battles++;
        }
        Assert.InRange(battles, 8, 12);
    }

    [Fact]
    public void Training_gives_two_points_per_cycle_up_to_the_crew_cap()
    {
        var green = Durable(0);
        var seasoned = Durable(25);
        var poorlyTrained = Durable(0);
        poorlyTrained.Crew.TrainingCap = 10;
        var veteran = Durable(70);
        var sunk = Durable(0);
        sunk.Fate = ShipFate.Destroyed;
        var clock = new StrategicClock([new CrewTraining(() => [veteran, seasoned, green, poorlyTrained, sunk])]);
        clock.Advance(TurnStep.Shift);
        Assert.Equal(20, green.Crew.Experience);
        Assert.Equal(CrewTraining.DefaultCap, seasoned.Crew.Experience);
        Assert.Equal(10, poorlyTrained.Crew.Experience);
        Assert.Equal(70, veteran.Crew.Experience);
        Assert.Equal(0, sunk.Crew.Experience);
        Assert.Equal(10 + 3 + 5, clock.Journal.Events.Count(e => e.Type == "CrewTrained"));
    }
}
