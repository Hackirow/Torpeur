namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;

public readonly record struct SwarmId(int Value);

/// <summary>Salve de missiles ou essaim de parasites en vol.</summary>
public sealed class SwarmState
{
    public required SwarmId Id { get; init; }
    public required SideId Side { get; init; }
    public MissileDef? Missile { get; init; }
    public ParasiteDef? Parasite { get; init; }
    public IReadOnlyList<WeaponDef> Weapons { get; init; } = [];
    public bool IsMissile => Missile is not null;

    public int Count { get; set; }
    /// <summary>Points de résistance de l'unité de tête ; les autres sont intactes.</summary>
    public int LeadHitPoints { get; set; }
    public Vec2 Position { get; set; }
    public Vec2 Velocity { get; set; }
    public int RoundsLeft { get; set; }
    /// <summary>Vaisseau visé ; null pour des chasseurs en escorte, qui interceptent.</summary>
    public ShipId? Target { get; set; }
    public ShipId? Carrier { get; init; }
    public ShipId? GuidedBy { get; set; }
    public bool Returning { get; set; }
    /// <summary>Salves restantes de la sortie, par unité.</summary>
    public int ShotsLeft { get; set; }

    public int HitPointsEach => Missile?.HitPoints ?? Parasite!.HitPoints;
    public double Evasion => Parasite?.Evasion ?? 0;

    public SwarmState Clone() => (SwarmState)MemberwiseClone();

    /// <summary>Retire des points de résistance ; renvoie le nombre d'unités détruites.</summary>
    public int TakeHits(int damage)
    {
        int killed = 0;
        while (damage > 0 && Count > 0)
        {
            int used = Math.Min(damage, LeadHitPoints);
            LeadHitPoints -= used;
            damage -= used;
            if (LeadHitPoints == 0) { Count--; killed++; LeadHitPoints = HitPointsEach; }
        }
        return killed;
    }
}

/// <summary>Parasites d'un modèle à bord d'un porteur : prêts, ou en réarmement (rounds restants par unité).</summary>
public sealed class HangarEntry
{
    public required ParasiteDef Def { get; init; }
    /// <summary>Armes du parasite, résolues au chargement.</summary>
    public IReadOnlyList<WeaponDef> Weapons { get; init; } = [];
    public int Ready { get; set; }
    public List<int> Rearming { get; init; } = [];

    public HangarEntry Clone() => new() { Def = Def, Weapons = Weapons, Ready = Ready, Rearming = [.. Rearming] };
}
