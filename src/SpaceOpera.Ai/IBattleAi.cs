namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;

/// <summary>
/// IA d'un camp. Trois couches à venir : mission, escadre, vaisseau (n° 11).
/// Elle n'émet que des commandes. Elle lira la table de contacts de son camp, jamais l'état vrai (n° 370) :
/// en attendant la détection, ce squelette lui passe l'état, ce qui sera retiré.
/// </summary>
public interface IBattleAi
{
    SideId Side { get; }
    IReadOnlyList<ICommand> Decide(BattleState state);
}

/// <summary>IA de test : tous ses vaisseaux poussent plein gaz vers un cap fixe.</summary>
public sealed class FixedHeadingAi(SideId side, double heading) : IBattleAi
{
    public SideId Side => side;

    public IReadOnlyList<ICommand> Decide(BattleState state) =>
        state.Ships.Where(s => s.Side == side && s.Status == ShipStatus.Active)
            .OrderBy(s => s.Id.Value)
            .Select(s => (ICommand)new SetThrust(s.Id, 1.0, heading))
            .ToList();
}
