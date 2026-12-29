# 3. État de partie

## En bref

[`World`](../../src/SpaceOpera.Core/State/World.cs) contient tout ce qu'une partie en cours doit retenir (n° 1790). Une situation de départ et une sauvegarde ont le même format (n° 1789) : charger une partie neuve ou reprendre une ancienne est la même opération.

## La carte et la politique

```mermaid
classDiagram
    class World {
        +string Id
        +ulong Seed
        +long Cycle
    }
    class Constellation {
        +string Id
        +string Name
    }
    class StarSystem {
        +string Id
        +Hex Hex
        +string? Owner
        +StarKind? Star
        +IsWild bool
    }
    class Body {
        +string Id
        +BodyKind Kind
        +int Rank
        +BodyType Type
        +int Size
        +int Richness
        +int Gravity
    }
    class Tunnel {
        +string Id
        +TunnelMouth A
        +TunnelMouth B
        +int Line
        +JumpCycles int
    }
    class Nation {
        +string Id
        +NationKind Kind
        +string Capital
        +long Money
        +long Revenue
        +int ExportShare
        +int ImportShare
        +bool Exercises
        +NationTemper? Temper
        +NationTemper? Judgement
        +NationMemory? Memory
    }
    class Region {
        +string Nation
        +string Constellation
        +string Capital
    }
    class League {
        +string Id
        +Members
        +long Treasury
    }
    class Relation {
        +string A
        +string B
        +Treaties
        +bool War
    }
    class MemoryAct {
        +string Kind
        +long Cycle
        +int Value
    }

    World *-- "1..*" Constellation
    World *-- "1..*" StarSystem
    World *-- "0..*" Tunnel
    World *-- "1..*" Nation
    World *-- "0..*" Region
    World *-- "0..*" League
    World *-- "0..*" Relation
    StarSystem *-- "0..*" Body
    Relation *-- "0..*" MemoryAct
    StarSystem ..> Constellation : Constellation
    StarSystem ..> Nation : Owner
    League ..> Nation : Members
    Relation ..> Nation : A, B
```

## Les forces, l'économie et les rapports

```mermaid
classDiagram
    class World
    class Force {
        +string Id
        +string Nation
        +string? Location
        +List~Leg~ Route
        +int CyclesLeft
        +int ColonyShips
        +ColonyCargo? ColonyCargo
        +Engagement Engagement
        +PlannedMove? Planned
        +IsUnderway bool
    }
    class Ship {
        +int Id
        +string Design
        +int Mark
        +int[] CellsLost
        +int[] Stocks
        +ShipFate Fate
    }
    class Crew {
        +int Size
        +int Complement
        +int Experience
        +int Cohesion
        +int TrainingCap
    }
    class CareerEntry {
        +long Cycle
        +string Event
        +int Value
    }
    class Colony {
        +string System
        +string Nation
        +int CyclesLeft
        +bool Suspended
        +int SuspendedCycles
    }
    class Planet {
        +string Id
        +string System
        +string? Body
        +long Inhabitants
        +long Services
        +Stocks
        +Prices
        +Offer
        +Demand
    }
    class Building {
        +string Id
        +string Kind
        +int Teams
        +int Modifier
        +int LastSupply
    }
    class Shipment {
        +string Resource
        +long Quantity
        +string From
        +string To
        +long Arrival
    }
    class Report {
        +string Nation
        +ReportDomain Domain
        +string Source
        +long Facts
        +long? Written
        +long? Received
        +Lines
    }

    World *-- "0..*" Force
    World *-- "0..*" Ship
    World *-- "0..*" Colony
    World *-- "0..*" Planet
    World *-- "0..*" Shipment
    World *-- "0..*" Report
    Planet *-- "0..*" Building
    Ship *-- "1" Crew
    Ship *-- "0..*" CareerEntry
    Force ..> Ship : Ships, par identifiant
    Shipment ..> Planet : From, To
```

`World` possède les vaisseaux, et la force ne garde que leurs identifiants. Un vaisseau survit donc au changement de force, et son histoire le suit (n° 1815). `Crew.Size` est l'effectif actuel, `Crew.Complement` l'effectif normal que le port rétablit. `TrainingCap` est un résultat du dernier passage à quai, gardé pour être montré.

## Quatre conventions

- **Renvoyer par identifiant, jamais par référence.** `Force.Nation` vaut `"nation-a"`. Le JSON reste plat et lisible, et une copie de l'état ne traîne pas de liens cachés. En échange, chaque recherche parcourt une liste, ce qui suffit à la taille actuelle : 18 systèmes et 6 vaisseaux.
- **L'ordre du fichier est l'ordre de calcul.** Les règles parcourent les listes dans l'ordre de la situation. Changer cet ordre peut donc changer une partie.
- **Les dictionnaires de l'état sont triés** (`SortedDictionary` avec `StringComparer.Ordinal`), pour que leur parcours soit fixe.
- **Ce qui se calcule ne se stocke pas.** Le score d'une relation se recalcule depuis les positions des deux nations et leur mémoire commune.

Le journal, lui, désigne les objets par leur rang dans leur liste. Un rang n'est stable que tant que la liste ne perd rien : quand une force disparaît après une bataille, les forces suivantes changent de rang. Les vaisseaux n'ont pas ce défaut, car ils ont un identifiant numérique.

## Deux vaisseaux pour un

| | [`Ship`](../../src/SpaceOpera.Core/Fleet/Ship.cs) | `ShipState` ([`BattleState.cs`](../../src/SpaceOpera.Core/Battle/BattleState.cs)) |
|---|---|---|
| Durée de vie | toute la partie | une bataille |
| Contenu | avaries, stocks, équipage, carrière | position, vitesse, énergie, boucliers, composants |
| Sauvegardé | oui | non |

```mermaid
stateDiagram-v2
    [*] --> InService
    InService --> InService : bataille, le vaisseau survit ou s'échappe
    InService --> Wreck : bataille, plus aucun réacteur
    InService --> Destroyed : bataille, plus aucune case au cœur
    Wreck --> [*]
    Destroyed --> [*]
```

Un vaisseau perdu quitte sa force mais reste dans `World.Ships`, avec sa carrière. Aucune règle codée ne relève encore une épave.

## Lire et écrire

[`SituationLoader`](../../src/SpaceOpera.Data/SituationLoader.cs) lit et écrit, et [`SituationValidator`](../../src/SpaceOpera.Data/SituationValidator.cs) contrôle : identifiants uniques, renvois connus, un seul objet par hexagone, galaxie connexe par les tunnels, capitales tenues par leur nation. La situation de référence est [`tranche2.json`](../../data/situations/tranche2.json) ; [`tranche2-synthetics.json`](../../data/situations/tranche2-synthetics.json) sert aux parties jouées par les Synthétiques (n° 1932). Sa carte est un miroir : A et B sont à la même distance de chaque système sauvage (n° 1957).
