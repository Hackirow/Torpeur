namespace SpaceOpera.Core.Definitions;

/// <summary>Quatre arcs de 90° plus le cœur (n° 291).</summary>
public enum Sector { Bow, Starboard, Stern, Port, Core }

public enum Mount { Chase, Flank, Retreat }

/// <summary>Référentiel des coques (n° 82).</summary>
public enum HullCategory { Patrol, Escort, Cruiser, Carrier, Battleship, Transport, Fighter, Bomber, Shuttle, Cargo, Liner, Station }

public enum WeaponFamily { Cannon, Ray, Launcher, Torpedo }

/// <summary>Rôle d'un parasite (n° 125, 295).</summary>
public enum ParasiteRole { Fighter, Bomber, Shuttle, Recon }

/// <summary>
/// Mission d'une sortie de parasites (n° 655) : chaque catégorie a les siennes (<see cref="ParasiteMissions"/>).
/// Protect : tenir un espace (le porteur, ou un point) et y intercepter salves et parasites ;
/// Superiority : balayer vers la piste visée et y détruire les parasites ennemis, jamais les vaisseaux ;
/// Strike : frapper un vaisseau ; Recon : s'approcher d'une piste ou d'un point pour la détecter.
/// </summary>
public enum ParasiteMission { Protect, Superiority, Strike, Recon }

public static class ParasiteMissions
{
    /// <summary>Missions permises par catégorie (n° 655). La navette n'en a pas en tranche 1 (abordage hors tranche).</summary>
    public static IReadOnlyList<ParasiteMission> For(ParasiteRole role) => role switch
    {
        ParasiteRole.Fighter => [ParasiteMission.Protect, ParasiteMission.Superiority],
        ParasiteRole.Bomber => [ParasiteMission.Strike],
        ParasiteRole.Recon => [ParasiteMission.Recon],
        _ => [],
    };
}

/// <summary>
/// Stocks embarqués (n° 36, 723) : munitions stables des canons, carburant, rations, kits de réparation (n° 1190), et ordonnance des lanceurs
/// (missiles, roquettes, torpilles), chère et volatile. Le nom « ordonnance » attend la confirmation de JB.
/// </summary>
public enum StockKind { Ammo, Fuel, Rations, Kits, Ordnance }

/// <summary>
/// Manœuvres tactiques (n° 11 ; la rupture est une manœuvre, pas une commande à part). Figures de référence (n° 1654) :
/// X = <see cref="XPass"/>, croisement en trois temps (n° 1618) ; X direct = <see cref="Pass"/>, croisement sans
/// freinage réservé au téméraire (on fonce, on se croise, on s'éloigne jusqu'à la portée la plus longue puis on revient) ;
/// V = <see cref="Parallel"/>, la poursuite sur route parallèle, à la distance choisie par l'escadre (n° 777) ;
/// T = <see cref="CrossT"/>, la barre en T : la ligne se place devant la proue ennemie, à sa distance de combat, et lui
/// présente le flanc (Tsushima) ; M = <see cref="Melee"/>, la mêlée : chaque escadre referme jusqu'au contact (n° 1655).
/// </summary>
public enum Maneuver { Close, HoldRange, Open, CrossT, Disengage, Pass, Parallel, XPass, Melee }

/// <summary>Missions de recherche et de combat (n° 371) ; la poursuite est un ordre et une mission (n° 642).</summary>
public enum Mission { Screen, Patrol, Scout, Engage, Defend, Pursue }

public enum ContactLevel { None, Detected, Classified, Identified }

/// <summary>Posture d'une escadre : distance à laquelle elle referme sur un contact (n° 371 ; valeurs Retenu CODE).</summary>
public enum Posture { Cautious, Balanced, Aggressive }

/// <summary>
/// Émission d'une formation (n° 752) : normale, réduite (propulseurs, générateur et déflecteurs dégradés) ou
/// silencieuse (coupés). Ordre distinct de la posture : une escadre peut être agressive et discrète.
/// </summary>
public enum Emission { Normal, Reduced, Silent }

/// <summary>Usages de l'énergie, dans l'ordre de priorité de la doctrine (phase 2).</summary>
public enum EnergyUse { Thrust, Weapons, Shields, Sensors, Jammers, Bays, DamageControl }
