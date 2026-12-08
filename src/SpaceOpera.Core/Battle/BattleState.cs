namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

public readonly record struct ShipId(int Value);
public readonly record struct SideId(int Value);
public readonly record struct SquadronId(int Value);

public enum ShipStatus { Active, Wreck, Destroyed, Escaped }

/// <summary>
/// État d'un vaisseau en bataille. Classe mutable : <see cref="BattleRules.Step"/> la modifie en place.
/// </summary>
public sealed class ShipState
{
    public required ShipId Id { get; init; }
    public required SideId Side { get; init; }
    public required SquadronId Squadron { get; init; }
    public required ShipDesign Design { get; init; }

    public Vec2 Position { get; set; }
    public Vec2 Velocity { get; set; }
    /// <summary>Cap en radians, 0 = proue vers +X.</summary>
    public double Heading { get; set; }
    /// <summary>Inversion bâbord et tribord (n° 81).</summary>
    public bool Rolled { get; set; }
    public bool FlippedThisRound { get; set; }

    public double Mass { get; init; }
    /// <summary>Poussée disponible ce round. Recalculée par la phase d'énergie quand le vaisseau a des modules.</summary>
    public double Thrust { get; set; }
    public ShipStatus Status { get; set; } = ShipStatus.Active;

    /// <summary>Modules instanciés. Vide pour un vaisseau de test réduit à sa masse et sa poussée.</summary>
    public ModuleState[] Modules { get; init; } = [];
    /// <summary>Flanc dont les armes sont servies en énergie (Retenu CODE : bâbord par défaut).</summary>
    public Sector EngagedFlank { get; set; } = Sector.Port;
    /// <summary>Énergie produite et dépensée ce round (phase 2) ; la dépense nourrit la détection adverse.</summary>
    public int EnergyProduced { get; set; }
    public int EnergySpent { get; set; }

    public ShipState Clone()
    {
        return new ShipState
        {
            Id = Id, Side = Side, Squadron = Squadron, Design = Design,
            Position = Position, Velocity = Velocity, Heading = Heading, Rolled = Rolled,
            FlippedThisRound = FlippedThisRound, Mass = Mass, Thrust = Thrust, Status = Status,
            Modules = [.. Modules.Select(m => m.Clone())], EngagedFlank = EngagedFlank,
            EnergyProduced = EnergyProduced, EnergySpent = EnergySpent,
        };
    }
}

public sealed class BattleState
{
    public required ulong Seed { get; init; }
    public int Round { get; set; }
    public required List<ShipState> Ships { get; init; }
    public int MaxRounds { get; init; } = 60;
    /// <summary>Table de contacts de chaque camp (n° 370) : les IA ne lisent qu'elle.</summary>
    public Dictionary<SideId, ContactTable> Contacts { get; init; } = [];

    public ContactTable ContactsOf(SideId side)
    {
        if (!Contacts.TryGetValue(side, out var table)) Contacts[side] = table = new ContactTable();
        return table;
    }

    /// <summary>Copie profonde, pour les tests et les balayages.</summary>
    public BattleState Clone() => new()
    {
        Seed = Seed,
        Round = Round,
        MaxRounds = MaxRounds,
        Ships = Ships.Select(s => s.Clone()).ToList(),
        Contacts = Contacts.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
    };
}
