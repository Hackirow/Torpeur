namespace SpaceOpera.Core.Strategy;

/// <summary>
/// Options du joueur (n° 1550) : chaque type d'interruption est désactivable. Un type désactivé est quand même
/// journalisé, mais n'arrête plus le pas de décision. Par défaut, tout interrompt.
/// </summary>
public sealed class InterruptOptions
{
    private readonly HashSet<string> _disabled = new(StringComparer.Ordinal);

    public bool Stops(InterruptKind kind) => !_disabled.Contains(kind.Id);

    public InterruptOptions Disable(InterruptKind kind) { _disabled.Add(kind.Id); return this; }

    public InterruptOptions Enable(InterruptKind kind) { _disabled.Remove(kind.Id); return this; }
}
