namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;

/// <summary>
/// IA d'un camp (n° 11). Elle n'émet que des commandes et ne lit que la vue de son camp :
/// ses vaisseaux, ses escadres et sa table de contacts, jamais l'état vrai (n° 370).
/// </summary>
public interface IBattleAi
{
    SideId Side { get; }
    IReadOnlyList<ICommand> Decide(SideView view);

    /// <summary>Raccourci : construit la vue du camp, puis décide.</summary>
    IReadOnlyList<ICommand> Decide(BattleState state) => Decide(SideView.Of(state, Side));
}

/// <summary>IA de test : tous ses vaisseaux poussent plein gaz vers un cap fixe.</summary>
public sealed class FixedHeadingAi(SideId side, double heading) : IBattleAi
{
    public SideId Side => side;

    public IReadOnlyList<ICommand> Decide(SideView view) =>
        view.OwnShips.Select(s => (ICommand)new SetThrust(s.Id, 1.0, heading)).ToList();
}
