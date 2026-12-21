namespace SpaceOpera.Tests;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Strategy;

/// <summary>Boucle du tour stratégique (n° 1541, 1550).</summary>
public class StrategicClockTests
{
    /// <summary>Système d'essai : compte les cycles joués et lève une interruption aux cycles donnés.</summary>
    private sealed class Probe(string name, InterruptKind kind, params long[] at) : ICycleSystem
    {
        public List<long> Seen { get; } = [];
        public string Name => name;

        public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
        {
            Seen.Add(cycle);
            if (at.Contains(cycle)) raise(new Interrupt(kind, cycle, 7));
        }
    }

    [Theory]
    [InlineData(TurnStep.Cycle, 1)]
    [InlineData(TurnStep.Shift, 10)]
    [InlineData(TurnStep.Phase, 40)]
    public void A_quiet_step_plays_its_full_length(TurnStep step, int cycles)
    {
        var probe = new Probe("probe", InterruptKind.Contact);
        var clock = new StrategicClock([probe]);
        var report = clock.Advance(step);
        Assert.Equal(cycles, report.CyclesPlayed);
        Assert.False(report.Interrupted);
        Assert.Equal(cycles, clock.Cycle);
    }

    [Fact]
    public void An_interrupt_stops_the_step_after_its_cycle_is_played_by_every_system()
    {
        var first = new Probe("contact", InterruptKind.Contact, 3);
        var second = new Probe("economy", InterruptKind.Shortage);
        var clock = new StrategicClock([first, second]);
        var report = clock.Advance(TurnStep.Phase);
        Assert.True(report.Interrupted);
        Assert.Equal(4, report.CyclesPlayed);
        Assert.Equal([0L, 1, 2, 3], second.Seen);
        // Le pas suivant reprend au cycle 4.
        Assert.Equal(4, clock.Advance(TurnStep.Cycle).FirstCycle);
    }

    [Fact]
    public void A_disabled_kind_is_logged_but_does_not_stop()
    {
        var probe = new Probe("probe", InterruptKind.Diplomacy, 2);
        var clock = new StrategicClock([probe], new InterruptOptions().Disable(InterruptKind.Diplomacy));
        var report = clock.Advance(TurnStep.Shift);
        Assert.False(report.Interrupted);
        Assert.Equal(10, report.CyclesPlayed);
        var logged = Assert.Single(clock.Journal.Events, e => e.Type == "Interrupt:diplomacy");
        Assert.Equal(0, logged.Values[0]);
        Assert.NotNull(logged.Cause);
    }

    [Fact]
    public void Domains_can_declare_their_own_kinds()
    {
        var famine = new InterruptKind("famine");
        var probe = new Probe("economy", famine, 0);
        var report = new StrategicClock([probe]).Advance(TurnStep.Shift);
        Assert.Equal(famine, Assert.Single(report.Interrupts).Kind);
        Assert.Equal(13, InterruptKind.Decided.Count);
        Assert.Equal(13, InterruptKind.Decided.Select(k => k.Id).Distinct().Count());
    }

    [Fact]
    public void Same_systems_same_steps_same_journal()
    {
        string Run(params TurnStep[] steps)
        {
            var clock = new StrategicClock([new Probe("a", InterruptKind.Arrival, 5, 17)]);
            foreach (var s in steps) clock.Advance(s);
            return clock.Journal.Fingerprint();
        }
        Assert.Equal(Run(TurnStep.Phase, TurnStep.Shift), Run(TurnStep.Phase, TurnStep.Shift));
    }
}
