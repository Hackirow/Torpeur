# 1. Vue d'ensemble

## En bref

Torpeur est un ensemble de bibliothèques qui calculent, et de petites applications qui les lancent. Le cœur ne connaît ni les fichiers, ni l'écran, ni l'IA. Une même partie peut donc être jouée par l'application centrale, un banc d'essai ou un test, avec le même résultat.

## Contexte

```mermaid
flowchart LR
    player(["Joueuse"])
    dev(["Personne qui développe ou équilibre"])
    subgraph torpeur ["Torpeur"]
        apps["Applications<br/>Game, Bench, Runner, Ui"]
        lib["Bibliothèques<br/>Core, Data, Ai"]
    end
    json[("data/*.json<br/>définitions et situations")]
    save[("Sauvegarde JSON")]
    sqlite[("Résultats de duels<br/>SQLite")]

    player -->|"regarde une bataille"| apps
    dev -->|"lance des duels, des bancs, des tests"| apps
    apps --> lib
    apps -->|"lit"| json
    apps -->|"écrit"| save
    apps -->|"écrit"| sqlite
```

La joueuse n'a pas encore d'interface stratégique. [`SpaceOpera.Game`](../../src/SpaceOpera.Game/Program.cs) joue la boucle en console, et [`SpaceOpera.Ui`](../../src/SpaceOpera.Ui/Program.cs) montre le rejeu d'une bataille et l'atelier des modules.

## Les projets

Diagramme de paquets : une flèche se lit « dépend de ».

```mermaid
flowchart TD
    subgraph exe ["Applications"]
        Game["SpaceOpera.Game<br/>boucle complète"]
        Bench["SpaceOpera.Bench<br/>une scène seule"]
        Runner["SpaceOpera.Runner<br/>duels et tournois"]
        Ui["SpaceOpera.Ui<br/>Avalonia"]
    end
    Tests["SpaceOpera.Tests<br/>xUnit"]
    Ai["SpaceOpera.Ai<br/>Synthétiques, montage des batailles"]
    Data["SpaceOpera.Data<br/>JSON, validation, catalogue"]
    Core["SpaceOpera.Core<br/>règles, état, journal, aléa"]

    Tests --> Runner & Bench
    Game --> Ai
    Bench --> Ai
    Runner --> Ai
    Ui --> Ai
    Ai --> Data
    Data --> Core
```

Pour rester lisible, le diagramme omet les flèches qui sautent un étage : les applications et les tests référencent aussi `Data` et `Core`, et `Ai` référence aussi `Core`. L'essentiel est qu'aucune flèche ne remonte.

| Projet | Rôle | Bibliothèque externe |
|---|---|---|
| [`Core`](../../src/SpaceOpera.Core) | État de partie, règles, moteurs, contrats, journal, aléa | aucune |
| [`Data`](../../src/SpaceOpera.Data) | Lecture des JSON, validation, compilation des modules | aucune |
| [`Ai`](../../src/SpaceOpera.Ai) | IA de combat, Synthétiques sur la carte, et branchement du moteur naval | aucune |
| [`Game`](../../src/SpaceOpera.Game) | Application centrale : toute la boucle, en console | aucune |
| [`Bench`](../../src/SpaceOpera.Bench) | Banc d'essai : une scène ou quelques systèmes, seuls | aucune |
| [`Runner`](../../src/SpaceOpera.Runner) | Console d'équilibrage : duels, tournois, export | Microsoft.Data.Sqlite |
| [`Ui`](../../src/SpaceOpera.Ui) | Écrans : rejeu de bataille, atelier des modules | Avalonia |
| [`Tests`](../../tests/SpaceOpera.Tests) | Tests de règles, de contrats, de frontières et de boucle | xUnit |

La plateforme est .NET 10. Les réglages communs sont dans [`Directory.Build.props`](../../Directory.Build.props) : types nullables actifs, et tout avertissement est une erreur.

## L'intérieur de Core

`Core` est un seul projet, découpé en espaces de noms. Chaque domaine y reste tant qu'il bouge, et devient un projet quand il est stable (n° 1793, 240). Le diagramme regroupe les espaces par rôle.

