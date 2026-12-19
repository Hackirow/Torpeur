namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Stations (n° 671, 687, 689, 707) : secteurs cardinaux, un bouclier par côté, pas de propulsion.</summary>
public class StationTests
{
    private static ShipState Ship(int id, string design, int side, Vec2 pos, double heading = 0)
        => ShipBuilder.Create(TestData.Catalog, id, side, side, design, pos, heading);

    [Theory]
    [InlineData("bastion.ref1", StationClass.Bastion, 4)]
    [InlineData("fort.ref1", StationClass.Fort, 5)]
    [InlineData("citadelle.ref1", StationClass.Citadelle, 6)]
    public void Reference_stations_are_valid_redundant_and_have_their_class(string id, StationClass expected, int bastions)
    {
        var design = TestData.Catalog.Designs[id];
        Assert.True(design.IsStation);
        Assert.Equal(expected, design.Station);
        Assert.Equal(bastions, Stations.Bastions(expected));
        Assert.Empty(DesignValidator.Validate(design, TestData.Catalog));
        Assert.Empty(Redundancy.Shortfalls(design, TestData.Catalog));
        var stats = DesignStats.Compute(design, TestData.Catalog);
        Assert.Equal(0, stats.Acceleration);
        Assert.Null(stats.HyperMaxMass);
        // Pas de flanc engagé : toute la demande compte pour la marge d'énergie.
        Assert.Equal(stats.EnergyDemand, stats.EnergyDemandOneFlank);
    }

    [Fact]
    public void Cardinal_sectors_map_to_the_four_arcs_and_weapons_take_their_side_mount()
    {
        const string json = """
        { "designs": [ { "id": "s", "hull": "Station", "station": "Bastion", "sectors": {
            "north": { "cells": 3, "components": [ { "component": "deflector.mk1" }, { "component": "ray.mk1" } ] },
            "east":  { "cells": 2, "components": [ { "component": "deflector.mk1" }, { "component": "satcannon.mk1" } ] },
            "south": { "cells": 2, "components": [ { "component": "deflector.mk1" }, { "component": "launcher.mk1" } ] },
            "west":  { "cells": 1, "components": [ { "component": "deflector.mk1" } ] },
            "core":  { "cells": 2, "components": [ { "component": "reactor.mk1" } ] } } } ] }
        """;
        var design = CatalogLoader.LoadDesigns(json)["s"];
        Assert.Equal([Sector.Bow, Sector.Starboard, Sector.Stern, Sector.Port, Sector.Core], design.Sectors.Keys);
        var modules = ComponentState.FromDesign(design, TestData.Catalog.Component, TestData.Catalog.Weapon);
        Assert.Equal(Mount.Chase, modules.Single(m => m.Def.Id == "ray.mk1").Mount);
        Assert.Equal(Mount.Flank, modules.Single(m => m.Def.Id == "satcannon.mk1").Mount);
        Assert.Equal(Mount.Retreat, modules.Single(m => m.Def.Id == "launcher.mk1").Mount);
        Assert.DoesNotContain(DesignValidator.Validate(design, TestData.Catalog), e => e.Contains("montage", StringComparison.Ordinal));
    }

