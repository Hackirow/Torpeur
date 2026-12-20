namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Stations (n° 671, 1367) : trois flancs de deux faces et un cœur, un bouclier possible par flanc, pas de propulsion.</summary>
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
    public void Flank_names_map_to_the_three_flanks_and_weapons_are_flank_mounted()
    {
        const string json = """
        { "designs": [ { "id": "s", "hull": "Station", "station": "Bastion", "sectors": {
            "a": { "cells": 3, "components": [ { "component": "deflector.mk1" }, { "component": "ray.mk1" } ] },
            "b": { "cells": 2, "components": [ { "component": "deflector.mk1" }, { "component": "satcannon.mk1" } ] },
            "c": { "cells": 2, "components": [ { "component": "launcher.mk1" } ] },
            "core":  { "cells": 2, "components": [ { "component": "reactor.mk1" } ] } } } ] }
        """;
        var design = CatalogLoader.LoadDesigns(json)["s"];
        Assert.Equal([Sector.Bow, Sector.Starboard, Sector.Port, Sector.Core], design.Sectors.Keys);
        var modules = ComponentState.FromDesign(design, TestData.Catalog.Component, TestData.Catalog.Weapon);
        Assert.All(modules.Where(m => m.Weapon is not null), m => Assert.Equal(Mount.Flank, m.Mount));
        Assert.Equal(Sector.Port, modules.Single(m => m.Def.Id == "launcher.mk1").Sector);
        Assert.DoesNotContain(DesignValidator.Validate(design, TestData.Catalog), e => e.Contains("montage", StringComparison.Ordinal));
        // N° 1367 : le déflecteur de flanc est permis, pas imposé (le flanc C n'en porte pas).
        Assert.DoesNotContain(DesignValidator.ValidateStation(design, TestData.Catalog), e => e.Contains("déflecteur", StringComparison.Ordinal) || e.Contains("flanc", StringComparison.Ordinal));
    }

    [Fact]
    public void Validator_rejects_propulsion_missing_flank_fourth_side_and_misplaced_class()
    {
        var bastion = TestData.Catalog.Designs["bastion.ref1"];
        var sectors = bastion.Sectors.ToDictionary(kv => kv.Key, kv => kv.Value);
        var flank = sectors[Sector.Port];
        sectors[Sector.Stern] = flank;
        sectors.Remove(Sector.Port);
        sectors[Sector.Starboard] = sectors[Sector.Starboard] with { Components = [.. sectors[Sector.Starboard].Components, new ComponentPlacement("thruster.mk1", 2)] };
        var broken = bastion with { Sectors = sectors, Station = null };
        var errors = DesignValidator.ValidateStation(broken, TestData.Catalog).ToList();
        Assert.Contains(errors, e => e.Contains("sans classe", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("propulseur", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("pas de flanc c", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("trois flancs", StringComparison.Ordinal));

        var cruiser = TestData.Catalog.Designs["cruiser.ref1"] with { Station = StationClass.Fort };
        Assert.Contains(DesignValidator.ValidateStation(cruiser, TestData.Catalog), e => e.Contains("classe de station", StringComparison.Ordinal));
    }

    [Fact]
    public void Station_has_three_flanks_of_two_faces_with_a_shield_each()
    {
        var fort = Ship(0, "fort.ref1", 0, Vec2.Zero, heading: 1.0);
        Assert.Equal(Stations.Facing, fort.Facing);
        foreach (var side in ShipState.ShieldSides)
        {
            Assert.True(fort.ShieldCapacity(side) > 0);
            Assert.Equal(fort.ShieldCapacity(side), fort.ShieldOf(side));
        }
        Assert.Equal(0, fort.ShieldCapacity(Sector.Stern));
        // N° 1367 : chaque flanc tient deux faces, A les deux premières à partir du cap, puis B, puis C (sens horaire).
        Hex Toward(int relative) => fort.Hex + Hex.Directions[Hex.NormalizeFace(fort.Facing + relative)] * 100;
        Sector[] expected = [Sector.Bow, Sector.Bow, Sector.Starboard, Sector.Starboard, Sector.Port, Sector.Port];
        for (int relative = 0; relative < Hex.Faces; relative++)
            Assert.Equal(expected[relative], fort.ExposedTo(Toward(relative)));
        // Contact à portée 0 (n° 1368) : flanc A.
        Assert.Equal(Sector.Bow, fort.ExposedTo(fort.Hex));
        // Un vaisseau garde ses secteurs : proue sur une seule face.
        var cruiser = Ship(1, "cruiser.ref1", 1, Vec2.Zero);
        Assert.Equal(Sector.Starboard, cruiser.ExposedTo(cruiser.Hex + Hex.Directions[Hex.NormalizeFace(cruiser.Facing + 1)] * 100));

        var clone = fort.Clone();
        Assert.Equal(fort.ShieldBow, clone.ShieldBow);
        Assert.Equal(fort.ShieldPort, clone.ShieldPort);
    }

    [Fact]
    public void Hit_on_flank_a_drains_its_shield_and_upkeep_regenerates_it()
    {
        var fort = Ship(0, "fort.ref1", 0, Vec2.Zero);
        // Le flanc A tient la face Stations.Facing et la suivante (n° 1367).
        var shooter = Ship(1, "cruiser.ref1", 1, (Hex.Directions[Stations.Facing] * 50).ToPlane());
        var state = new BattleState { Seed = 1, Ships = [fort, shooter] };
        var journal = new BattleJournal();
        var weapon = TestData.Catalog.Weapon("heavycannon.w1");
        int before = fort.ShieldBow;
        Damage.Apply(state, [new PendingHit(shooter.Id, fort.Id, weapon, shooter.Hex, weapon.HullDestruction, new EventId(0))], journal);
        Assert.True(fort.ShieldBow < before);
        Assert.Equal(fort.ShieldCapacity(Sector.Port), fort.ShieldPort);

        int drained = fort.ShieldBow;
        foreach (var m in fort.Components) m.Powered = true;
        Upkeep.Apply(state, journal);
        Assert.True(fort.ShieldBow > drained);
    }

    [Fact]
    public void Station_serves_weapons_of_every_flank()
    {
        var bastion = Ship(0, "bastion.ref1", 0, Vec2.Zero);
        var state = new BattleState { Seed = 1, Ships = [bastion] };
        Energy.Apply(state, [bastion], new Dictionary<ShipId, SetThrust>(), new BattleJournal());
        foreach (var sector in Stations.Flanks)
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
