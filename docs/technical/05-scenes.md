# 5. Scènes et orchestrateur

## En bref

Une scène est un moteur chargé avec un contexte : des données entrent, des résultats sortent (n° 1789). L'orchestrateur est le seul à parler à tout le monde (n° 1798). Il décide quand une scène se joue, lui prépare son entrée et applique sa sortie.

## Les pièces

```mermaid
classDiagram
    class Orchestrator {
        +World World
        +StrategicClock Clock
        +BattleJournal Journal
        +Advance(step) TurnReport
    }
    class SceneRoutes {
        +Routes
        +SceneFor(kind) string?
    }
    class IScene {
        <<interface>>
        +string Name
        +Prepare(snapshot, call) SceneInput
        +Play(input, journal) SceneOutput
        +Apply(world, output, journal)
    }
    class SceneCall {
        +string Scene
        +InterruptKind Cause
        +long Cycle
        +string? Place
        +Subjects
    }
    class SceneInput {
        <<abstract>>
    }
    class SceneOutput {
        <<abstract>>
        +Touches
    }
    class NavalScene
    class INavalEngine {
        <<interface>>
        +Fight(request) BattleResult
    }
    class NavalEngine {
        SpaceOpera.Ai
    }
    class BattleRequest
    class BattleResult

    Orchestrator o-- SceneRoutes
    Orchestrator o-- "0..*" IScene
    Orchestrator ..> SceneCall : crée
    SceneInput *-- SceneCall
    SceneOutput *-- SceneCall
    IScene <|.. NavalScene
    SceneInput <|-- BattleRequest
    SceneOutput <|-- BattleResult
    NavalScene o-- INavalEngine
    INavalEngine <|.. NavalEngine
```

`Core` définit l'interface `INavalEngine` et [`Ai`](../../src/SpaceOpera.Ai/NavalEngine.cs) la réalise. Le cœur peut ainsi livrer une bataille sans connaître ni le catalogue ni l'IA. C'est l'inversion de dépendance, au centre de l'architecture hexagonale.

## Trois temps

| Temps | Accès à l'état de partie | Ce que fait la scène navale |
|---|---|---|
| `Prepare` | lecture | copie les forces présentes, fixe les postures, les règles d'engagement et le défenseur, tire la graine de la bataille |
| `Play` | aucun | appelle le moteur naval ; sans paire ennemie ni feu libre sur un neutre, ne fait rien |
| `Apply` | écriture | reporte avaries, stocks, expérience, pertes et incidents |

Cette coupe a trois effets : `Play` se teste sur une entrée écrite à la main, deux scènes du même cycle lisent le même instantané, et l'instant où l'état change est unique.

## De l'interruption au résultat

```mermaid
sequenceDiagram
    participant H as StrategicClock
    participant O as Orchestrator
    participant W as World
    participant N as NavalScene
    participant E as INavalEngine
    participant J as Journal
    H->>O: fin du cycle 25, contacts en b1
    O->>O: SceneRoutes : contact appelle naval
    O->>O: réunit les contacts d'un même lieu
    O->>N: Prepare(World, SceneCall)
    N->>W: lit forces, relations, système
    N-->>O: BattleRequest (copies)
    O->>J: SceneCalled:naval
    O->>N: Play(BattleRequest)
    alt deux nations ennemies, ou feu libre sur un neutre
        N->>E: Fight(BattleRequest)
        E-->>N: BattleResult
        N->>J: BattleFought, SideResult, PairLosses
    else personne à combattre
        N->>J: NoBattle
    end
    N-->>O: BattleResult
    O->>N: Apply(World, BattleResult)
    N->>W: avaries, stocks, expérience, pertes
    O->>J: SceneApplied:naval
```

La table est un fichier, [`scenes.json`](../../data/scenes.json) :

```json
{ "routes": [ { "interrupt": "contact", "scene": "naval" } ] }
```

Un type d'interruption absent de la table n'appelle aucune scène.

## Plusieurs scènes au même cycle