```mermaid
flowchart TD
    subgraph assembly ["Assemblage"]
        Scenes["Scenes<br/>orchestrateur, scènes, boucle"]
    end
    subgraph systems ["Systèmes de cycle"]
        Dom["Movement, Economy, Colonisation,<br/>Diplomacy, Reports"]
        Fleet["Fleet<br/>vaisseau durable, entraînement"]
        Gen["Generation<br/>étoiles et éléments"]
    end
    subgraph engines ["Moteurs"]
        Strategy["Strategy<br/>horloge"]
        Battle["Battle, Plans<br/>combat naval"]
        Ground["Ground<br/>combat au sol"]
    end
    State["State<br/>état de partie"]
    subgraph base ["Socle"]
        Base["Definitions, Geometry, Journal,<br/>Random, Moves"]
    end

    Scenes --> Dom & Fleet & Battle & Strategy
    Dom --> State & Strategy
    Dom -->|"Economy seulement"| Gen
    Gen --> State
    State <--> Fleet
    Fleet --> Battle & Strategy
    Strategy --> Base
    Battle <--> Base
    Ground --> Base
```

Trois espaces ne figurent pas dans le diagramme, parce que la boucle ne s'en sert pas : `Design` (conception des modules, page 7), `Statistics` (taux de victoire des duels) et `Movement.RoutePlanner`, que l'économie emprunte pour la durée d'un trajet commercial.

### Ce que le test de frontières garantit

[`ArchitectureTests`](../../tests/SpaceOpera.Tests/ArchitectureTests.cs) lit les sources et refuse ces références (n° 1793) :

| De | Vers, interdit |
|---|---|
| `Battle`, `Ground`, `Strategy` | un autre moteur, `State`, `Scenes`, `Fleet` |
| `State` | `Battle`, `Ground`, `Strategy`, `Scenes` |

### Ce qu'il ne garantit pas

Ces points ne sont pas des bogues. Ils comptent le jour où un espace devient un projet, car deux projets .NET ne peuvent pas se référencer l'un l'autre.

- **Des dépendances vont dans les deux sens.** `State` et `Fleet` se connaissent (`World.Ships`, `CrewTraining.For`). `Battle` et `Journal` aussi, parce que [`Disclosure`](../../src/SpaceOpera.Core/Journal/Disclosure.cs) lit l'état de bataille. Il en va de même de `Battle` et `Plans`, `Battle` et `Definitions`, `Geometry` et `Definitions`.
- **`State` dépend de `Battle` par ricochet.** [`Ship`](../../src/SpaceOpera.Core/Fleet/Ship.cs) reçoit un `ShipState` dans sa méthode `Keep`. Le test ne regarde que les références directes.
- **Le test cherche le texte `Core.Battle`.** Une référence relative, comme `State.World` dans [`CrewTraining`](../../src/SpaceOpera.Core/Fleet/CrewTraining.cs), lui échappe. Aucune référence interdite ne se cache ainsi aujourd'hui.

## Le trajet d'une partie

```mermaid
sequenceDiagram
    actor U as Utilisatrice
    participant G as Game
    participant D as Data
    participant C as Core
    U->>G: --situation tranche2 --shifts 4 --order force-a:b1
    G->>D: SituationLoader.Load
    D-->>G: World, validé
    G->>D: CatalogLoader, BuildingLoader, SceneRoutesLoader
    D-->>G: définitions, validées
    G->>C: StrategicLoop.Create
    G->>C: SystemGenerator.Fill (étoiles absentes)
    G->>C: StrategicLoop.OrderMove
    loop jusqu'à la durée demandée
        G->>C: Orchestrator.Advance
        C-->>G: TurnReport, avec ses interruptions
    end
    G->>D: SituationLoader.Save
    G-->>U: bilan et sauvegarde
```

## Écarts avec la cible

La page [Architecture et modèle de données](https://claude.ai/artifact/A5FnV2kGXibx2NSytKB8p6#9689c76a-a348) du wiki décrit la cible. Au 25 décembre 2026, le dépôt s'en écarte sur deux points :

- `Ui` doit devenir une bibliothèque d'écrans (n° 1792). C'est encore une application, que ni `Game` ni `Bench` ne référencent.
- `Bench` ouvre les scènes navale et stratégique. L'atelier s'ouvre encore par `SpaceOpera.Ui --atelier`, et le sol attend la tranche 3.
