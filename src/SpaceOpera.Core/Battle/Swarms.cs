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
    /// <summary>
    /// Rang d'une sortie de parasites (n° 702, 710) : fixé au lancement par l'effectif initial, il ne baisse pas avec les
    /// pertes (JB, Q45). Null pour une salve de missiles.
    /// </summary>
    public NavalEchelon? Echelon { get; init; }
    /// <summary>Points de résistance de l'unité de tête ; les autres sont intactes.</summary>
    public int LeadHitPoints { get; set; }
    /// <summary>Hexagone du pion : salves et escadrilles sont des pions à part, hors du stack des vaisseaux (n° 1368).</summary>
    public Hex Hex { get; set; }
    /// <summary>Déplacement du dernier impulse, en hexagones.</summary>
    public Hex Speed { get; set; }
    /// <summary>Hexagone d'où le pion est arrivé : il donne la face d'arrivée d'une frappe.</summary>
    public Hex CameFrom { get; set; }
    /// <summary>Vues du plan, transitoires, pour l'IA et l'IHM.</summary>
    public Vec2 Position => Hex.ToPlane();
    public Vec2 Velocity => Speed.ToPlane();
    /// <summary>Hexagones parcourus par impulse (au moins 1).</summary>
    public int Pace => Math.Max(1, (int)Math.Round(Missile?.Speed ?? Parasite!.Speed, MidpointRounding.AwayFromZero));
    public int ImpulsesLeft { get; set; }
    /// <summary>Vaisseau visé par une frappe ; null pour les autres missions.</summary>
    public ShipId? Target { get; set; }
    /// <summary>Mission de la sortie (n° 655) ; sans objet pour une salve de missiles.</summary>
    public ParasiteMission Mission { get; init; }
    /// <summary>Piste suivie par la supériorité ou la reconnaissance : position lue dans la table de contacts du camp.</summary>
    public int? TrackId { get; init; }
    /// <summary>Point à tenir (protection) ou à éclairer (reconnaissance).</summary>
    public Hex? Area { get; init; }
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

/// <summary>Parasites d'un modèle à bord d'un porteur : prêts, ou en réarmement (impulses restants par unité).</summary>
public sealed class HangarEntry
{
    public required ParasiteDef Def { get; init; }
    /// <summary>Armes du parasite, résolues au chargement.</summary>
    public IReadOnlyList<WeaponDef> Weapons { get; init; } = [];
    public int Ready { get; set; }
    public List<int> Rearming { get; init; } = [];

    public HangarEntry Clone() => new() { Def = Def, Weapons = Weapons, Ready = Ready, Rearming = [.. Rearming] };
}
