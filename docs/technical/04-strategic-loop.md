# 4. Boucle stratégique

## En bref

Le jeu calcule tout cycle par cycle, mais la joueuse ne décide qu'au bout d'un pas plus long (n° 1541). Sept systèmes jouent à chaque cycle, toujours dans le même ordre. Un événement important interrompt le pas.

## Les durées

| Durée | Vaut | En cycles | Sert à |
|---|---|---|---|
| Impulse | pas du combat naval | 1 / 2 000 | jouer une bataille |
| Step | 100 impulses | 1 / 20 | mesurer un point mort en bataille |
| Cycle | 20 steps | 1 | faire jouer les systèmes |
| Shift | 10 cycles | 10 | prix, échanges, rapports, caisse de la ligue |
| Phase | 4 shifts | 40 | effacement de la mémoire diplomatique |
| Époque | 10 phases | 400 | durée longue |

Ces valeurs sont dans [`UniversalClock`](../../src/SpaceOpera.Core/Definitions/UniversalClock.cs) (n° 1219 à 1222). [`TurnStep`](../../src/SpaceOpera.Core/Strategy/TurnStep.cs) donne les trois pas de décision : cycle, shift ou phase.

## Un pas de décision

```mermaid
sequenceDiagram
    participant A as Application
    participant O as Orchestrator
    participant H as StrategicClock
    participant S as ICycleSystem (les sept)
    participant J as BattleJournal
    A->>O: Advance(Shift)
    O->>H: Advance(Shift)
    H->>J: TurnStarted
    loop chaque cycle, tant que rien n'arrête
        loop chaque système, dans l'ordre
            H->>S: RunCycle(cycle, journal, raise)
            S->>J: événements du cycle
            opt fait important
                S-->>H: raise(Interrupt)
                H->>J: Interrupt:type
            end
        end
        H->>O: endOfCycle(cycle, interruptions)
        O->>O: joue les scènes appelées
    end
    H->>J: TurnEnded
    H-->>O: TurnReport
    O-->>A: TurnReport
```

Trois points à retenir :

- **Un cycle commencé se joue en entier.** L'interruption n'arrête le pas qu'à la fin du cycle, pour que tous les systèmes aient vu le même temps.
- **Une interruption désactivée reste au journal**, mais n'arrête plus le pas ([`InterruptOptions`](../../src/SpaceOpera.Core/Strategy/InterruptOptions.cs), n° 1550).
- **Les scènes jouent à la fin du cycle**, même quand l'interruption est désactivée. Voir la [page 5](05-scenes.md).

## Les sept systèmes

[`StrategicLoop.Systems`](../../src/SpaceOpera.Core/Scenes/StrategicLoop.cs) est le seul endroit qui fixe l'ordre (n° 1818).

```mermaid
flowchart TD
    m["1. MovementSystem<br/>chaque cycle : avance les forces"]
    p["2. ProductionSystem<br/>chaque cycle : énergie, puis édifices"]
    k["3. MarketSystem<br/>chaque cycle : livre et consomme<br/>fin de shift : prix et échanges"]
    c["4. ColonisationSystem<br/>chaque cycle : décompte, puis fondation"]
    d["5. DiplomacySystem<br/>fin de shift : caisse de la ligue<br/>fin de phase : mémoire"]
    t["6. CrewTraining<br/>chaque cycle : complète et entraîne<br/>les équipages à quai chez eux"]
    r["7. ReportSystem<br/>chaque cycle : lit le journal<br/>fin de shift : remet les rapports"]
    s["Scènes appelées par les interruptions"]
    m --> p --> k --> c --> d --> t --> r --> s
```

L'ordre n'est pas arbitraire, car chaque système lit ce que les précédents viennent d'écrire :

- la production passe avant le marché, qui fixe les prix sur l'offre et la demande du shift ;
- les services sont rendus et consommés dans le même cycle : ils n'ont ni stock, ni prix, ni fret (n° 1946) ;
- le marché passe avant la diplomatie, qui prélève la part de la ligue sur le revenu des ventes ;
- les déplacements passent avant la colonisation, qui regarde quelles forces sont présentes ;
- les rapports passent en dernier, car ils résument le travail des autres.

