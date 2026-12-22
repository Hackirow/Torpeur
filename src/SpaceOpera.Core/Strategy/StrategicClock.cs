namespace SpaceOpera.Core.Strategy;

using SpaceOpera.Core.Journal;

/// <summary>Une règle du jeu stratégique, jouée une fois par cycle (n° 1541).</summary>
public interface ICycleSystem
{
    /// <summary>Nom court, écrit au journal comme phase de ses événements.</summary>
    string Name { get; }

    /// <summary>Joue le cycle. Toute interruption passe par <paramref name="raise"/>.</summary>
    void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise);
}

/// <summary>Bilan d'un pas de décision : cycles joués et interruptions levées, dans l'ordre.</summary>
public sealed record TurnReport(long FirstCycle, int CyclesPlayed, bool Interrupted, IReadOnlyList<Interrupt> Interrupts);

/// <summary>
/// Boucle du tour stratégique (n° 1541, 1550). Le jeu avance cycle par cycle ; le joueur ne décide qu'au bout du pas
/// choisi (1 cycle, 1 shift ou 1 phase). Une interruption active arrête le pas à la fin du cycle où elle survient :
/// le cycle se joue en entier, pour que tous les systèmes aient vu le même temps. Les systèmes passent dans l'ordre
/// où on les a donnés, jamais dans un ordre de dictionnaire. Le pas, chaque interruption et la fin du pas vont au
/// journal (le champ impulse y porte le cycle). <paramref name="endOfCycle"/>, s'il est donné, est appelé à la fin de
/// chaque cycle avec les interruptions de ce cycle, actives ou non : c'est là que l'orchestrateur joue les scènes.
/// </summary>
public sealed class StrategicClock(IReadOnlyList<ICycleSystem> systems, InterruptOptions? options = null,
    Action<long, IReadOnlyList<Interrupt>>? endOfCycle = null)
{
    public const string Phase = "Strategy";

    private readonly InterruptOptions _options = options ?? new InterruptOptions();

    /// <summary>Prochain cycle à jouer.</summary>
    public long Cycle { get; private set; }

    /// <summary>Reprend une partie sauvegardée au cycle donné.</summary>
    public void StartAt(long cycle) => Cycle = cycle;

    public BattleJournal Journal { get; } = new();

    public TurnReport Advance(TurnStep step)
    {
        long first = Cycle;
        var start = Journal.Add((int)first, Phase, "TurnStarted", -1, -1, null, (int)step);
        var raised = new List<Interrupt>();
        bool stop = false;
        int played = 0;
        while (played < (int)step && !stop)
        {
            long cycle = Cycle;
            int firstOfCycle = raised.Count;
            foreach (var system in systems)
                system.RunCycle(cycle, Journal, i =>
                {
                    raised.Add(i);
                    bool stops = _options.Stops(i.Kind);
                    Journal.Add((int)cycle, system.Name, "Interrupt:" + i.Kind.Id, i.Subject, -1, start, stops ? 1 : 0);
                    stop |= stops;
                });
            endOfCycle?.Invoke(cycle, raised.GetRange(firstOfCycle, raised.Count - firstOfCycle));
            Cycle++;
            played++;
        }
        Journal.Add((int)Cycle, Phase, "TurnEnded", -1, -1, start, played, stop ? 1 : 0);
        return new TurnReport(first, played, stop, raised);
    }
}
