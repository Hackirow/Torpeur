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

/// <summary>Missions de recherche et de combat (n° 371).</summary>
public enum Mission { Screen, Patrol, Scout, Engage, Defend }

public enum ContactLevel { None, Detected, Classified, Identified }