Une conséquence : les scènes jouent après les rapports, donc une bataille est rapportée au cycle suivant. Livrée au dernier cycle d'un shift, elle entre dans le rapport du shift suivant.

### Le contrat commun

```mermaid
classDiagram
    class ICycleSystem {
        <<interface>>
        +string Name
        +RunCycle(cycle, journal, raise)
    }
    class StrategicClock {
        +long Cycle
        +BattleJournal Journal
        +StartAt(cycle)
        +Advance(step) TurnReport
    }
    class Interrupt {
        +InterruptKind Kind
        +long Cycle
        +int Subject
        +string Detail
        +string? Place
    }
    class TurnReport {
        +long FirstCycle
        +int CyclesPlayed
        +bool Interrupted
        +Interrupts
    }
    StrategicClock o-- "7" ICycleSystem
    ICycleSystem ..> Interrupt : lève
    StrategicClock ..> TurnReport : rend
    TurnReport *-- "0..*" Interrupt
    ICycleSystem <|.. MovementSystem
    ICycleSystem <|.. ProductionSystem
    ICycleSystem <|.. MarketSystem
    ICycleSystem <|.. ColonisationSystem
    ICycleSystem <|.. DiplomacySystem
    ICycleSystem <|.. CrewTraining
    ICycleSystem <|.. ReportSystem
```

Un système ne connaît ni l'horloge ni ses voisins : il reçoit une fonction `raise` et communique par l'état de partie. Le banc d'essai peut donc en jouer un ou deux seuls.

## Une force sur la carte

```mermaid
stateDiagram-v2
    state "À quai (Location renseigné)" as docked
    state "Départ prévu (Planned renseigné)" as planned
    state "En route (Route non vide)" as underway
    state "Arrivée ce cycle" as arrived
    [*] --> docked
    docked --> underway : Order, trajet calculé par RoutePlanner
    docked --> planned : Order avec un cycle de départ
    planned --> underway : le cycle de départ est venu
    planned --> docked : CancelMove
    underway --> underway : étape terminée, il en reste
    underway --> arrived : dernière étape terminée
    arrived --> docked : interruption arrival
    arrived --> docked : et contact, si une autre nation est là
    docked --> docked : passe en feu libre, contact si une autre nation est là
    docked --> [*] : plus aucun vaisseau après une bataille
```

Une force en route ne peut être ni jointe ni redirigée (n° 179) : `Order` rend alors `false`. Un trajet entre constellations enchaîne une plongée vers l'embouchure, un saut par le tunnel, puis une plongée vers le système. Le départ prévu fait arriver plusieurs forces ensemble (n° 1928).

## Une colonie

```mermaid
stateDiagram-v2
    state "Installation (40 cycles)" as settling
    state "Suspendue" as suspended
    state "Province" as province
    state "Cité franche, nouvelle nation mineure" as free
    state "Abandonnée, système de nouveau sauvage" as lost
    [*] --> settling : une force consomme un vaisseau colonial dans un système sauvage
    settling --> suspended : une force étrangère est présente
    suspended --> settling : elle est partie
    suspended --> free : 20 cycles d'affilée et viable, interruption colony-independent
    suspended --> lost : 20 cycles d'affilée et non viable, interruption colony-lost
    settling --> province : décompte à zéro, interruption province-founded
    province --> [*]
    free --> [*]
    lost --> [*]
```

Si plusieurs forces peuvent fonder au même endroit au même cycle, un tirage écrit au journal en désigne une (`DrawPurpose.FoundingOrder`) : sinon, la première nation du fichier gagnerait toujours. La règle est celle des n° 1851, 1954 et 1958. Elle est codée dans [`ColonisationSystem`](../../src/SpaceOpera.Core/Colonisation/ColonisationSystem.cs).