Deux batailles d'un même cycle ont lieu « en même temps ». Le code les joue l'une après l'autre, mais aucune ne doit voir le résultat de l'autre (n° 1807).

```mermaid
flowchart TD
    a["Interruptions du cycle"] --> b["Garder celles que la table connaît"]
    b --> c["Fusionner celles du même lieu<br/>et de la même scène"]
    c --> d["Ordonner par lieu, puis scène, puis objet"]
    d --> e["Prepare pour toutes les scènes<br/>l'état ne change pas : même instantané"]
    e --> f["Play pour chacune"]
    f --> g{"Deux sorties touchent<br/>un même objet ?"}
    g -->|non| h["Appliquer dans l'ordre des lieux"]
    g -->|oui| i["Tirer l'ordre au sein du groupe<br/>Rng, usage SceneOrder, noté au journal"]
    i --> h2["Appliquer dans l'ordre tiré"]
```

Chaque sortie déclare ce qu'elle touche dans `Touches`, par exemple `ship:12` ou `system:b1`. L'orchestrateur relie de proche en proche les sorties qui partagent un objet, puis mélange chaque groupe. Le tirage vient de la graine : l'ordre est aléatoire pour la joueuse et reproductible pour le test.

**À surveiller.** Une scène qui oublie un objet dans `Touches` s'applique sans tirage, et rien ne le signale. La scène navale, par exemple, peut aussi modifier une relation diplomatique après un incident, mais ne la déclare pas. Deux batailles du même cycle qui touchent la même relation s'appliquent donc dans l'ordre des lieux.

## Qui affronte qui

```mermaid
flowchart TD
    q["Deux nations présentes"] --> war{"En guerre ?"}
    war -->|oui| enemy["Ennemies"]
    war -->|non| ally{"Alliance, alliance défensive<br/>ou même ligue ?"}
    ally -->|oui| friend["Alliées"]
    ally -->|non| neutral["Neutres"]
    neutral --> free{"Une force en feu libre ?"}
    free -->|non| peace["Pas de bataille"]
    free -->|oui| owned{"Système tenu par une nation,<br/>ou traité de non-agression ?"}
    owned -->|oui| peace
    owned -->|non| incident["Incident : bataille<br/>sans guerre déclarée"]
```

Il y a bataille dès qu'une paire est ennemie (n° 1826, 1833), ou dès qu'une force en feu libre a un neutre devant elle (n° 1930). Chaque force porte sa règle, `Force.Engagement` : jamais, en riposte (par défaut) ou feu libre. `NavalScene.RuleOf` la ramène à la riposte dans une province ou sous un traité de non-agression : on se bat pour un système sauvage ou une colonie en cours, jamais pour une province. Un ordre de feu libre donné sur place lève un contact au cycle suivant ; ensuite, il faut une nouvelle arrivée ou un nouvel ordre pour reprendre le combat.

Une seule bataille réunit toutes les forces du système. Le moteur naval tient la règle par camp : la plus libre de celles de ses forces l'emporte. Le défenseur est la nation qui tient le système si une de ses forces est là, sinon la première nation déjà sur place, sinon personne (n° 1828).

## Essayer

```sh
# La scène seule
dotnet run --project src/SpaceOpera.Bench -- naval --place b1 --move force-a:b1 --war nation-a:nation-b
# Un incident sans guerre, dans un système sauvage
dotnet run --project src/SpaceOpera.Bench -- naval --place c6 --move force-a:c6 --move force-b:c6 --engage force-a:free
# La première, appelée par la boucle
dotnet run --project src/SpaceOpera.Game -- --shifts 4 --war nation-a:nation-b --order force-a:b1
```

Les deux batailles diffèrent, et c'est normal. La graine d'une bataille dépend du cycle et du lieu, et dans la boucle les équipages se sont entraînés pendant le trajet.

## Choix provisoires, Retenus (CODE)

Faute de règle, la scène navale suppose que toutes les forces d'un système partagent une case du plateau, que la bataille tient dans le cycle, et qu'une force qui rompt le combat reste dans le système.
