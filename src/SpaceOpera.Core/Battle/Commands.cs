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

/// <summary>Désigne la piste que les armes du vaisseau visent en priorité.</summary>
public sealed record FireAt(ShipId Target, int TrackId) : ICommand
{
    public ShipId? Ship => Target;
}

/// <summary>Choisit le flanc dont les armes sont servies en énergie (bâbord ou tribord).</summary>
public sealed record EngageFlank(ShipId Target, Definitions.Sector Flank) : ICommand
{
    public ShipId? Ship => Target;
}

/// <summary>Lance des parasites prêts d'un modèle vers une piste, ou en escorte si TrackId est null.</summary>
public sealed record LaunchParasites(ShipId Target, string ParasiteId, int Count, int? TrackId) : ICommand
{
    public ShipId? Ship => Target;
}