    [Fact]
    public void Validator_rejects_propulsion_missing_deflector_and_misplaced_class()
    {
        var bastion = TestData.Catalog.Designs["bastion.ref1"];
        var sectors = bastion.Sectors.ToDictionary(kv => kv.Key, kv => kv.Value);
        var west = sectors[Sector.Port];
        sectors[Sector.Port] = west with { Components = [.. west.Components.Where(p => p.ComponentId != "deflector.mk1"), new ComponentPlacement("thruster.mk1", 2)] };
        var broken = bastion with { Sectors = sectors, Station = null };
        var errors = DesignValidator.ValidateStation(broken, TestData.Catalog).ToList();
        Assert.Contains(errors, e => e.Contains("sans classe", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("propulseur", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("ouest", StringComparison.Ordinal));

        var cruiser = TestData.Catalog.Designs["cruiser.ref1"] with { Station = StationClass.Fort };
        Assert.Contains(DesignValidator.ValidateStation(cruiser, TestData.Catalog), e => e.Contains("classe de station", StringComparison.Ordinal));
    }

    [Fact]
    public void Station_faces_north_and_has_a_shield_on_each_side()
    {
        var fort = Ship(0, "fort.ref1", 0, Vec2.Zero, heading: 1.0);
        Assert.Equal(Stations.Facing, fort.Facing);
        foreach (var side in ShipState.ShieldSides)
        {
            Assert.True(fort.ShieldCapacity(side) > 0);
            Assert.Equal(fort.ShieldCapacity(side), fort.ShieldOf(side));
        }
        // Une menace par la face de proue frappe le nord, par les faces suivantes dans le sens horaire l'est.
        Hex Toward(int relative) => fort.Hex + Hex.Directions[Hex.NormalizeFace(fort.Facing + relative)] * 100;
        Assert.Equal(Sector.Bow, HexArcs.ExposedSector(fort.Hex, fort.Facing, Toward(0)));
        Assert.Equal(Sector.Starboard, HexArcs.ExposedSector(fort.Hex, fort.Facing, Toward(1)));
        Assert.Equal(Sector.Stern, HexArcs.ExposedSector(fort.Hex, fort.Facing, Toward(3)));
        Assert.Equal(Sector.Port, HexArcs.ExposedSector(fort.Hex, fort.Facing, Toward(5)));

        var clone = fort.Clone();
        Assert.Equal(fort.ShieldBow, clone.ShieldBow);
        Assert.Equal(fort.ShieldStern, clone.ShieldStern);
    }

    [Fact]
    public void Hit_from_the_north_drains_the_north_shield_and_upkeep_regenerates_it()
    {
        var fort = Ship(0, "fort.ref1", 0, Vec2.Zero);
        // Le côté nord de la station regarde la face Stations.Facing (transitoire, avant les trois flancs du n° 1367).
        var shooter = Ship(1, "cruiser.ref1", 1, (Hex.Directions[Stations.Facing] * 50).ToPlane());
        var state = new BattleState { Seed = 1, Ships = [fort, shooter] };
        var journal = new BattleJournal();
        var weapon = TestData.Catalog.Weapon("heavycannon.w1");
        int before = fort.ShieldBow;
        Damage.Apply(state, [new PendingHit(shooter.Id, fort.Id, weapon, shooter.Position, weapon.HullDestruction, new EventId(0))], journal);
        Assert.True(fort.ShieldBow < before);
        Assert.Equal(fort.ShieldCapacity(Sector.Port), fort.ShieldPort);

        int drained = fort.ShieldBow;
        foreach (var m in fort.Components) m.Powered = true;
        Upkeep.Apply(state, journal);
        Assert.True(fort.ShieldBow > drained);
    }

    [Fact]
    public void Station_serves_weapons_of_every_side()
    {
        var bastion = Ship(0, "bastion.ref1", 0, Vec2.Zero);
        var state = new BattleState { Seed = 1, Ships = [bastion] };
        Energy.Apply(state, [bastion], new Dictionary<ShipId, SetThrust>(), new BattleJournal());
        foreach (var sector in new[] { Sector.Bow, Sector.Starboard, Sector.Stern, Sector.Port })
            Assert.All(bastion.Components.Where(m => m.Sector == sector && m.Weapon is not null), m => Assert.True(m.Powered));
    }

    [Fact]
    public void Station_rejects_thrust_and_stays_in_place()
    {
        var bastion = Ship(0, "bastion.ref1", 0, new Vec2(10, 20));
        var start = bastion.Hex;
        var state = new BattleState { Seed = 1, Ships = [bastion] };
        var journal = new BattleJournal();
        new BattleRules().Step(state, [new SetThrust(bastion.Id, 1, 0)], journal);
        Assert.Equal(start, bastion.Hex);
        Assert.Equal(Stations.Facing, bastion.Facing);
        Assert.Single(journal.Events, e => e.Type == "CommandRejected" && e.Source == 0);
    }

    [Theory]
    [InlineData("siege.bastion", 1)]
    [InlineData("siege.fort", 1)]
    [InlineData("siege.citadelle", 1)]
    [InlineData("siege.fortification", 3)]
    public void Siege_scenarios_run_and_stations_never_move(string id, int stations)
    {
        var scenario = TestData.Catalog.Scenario(id) with { ImpulseLimit = 60 };
        var start = ScenarioBuilder.Build(TestData.Catalog, scenario, 2).Ships
            .Where(s => s.Design.IsStation).ToDictionary(s => s.Id, s => s.Position);
        Assert.Equal(stations, start.Count);
        var replay = BattleRunner.Play(TestData.Catalog, scenario, 2, keepSnapshots: true);
        var last = replay.Snapshots[^1];
        foreach (var (shipId, position) in start)
            Assert.Equal(position, last.Ships.Single(s => s.Id == shipId).Position);
        Assert.DoesNotContain(replay.Journal.Events, e => e.Type == "CommandRejected" && start.ContainsKey(new ShipId(e.Source)));
    }
}
