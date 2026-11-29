namespace SpaceOpera.Core.Battle;

/// <summary>Commande émise par l'IA comme par un joueur : mêmes règles pour tous.</summary>
public interface ICommand
{
    ShipId? Ship { get; }
}

/// <summary>Poussée demandée, en fraction de la poussée maximale, et cap visé.</summary>
public sealed record SetThrust(ShipId Target, double Throttle, double Heading) : ICommand
{
    public ShipId? Ship => Target;
}

public sealed record FlipFlank(ShipId Target) : ICommand
{
    public ShipId? Ship => Target;
}