Dès la fondation, le vaisseau colonial pose son chargement ([`ColonyCargo`](../../src/SpaceOpera.Core/State/ColonyCargo.cs)) : des colons, des réserves, quelques petits édifices et la base coloniale. La base donne de l'énergie, des services et un quai qui ouvre la colonie au marché. Une colonie est viable quand sa base a toute son énergie et que ses repas couvrent deux shifts ([`ColonyBase.IsViable`](../../src/SpaceOpera.Core/Colonisation/ColonyBase.cs)).

Une colonie abandonnée garde sa planète, déserte, dans `World.Planets` : le journal désigne les planètes par leur rang, qui ne doit pas changer.

## Le marché, à la fin d'un shift

```mermaid
flowchart TD
    start(["Dernier cycle du shift"]) --> price["Rapprocher chaque prix de celui que<br/>le stock de la planète appelle (n° 1967)"]
    price --> next{"Une ressource<br/>à traiter ?"}
    next -->|non| clear["Remettre offre et demande à zéro"] --> stop(["Fin"])
    next -->|oui| buyer{"Une acheteuse à servir,<br/>de la plus chère à la moins chère ?"}
    buyer -->|non| next
    buyer -->|oui| pair{"Une vendeuse moins chère qu'elle ?<br/>La moins chère d'abord,<br/>la plus proche à prix égal"}
    pair -->|non| buyer
    pair -->|oui| cap["Quantité : la plus petite limite entre<br/>excédent, manque, parts d'export et d'import,<br/>fret et trésor de l'acheteuse"]
    cap --> zero{"Quantité > 0 ?"}
    zero -->|"non : paire bloquée"| pair
    zero -->|oui| ship["Payer, puis créer un Shipment<br/>livré après la durée du trajet"]
    ship --> full{"Manque-t-il encore<br/>quelque chose ?"}
    full -->|oui| pair
    full -->|non| buyer
```

Le prix compare le stock de fin de shift à une réserve : trois shifts de demande pour les repas et le condensat, deux pour le reste, ou deux shifts de production si la planète ne consomme pas la ressource (n° 1985). Un stock au-dessus de la réserve fait baisser le prix, un stock en dessous le fait monter, de 10 au plus par shift. Un marché réagit donc en plusieurs shifts, pas d'un coup. Les durées sont dans [`market.json`](../../data/market.json).

Entre deux planètes d'une même nation, il n'y a ni paiement ni part d'export ou d'import. La part d'export vaut pour toutes les acheteuses étrangères ensemble, et la part d'import pour toutes les vendeuses étrangères. L'ordre de service est celui du n° 1956 : au moins cher, puis au plus court. Il est codé dans [`MarketSystem`](../../src/SpaceOpera.Core/Economy/MarketSystem.cs).

## L'entraînement à quai

Chaque cycle, dans chaque province où des forces de la nation sont à quai :

```mermaid
flowchart TD
    start(["Équipages à quai chez eux"]) --> fill["Compléter l'effectif : une recrue arrive<br/>à 0 point, la moyenne baisse"]
    fill --> next{"Un équipage à traiter,<br/>du plus avancé au moins avancé ?"}
    next -->|non| stop(["Fin"])
    next -->|oui| cap["Plafond : 10, plus 10 avec une place d'école,<br/>plus 5 avec exercices, plus 5 avec instructrices"]
    cap --> below{"Expérience sous<br/>le plafond ?"}
    below -->|non| next
    below -->|oui| gain["Prendre les appuis,<br/>puis gagner 2 points au plus"]
    gain --> next
```

Un appui rare va d'abord aux équipages les plus avancés, qui finissent plus vite et libèrent la place. Un équipage au plafond ne prend rien. Les règles sont les n° 1936 à 1941, codées dans [`CrewTraining`](../../src/SpaceOpera.Core/Fleet/CrewTraining.cs). Les exercices sont un choix de la nation (`Nation.Exercises`), payé en condensat.

## Quand un Synthétique décide

Une nation qui a un tempérament (`Nation.Temper`) est jouée par l'ordinateur (n° 1926). [`Synthetics`](../../src/SpaceOpera.Ai/Synthetics.cs) fait avancer la boucle et la fait décider au départ, à chaque fin de shift et à chaque interruption.

