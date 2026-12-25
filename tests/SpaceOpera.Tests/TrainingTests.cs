namespace SpaceOpera.Tests;

using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>
/// Qualité de l'entraînement (n° 1936 à 1938) et remplacement des pertes (n° 1622, 1940, 1941). La force A, trois
/// équipages de 100 marins, est à quai à a1 ; l'école de a1 a deux équipes, donc 200 places.
/// </summary>
public class TrainingTests
{
    private readonly World _world = SituationLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "situations", "tranche2.json"));
    private readonly BattleJournal _journal = new();

    private Planet Port => _world.Planet("a1-prime");
    private Building School => Port.Buildings.Single(b => b.Kind == "arsenal.school");
    private int[] Experience => [.. _world.ShipsOf(_world.Force("force-a")).Select(s => s.Crew.Experience)];

    private void Start(int first, int second, int third)
    {
        int[] experience = [first, second, third];
        for (int id = 1; id <= 3; id++) _world.Ship(id).Crew.Experience = experience[id - 1];
    }

    private void Play(int cycles)
    {
        var training = new CrewTraining(_world, TestData.Buildings);
        for (int cycle = 0; cycle < cycles; cycle++) training.RunCycle(cycle, _journal, _ => { });
    }

    [Fact]
    public void Without_support_a_crew_stops_at_ten()
    {
        School.Teams = 0;
        Start(0, 0, 9);
        Play(1);
        Assert.Equal([2, 2, 10], Experience);
        Play(20);
        Assert.Equal([10, 10, 10], Experience);
    }

    [Fact]
    public void A_school_leads_to_twenty_and_the_most_advanced_crews_go_first()
    {
        Start(10, 14, 12);
        Play(1);
        // 200 places : les équipages 2 et 3 y entrent ; le premier attend, à son plafond de 10.
        Assert.Equal([10, 16, 14], Experience);
        Play(20);
        Assert.Equal([20, 20, 20], Experience);
    }

    [Fact]
    public void A_school_short_of_energy_has_fewer_places()
    {
        School.LastSupply = 50;
        Start(10, 10, 10);
        Play(1);
        Assert.Equal([12, 10, 10], Experience);
    }

    [Fact]
    public void Exercises_add_five_points_and_burn_condensate_only_while_the_crew_progresses()
    {
        School.Teams = 0;
        _world.Nation("nation-a").Exercises = true;
        Port.Stocks[CrewTraining.ExerciseResource] = 1000;
        Start(11, 15, 15);
        Play(10);
        Assert.Equal([15, 15, 15], Experience);
        // Deux cycles de progrès pour un seul équipage de 100 marins, à 20 condensats chacun.
        Assert.Equal(1000 - 2 * 20, Port.Stock(CrewTraining.ExerciseResource));
    }

    [Fact]
    public void Exercises_without_condensate_bring_nothing()
    {
        School.Teams = 0;
        _world.Nation("nation-a").Exercises = true;
        Port.Stocks[CrewTraining.ExerciseResource] = 19;
        Start(10, 10, 10);
        Play(5);
        Assert.Equal([10, 10, 10], Experience);
        Assert.Equal(19, Port.Stock(CrewTraining.ExerciseResource));
    }

    [Theory]
    [InlineData(39, 10)]
    [InlineData(40, 15)]
    public void A_proven_crew_in_the_same_port_instructs_the_others(int instructor, int expected)
    {
        School.Teams = 0;
        Start(instructor, 0, 0);
        Play(20);
        Assert.Equal([instructor, expected, expected], Experience);
    }

    [Fact]
    public void One_instructor_takes_five_crews_at_a_time()
    {
        School.Teams = 0;
        Start(40, 10, 10);
        var force = _world.Force("force-a");
        for (int id = 101; id <= 104; id++)
        {
            _world.Ships.Add(new Ship { Id = id, Design = "escort.ref1", Nation = 0, Assignment = force.Id, Location = "a1", Crew = { Size = 100, Experience = 10 } });
            force.Ships.Add(id);
        }
        Play(1);
        Assert.Equal(5, _world.ShipsOf(force).Count(s => s.Crew.Experience == 12));
        Play(10);
        Assert.Equal(6, _world.ShipsOf(force).Count(s => s.Crew.Experience == 15));
    }

    /// <summary>Trois équipages novices et une instructrice : avec deux équipes d'école au lieu de trois, le dernier attend sa place.</summary>
    [Theory]
    [InlineData(3, 15)]
    [InlineData(2, 20)]
    public void All_supports_together_lead_to_thirty(int schoolTeams, int cycles)
    {
        School.Teams = schoolTeams;
        _world.Nation("nation-a").Exercises = true;
        Port.Stocks[CrewTraining.ExerciseResource] = 100_000;
        Start(0, 0, 0);
        var force = _world.Force("force-a");
        _world.Ships.Add(new Ship { Id = 101, Design = "escort.ref1", Nation = 0, Assignment = force.Id, Location = "a1", Crew = { Size = 100, Experience = 80 } });
        force.Ships.Add(101);
        Play(cycles - 1);
        Assert.NotEqual([30, 30, 30, 80], Experience);
        Play(1);
        Assert.Equal([30, 30, 30, 80], Experience);
    }

    [Fact]
    public void Losses_are_replaced_at_home_with_the_weighted_average()
    {
        School.Teams = 0;
        Start(60, 10, 10);
        _world.Ship(1).Crew.Size = 75;
        Play(1);
        Assert.Equal(100, _world.Ship(1).Crew.Size);
        Assert.Equal(45, _world.Ship(1).Crew.Experience);
        var replaced = Assert.Single(_journal.Events, e => e.Type == "CrewReplenished");
        Assert.Equal([25, 45], replaced.Values);
    }

    [Fact]
    public void Losses_are_not_replaced_abroad()
    {
        var force = _world.Force("force-a");
        force.Location = "b1";
        foreach (var ship in _world.ShipsOf(force)) ship.Location = "b1";
        _world.Ship(1).Crew.Size = 75;
        Play(5);
        Assert.Equal(75, _world.Ship(1).Crew.Size);
    }

    [Fact]
    public void A_save_keeps_the_normal_size_of_a_reduced_crew()
    {
        _world.Ship(1).Crew.Size = 75;
        var again = SituationLoader.Parse(SituationLoader.Save(_world));
        Assert.Equal(75, again.Ship(1).Crew.Size);
        Assert.Equal(100, again.Ship(1).Crew.Complement);
    }
}
