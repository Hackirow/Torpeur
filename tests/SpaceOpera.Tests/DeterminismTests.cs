namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Même graine, mêmes définitions, même runtime : même journal à l'octet près (n° 293).</summary>
public class DeterminismTests
{
    [Fact]
    public void Same_seed_gives_same_fingerprint()
        => Assert.Equal(Run(11).Fingerprint(), Run(11).Fingerprint());

    [Fact]
    public void Replay_from_a_clone_gives_the_same_suffix()
    {
        var (state, rules, ais) = Setup(3);
        for (int i = 0; i < 10; i++) rules.Step(state, Decide(ais, state), new BattleJournal());

        var clone = state.Clone();
        var tailA = new BattleJournal();
        var tailB = new BattleJournal();
        for (int i = 0; i < 20; i++)
        {
            rules.Step(state, Decide(ais, state), tailA);
            rules.Step(clone, Decide(ais, clone), tailB);
        }
        Assert.Equal(tailA.Fingerprint(), tailB.Fingerprint());
    }

    [Fact]
    public void Battle_ends_at_impulse_limit()
    {
        var (state, rules, ais) = Setup(5, maxImpulses: 12);
        var journal = new BattleJournal();
        BattleOutcome? outcome = null;
        int steps = 0;
        while (outcome is null) { outcome = rules.Step(state, Decide(ais, state), journal); steps++; }
        Assert.Equal(12, steps);
        Assert.Equal("ImpulseLimit", outcome.Reason);
    }


    [Fact]
    public void Velocity_is_conserved_without_thrust()
    {
        var (state, rules, _) = Setup(1);
        var ship = state.Ships[0];
        ship.Speed = new Hex(3, -2);
        var start = ship.Hex;
        rules.Step(state, [], new BattleJournal());
        rules.Step(state, [], new BattleJournal());
        Assert.Equal(new Hex(3, -2), ship.Speed);
        Assert.Equal(start + new Hex(6, -4), ship.Hex);
    }

    private static BattleJournal Run(ulong seed)
    {
        var (state, rules, ais) = Setup(seed);
        var journal = new BattleJournal();
        while (rules.Step(state, Decide(ais, state), journal) is null) { }
        return journal;
    }

    private static List<ICommand> Decide(IBattleAi[] ais, BattleState state) => ais.SelectMany(a => a.Decide(state)).ToList();

    private static (BattleState, BattleRules, IBattleAi[]) Setup(ulong seed, int maxImpulses = 60)
    {
        var catalog = TestData.Catalog;
        ShipState Ship(int id, string design, int side, Vec2 pos, double heading)
            => ShipBuilder.Create(catalog, id, side, side, design, pos, heading);
        var state = new BattleState
        {
            Seed = seed, MaxImpulses = maxImpulses,
            Ships = [Ship(0, "patrol.ref2", 0, Vec2.Zero, 0), Ship(1, "escort.ref1", 1, new Vec2(500, 0), Math.PI)],
        };
        var ais = new IBattleAi[] { new FixedHeadingAi(new SideId(0), 0.3), new FixedHeadingAi(new SideId(1), Math.PI - 0.3) };
        return (state, new BattleRules(), ais);
    }
}