```mermaid
sequenceDiagram
    participant G as Game
    participant S as Synthetics
    participant O as Orchestrator
    participant V as NationView
    participant M as StrategicMind
    G->>S: Play(boucle, jusqu'au cycle)
    loop jusqu'au cycle demandé
        S->>O: Advance(Cycle)
        opt fin de shift ou interruption
            S->>V: Of(World, nation), pour toutes les nations
            V-->>S: ce que chaque nation peut savoir
            S->>M: Decide(vue), une nation après l'autre
            M-->>S: objectifs retenus et ordres
            S->>O: OrderMove, CancelMove, OrderEngagement
        end
        opt fin de shift
            S->>O: OrderShares, puis traités signés
        end
    end
```

Toutes les vues sont lues avant le premier ordre : aucune nation ne profite de décider après les autres. Et comme en bataille, `StrategicMind` ne reçoit que sa [`NationView`](../../src/SpaceOpera.Ai/NationView.cs), donc il ne peut pas tricher.

```mermaid
flowchart TD
    view["Vue de la nation"] --> list["Lister les objectifs :<br/>coloniser, défendre, contester, reconnaître"]
    list --> score["Noter chacun sur 100 :<br/>30 % valeur, 40 % chances,<br/>30 % délai et préférence,<br/>répartis selon le tempérament"]
    score --> mad{"Suicidaire ?"}
    mad -->|oui| drop["Écarté"]
    mad -->|non| keep["Garder les meilleurs, un à trois<br/>selon le tempérament ; un rival<br/>doit valoir 10 points de mieux"]
    keep --> serve{"Le meilleur d'abord :<br/>une réunion de forces suffit ?"}
    serve -->|oui| go["Ordres pour arriver ensemble"]
    serve -->|non| wait["L'objectif attend"]
```

Les règles sont les n° 1926 à 1928, 1955 et 2047. Le délai pèse 5 % pour la prudente, 15 % pour l'équilibrée et 25 % pour la téméraire ; la préférence prend le reste des 30 %. [`StrategicMind`](../../src/SpaceOpera.Ai/StrategicMind.cs) ne tire aucun nombre au hasard : même vue, même décision. Chaque choix nouveau s'écrit au journal avec ses deux rivaux et leurs notes. Ce que la nation retient d'une décision à l'autre, `NationMemory`, fait partie de la sauvegarde.

La chaotique n'a pas de valeurs à elle (n° 2046). À sa première décision de chaque phase de 40 cycles, `Synthetics` tire son humeur, à parts égales entre les trois autres tempéraments (`DrawPurpose.Mood`), et le journal note chaque changement (`MoodChanged`). Elle en prend alors toutes les valeurs, que `Nation.Judgement` donne à la décision. Le hasard choisit donc une conduite, jamais un résultat : dans une même humeur, elle décide exactement comme celle qu'elle imite.

Hors de ses forces, un Synthétique a deux leviers, réglés une fois par shift par [`Statecraft`](../../src/SpaceOpera.Ai/Statecraft.cs) (n° 1929) :

- **Ses parts d'échange.** Il lit le rapport de sa ministre de l'économie, comme la joueuse, et bouge chaque part de 10 points au plus. Une pénurie relève l'import et baisse l'export. Un trésor qui fond baisse l'import.
- **Ses traités.** Deux nations synthétiques signent un traité ouvert si aucune ne conteste un lieu à l'autre. Avant d'ouvrir le feu, une nation rompt sa non-agression, et la rupture pèse dans la relation.

## Essayer

```sh
dotnet run --project src/SpaceOpera.Game -- --shifts 6 --order force-a:c6
dotnet run --project src/SpaceOpera.Bench -- strategy --system production,market --cycles 20
dotnet run --project src/SpaceOpera.Game -- --situation tranche2-synthetics --shifts 12 --synthetic nation-a:balanced --synthetic nation-b:aggressive
dotnet run -c Release --project src/SpaceOpera.Bench -- tournament --trial half --seeds 4
```

