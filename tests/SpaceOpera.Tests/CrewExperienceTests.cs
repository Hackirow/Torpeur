namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Expérience d'un équipage en bataille (n° 1620, 1621, 1631, 1702, rangs du n° 1728).</summary>
public class CrewExperienceTests
{
    [Theory]
    [InlineData(0, ExperienceRank.Novice)]
    [InlineData(19, ExperienceRank.Novice)]
    [InlineData(20, ExperienceRank.Seasoned)]
    [InlineData(40, ExperienceRank.Proven)]
    [InlineData(60, ExperienceRank.Veteran)]
    [InlineData(80, ExperienceRank.Illustrious)]
    [InlineData(100, ExperienceRank.Illustrious)]
    public void Five_ranks_of_twenty_points(int experience, ExperienceRank rank) =>
        Assert.Equal(rank, CrewExperience.RankOf(experience));

    [Fact]
    public void A_seasoned_crew_is_neutral_and_the_default()
    {
        Assert.Equal(ExperienceRank.Seasoned, CrewExperience.RankOf(CrewExperience.Default));
        Assert.Equal(0, CrewExperience.MoveContext(CrewExperience.Default));
        Assert.Equal(100, CrewExperience.SpeedPercent(CrewExperience.Default));
        Assert.Equal(100, CrewExperience.CohesionDropPercent(CrewExperience.Default));
        Assert.Empty(CrewExperience.Modifiers(CrewExperience.Default));
        Assert.Equal("rank.seasoned", CrewExperience.GlossaryKey(ExperienceRank.Seasoned));
    }

    [Fact]
    public void Move_context_follows_the_scale_of_ranks() =>
        Assert.Equal([-10, 0, 5, 10, 15], new[] { 0, 20, 40, 60, 80 }.Select(CrewExperience.MoveContext));

    [Fact]
    public void Repair_and_rearm_go_from_three_quarters_to_five_quarters()
    {
        Assert.Equal(75, CrewExperience.SpeedPercent(0));
        Assert.Equal(125, CrewExperience.SpeedPercent(100));
        Assert.Equal(4, CrewExperience.RearmImpulses(4, CrewExperience.Default));
        Assert.Equal(6, CrewExperience.RearmImpulses(4, 0));     // 4 ÷ 0,75 = 5,3 → 6
        Assert.Equal(8, CrewExperience.RearmImpulses(10, 100));  // 10 ÷ 1,25
        Assert.Equal(13, CrewExperience.RepairInterval(10, 0));
        Assert.Equal(8, CrewExperience.RepairInterval(10, 100));
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(20, 60)]
    [InlineData(100, 70)]
    public void Cohesion_falls_faster_for_a_novice_crew(int experience, int cohesion)
    {
        var sq = new SquadronState
        {
            Id = new SquadronId(0), Side = new SideId(0), PointsCommitted = 100, PointsLost = 40, CrewExperience = experience,
        };
        Assert.Equal(cohesion, sq.Cohesion);
    }

    [Fact]
    public void A_scenario_crew_rank_is_journaled_and_sets_the_fire_move_context()
    {
        var catalog = TestData.Catalog;
        var scenario = catalog.Scenario(DemoBattle.ScenarioId);
        var veteran = scenario with
        {
            Squadrons = [.. scenario.Squadrons.Select(q => q.Side == 0 ? q with { Experience = 85 } : q)],
        };
        var state = ScenarioBuilder.Build(catalog, veteran, 7);
        Assert.All(state.Ships.Where(s => s.Side.Value == 0), s => Assert.Equal(85, s.Experience));
        var journal = BattleRunner.Play(state, keepSnapshots: false).Journal;

        var announced = journal.Events.Where(e => e.Type == "CrewExperience").ToList();
        Assert.NotEmpty(announced);
        Assert.All(announced, e => Assert.Equal((int)ExperienceRank.Illustrious, (int)e.Values[1]));
        Assert.True(Disclosure.IsClassified("CrewExperience"));

        var sideOf = state.Ships.ToDictionary(s => s.Id.Value, s => s.Side.Value);
        var solutions = journal.Events.Where(e => e.Type == "FireSolution").ToList();
        Assert.Contains(solutions, e => sideOf[e.Source] == 0);
        Assert.All(solutions, e => Assert.Equal(sideOf[e.Source] == 0 ? 15 : 0, (int)e.Values[^1]));
    }

    [Fact]
    public void A_default_scenario_journals_no_crew_rank()
    {
        var catalog = TestData.Catalog;
        var state = ScenarioBuilder.Build(catalog, catalog.Scenario(DemoBattle.ScenarioId), 7);
        var journal = BattleRunner.Play(state, keepSnapshots: false).Journal;
        Assert.DoesNotContain(journal.Events, e => e.Type == "CrewExperience");
    }
}
