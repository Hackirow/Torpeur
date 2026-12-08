namespace SpaceOpera.Core.Definitions;

/// <summary>Quatre arcs de 90° plus le cœur (n° 291).</summary>
public enum Sector { Bow, Starboard, Stern, Port, Core }

public enum Mount { Chase, Flank, Retreat }

/// <summary>Référentiel des coques (n° 82).</summary>
public enum HullCategory { Patrol, Escort, Cruiser, Carrier, Battleship, Transport, Fighter, Bomber, Shuttle, Cargo, Liner, Station }

public enum WeaponFamily { Cannon, Ray, Launcher, Torpedo }

/// <summary>Rôle d'un parasite (n° 125, 295).</summary>
public enum ParasiteRole { Fighter, Bomber, Shuttle }

public enum StockKind { Ammo, Fuel, Rations, Parts }

/// <summary>Cinq manœuvres tactiques (n° 11). La rupture est une manœuvre, pas une commande à part.</summary>
public enum Maneuver { Close, HoldRange, Open, CrossT, Disengage }

/// <summary>Missions de recherche et de combat (n° 371) ; la poursuite est un ordre et une mission (n° 642).</summary>
public enum Mission { Screen, Patrol, Scout, Engage, Defend, Pursue }

public enum ContactLevel { None, Detected, Classified, Identified }

/// <summary>Posture d'une escadre : distance à laquelle elle referme sur un contact (n° 371 ; valeurs Retenu CODE).</summary>
public enum Posture { Cautious, Balanced, Aggressive }

/// <summary>Usages de l'énergie, dans l'ordre de priorité de la doctrine (phase 2).</summary>
public enum EnergyUse { Thrust, Weapons, Shields, Sensors, Jammers, FireControl, Bays, DamageControl }