Le banc `tournament` joue des parties entières entre Synthétiques, chaque couple de tempéraments dans les deux places, puis juge le résultat sur les critères du n° 1933. [`Tournament`](../../src/SpaceOpera.Bench/Tournament.cs) ajoute des parties entre tempéraments égaux : elles mesurent l'avantage d'une place sur la carte, que les critères ne voient pas. Chaque série affiche aussi son nombre de parties différentes (n° 2009) : deux graines qui mènent aux mêmes choix, aux mêmes cycles, comptent pour une seule partie.

Quatre situations d'essai se choisissent par `--trial`, une par question posée aux tempéraments (n° 2007, 2021, 2049) :

| Situation | Ce qui change | Pour qui |
|---|---|---|
| `equal` | rien : moyens égaux | personne |
| `half` | chaque force ne garde que son croiseur ; un vaisseau colonial et la moitié du trésor par nation | la prudente |
| `extra` | une force de plus pour un camp, puis pour l'autre | la téméraire |
| `nine` | neuf systèmes sauvages au lieu de cinq | la chaotique |

Chaque couple joue dans cinq places de départ, car la graine seule change peu les parties : deux systèmes sauvages y changent d'hexagone, en miroir. Les places sont écrites dans [`trials.json`](../../data/trials.json), avant toute mesure. [`TrialSetup`](../../src/SpaceOpera.Bench/TrialSetup.cs) prépare la situation, puis le chargeur la contrôle comme une autre.

[`TrialVerdict`](../../src/SpaceOpera.Bench/TrialVerdict.cs) juge ensuite chaque situation sur ses propres critères. À moyens égaux, il cherche le triangle du n° 2048, où chaque tempérament en bat un autre :

```mermaid
flowchart LR
    prudent["Prudente"] -->|"bat, 55 à 65 %"| aggressive["Téméraire"]
    aggressive -->|"bat, 55 à 65 %"| chaotic["Chaotique"]
    chaotic -->|"bat, 55 à 65 %"| prudent
    balanced(["Équilibrée, témoin :<br/>45 à 55 % contre chacune"])
```

Dans les trois autres, le tempérament visé doit gagner 55 à 75 % de ses parties contre les deux autres, et faire mieux que l'équilibrée mise à sa place. Une nulle compte comme non gagnée ; le taux sur les seules parties décidées s'affiche à côté.

Il compte enfin comment chaque nation se bat (n° 2057), pour repérer deux défauts connus des jeux de stratégie : envoyer de petites forces à la perte, et tout jouer sur une bataille.

| Compte | Où il se lit | Attendu |
|---|---|---|
| Attaques lancées sous l'avantage perçu voulu | événement `AttackLaunched`, écrit par `Synthetics` à la décision | aucune |
| Attaques engagées sous cet avantage : la situation a changé en route | [`BattleWatch`](../../src/SpaceOpera.Bench/BattleWatch.cs), à l'ouverture de la bataille | aucun seuil |
| Plus de la moitié de la valeur militaire d'une nation perdue en une bataille | `BattleWatch`, avant et après la bataille | une partie sur quatre au plus |

`BattleWatch` se place entre la scène navale et son moteur. Il passe la demande sans la changer : le tournoi observe, il ne joue pas autrement que `Game`. Une riposte n'est pas une attaque.

## Pas encore codé

- Le transport ne coûte ni condensat ni argent.
- La joueuse ne décide pas encore pendant une partie : sans Synthétique, `Game` affiche l'interruption, puis reprend la boucle.
- Les Synthétiques ne signent aucune alliance et ne négocient pas : ces leviers attendent la tranche 4 (n° 1931).
- La déclaration de guerre n'a pas de règle codée. L'option `--war` la remplace pour les essais.
- La Gestion, le stockage et le logement de la base coloniale ne sont pas comptés, ni son démontage (n° 1944).
- La préparation d'une colonisation, avec ses cadres et son budget (n° 1852), n'existe pas : la situation donne le chargement.
