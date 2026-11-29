namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

public readonly record struct ShipId(int Value);
public readonly record struct SideId(int Value);
public readonly record struct SquadronId(int Value);

public enum ShipStatus { Active, Wreck, Destroyed, Escaped }

/// <summary>
/// État d'un vaisseau en bataille. Classe mutable : <see cref="BattleRules.Step"/> la modifie en place.
/// Les phases de dégâts, d'énergie et de détection viendront compléter ce squelette.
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
    public double Thrust { get; init; }
    public ShipStatus Status { get; set; } = ShipStatus.Active;

    public ShipState Clone() => (ShipState)MemberwiseClone();
}

public sealed class BattleState
{
    public required ulong Seed { get; init; }
    public int Round { get; set; }
    public required List<ShipState> Ships { get; init; }
    public int MaxRounds { get; init; } = 60;

    /// <summary>Copie profonde, pour les tests et les balayages.</summary>
    public BattleState Clone() => new()
    {
        Seed = Seed,
        Round = Round,
        MaxRounds = MaxRounds,
        Ships = Ships.Select(s => s.Clone()).ToList(),
    };
}
