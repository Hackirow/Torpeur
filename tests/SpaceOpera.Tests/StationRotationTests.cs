namespace SpaceOpera.Tests;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Moteur de station (n° 756) et rotation par sixièmes de tour (n° 758).</summary>
public class StationRotationTests
{
    private static ShipState Fort() => ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "fort.ref1", Vec2.Zero, 0);
    private static BattleState State(ShipState ship) => new() { Seed = 1, Ships = [ship] };

    [Fact]
    public void Every_reference_station_has_a_drive_in_its_core()
    {
        foreach (var id in new[] { "bastion.ref1", "fort.ref1", "citadelle.ref1" })
            Assert.Contains(TestData.Catalog.Designs[id].Sectors[Sector.Core].Components,
                p => TestData.Catalog.Component(p.ComponentId).EffectsOf<StationDrive>().Any());
        var design = TestData.Catalog.Designs["fort.ref1"];
        var core = design.Sectors[Sector.Core];
        var stripped = design with { Sectors = new Dictionary<Sector, SectorLayout>(design.Sectors)
            { [Sector.Core] = core with { Components = [.. core.Components.Where(p => !TestData.Catalog.Component(p.ComponentId).EffectsOf<StationDrive>().Any())] } } };
        Assert.Contains(DesignValidator.ValidateStation(stripped, TestData.Catalog), e => e.Contains("moteur de station"));
    }

    [Fact]
    public void A_quarter_turn_takes_mass_over_power_impulses_then_turns_90_degrees()
    {
        var fort = Fort();
        var state = State(fort);
        int impulses = StationRotation.QuarterTurnImpulses(fort);
        Assert.Equal((int)Math.Ceiling(fort.Mass / StationRotation.DrivePower(fort)), impulses);
        var rules = new BattleRules();
        var journal = new BattleJournal();
        rules.Step(state, [new RotateStation(fort.Id, 1)], journal);
        Assert.True(StationRotation.IsRotating(fort));
        Assert.True(fort.Components.Single(m => m.Def.EffectsOf<StationDrive>().Any()).Powered);
        Assert.Equal(StationRotation.FirePenaltyPercent, SquadronCommand.PenaltyPercent(state, fort));
        for (int i = 1; i < impulses; i++) rules.Step(state, [], journal);
        Assert.False(StationRotation.IsRotating(fort));
        Assert.Equal(Hex.NormalizeFace(Stations.Facing + 1), fort.Facing);
        Assert.Contains(journal.Events, e => e.Type == "RotationCompleted");
        rules.Step(state, [], journal);
        Assert.False(fort.Components.Single(m => m.Def.EffectsOf<StationDrive>().Any()).Powered);
    }

    [Fact]
    public void Without_a_drive_a_station_cannot_turn_and_ships_never_quarter_turn()
    {
        var fort = Fort();
        foreach (var m in fort.Components.Where(m => m.Def.EffectsOf<StationDrive>().Any())) m.CellsAlive = 0;
        var journal = new BattleJournal();
        new BattleRules().Step(State(fort), [new RotateStation(fort.Id, 1)], journal);
        Assert.False(StationRotation.IsRotating(fort));
        Assert.Contains(journal.Events, e => e.Type == "CommandRejected");

        var cruiser = ShipBuilder.Create(TestData.Catalog, 1, 0, 0, "cruiser.ref1", Vec2.Zero, 0);
        Assert.False(StationRotation.Start(State(cruiser), cruiser, 1, new BattleJournal()));
    }

    [Fact]
    public void While_turning_the_exposed_deflector_does_not_cover()
    {
        var fort = Fort();
        fort.RotationQuarters = 1;
        var weapon = TestData.Catalog.Weapons.Values.First(w => w.ShieldDisruption > 0);
        int before = fort.ShieldOf(Sector.Bow);
        Assert.True(before > 0);
        var hit = new PendingHit(new ShipId(9), fort.Id, weapon with { ShieldDisruption = before, HullDestruction = 0 }, Hex.Directions[Stations.Facing] * 100, 0, default);
        Damage.Apply(State(fort), [hit], new BattleJournal());
        Assert.Equal(before - before * StationRotation.ShieldSharePercent / 100, fort.ShieldOf(Sector.Bow));
    }

    /// <summary><paramref name="damage"/> : 0 = vert, 1 = orange (une case), 2 = rouge (la moitié des cases).</summary>
    [Theory]
    [InlineData(Temperament.Prudent, 1, true)]
    [InlineData(Temperament.Bold, 1, false)]
    [InlineData(Temperament.Bold, 2, true)]
    [InlineData(Temperament.Prudent, 0, false)]
    public void The_officer_turns_at_orange_if_prudent_and_at_red_if_bold(Temperament temperament, int damage, bool turns)
    {
        var fort = Fort();
        int cells = fort.Design.Sectors[Sector.Bow].Cells;
        fort.DestroyedCells[Sector.Bow] = damage switch { 0 => 0, 1 => 1, _ => (cells + 1) / 2 };
        Assert.Equal(turns, StationRotation.Advice(fort, (Hex.Directions[Stations.Facing] * 100).ToPlane(), temperament) != 0);
    }

    [Fact]
    public void The_officer_turns_the_shortest_way_to_a_sound_flank()
    {
        // Le flanc A tient deux faces (n° 1367). Menace sur sa première face : un sixième de tour horaire présente le
        // flanc C, il en faudrait deux dans l'autre sens pour présenter B. Sur sa seconde face, c'est l'inverse.
        var fort = Fort();
        fort.DestroyedCells[Sector.Bow] = (fort.Design.Sectors[Sector.Bow].Cells + 1) / 2;
        Vec2 From(int relative) => (Hex.Directions[Hex.NormalizeFace(Stations.Facing + relative)] * 100).ToPlane();
        Assert.Equal(1, StationRotation.Advice(fort, From(0), Temperament.Prudent));
        Assert.Equal(-1, StationRotation.Advice(fort, From(1), Temperament.Prudent));
        // Si le flanc le plus proche est aussi abîmé, l'officier fait les deux sixièmes vers l'autre.
        fort.DestroyedCells[Sector.Port] = fort.Design.Sectors[Sector.Port].Cells;
        Assert.Equal(-1, StationRotation.Advice(fort, From(0), Temperament.Prudent));
    }
}
