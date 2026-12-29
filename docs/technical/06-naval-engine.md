# 6. Moteur naval

## En bref

Une bataille avance par impulses. À chaque impulse, [`BattleRules.Step`](../../src/SpaceOpera.Core/Battle/BattleRules.cs) joue dix phases dans un ordre fixe. Le moteur ne décide rien : il reçoit des commandes, applique les règles et écrit au journal.

## Un impulse, dix phases

```mermaid
flowchart TD
    p0["Avancement des plans"] --> p1["1. Commandes<br/>ordres validés, jets de commandement"]
    p1 --> p2["2. Énergie<br/>produite, puis servie par priorité"]
    p2 --> p3["3. Mouvement<br/>poussée, inertie, hexagones, sorties"]
    p3 --> p4["4. Détection<br/>table de contacts de chaque camp"]
    p4 --> p5["5. Tirs directs<br/>canons et rayons"]
    p5 --> p6["6. Lancements<br/>missiles et parasites"]
    p6 --> p7["7. Vecteurs<br/>vol, interception, frappe"]
    p7 --> p8["8. Dégâts<br/>coups des phases 5 et 7"]
    p8 --> p9["9. Entretien<br/>boucliers, recharge, réparations, pertes"]
    p9 --> p10{"10. Fin ?"}
    p10 -->|non| p0
    p10 -->|oui| out["BattleOutcome"]
```

Deux raisons expliquent cet ordre :

- **L'énergie précède tout.** Un composant non servi est coupé pour l'impulse, donc ni la poussée, ni les senseurs, ni les armes ne peuvent dépasser ce que le vaisseau produit.
- **Les tirs sont simultanés.** Les phases 5 et 7 enregistrent les coups et la phase 8 les résout. Un vaisseau détruit pendant l'impulse a donc quand même tiré.

Dans une phase, les vaisseaux passent par identifiant croissant.

## Les données d'une bataille

```mermaid
classDiagram
    class BattleState {
        +ulong Seed
        +int Impulse
        +int MaxImpulses
        +SideId? Defender
        +Clone() BattleState
    }
    class ShipState {
        +ShipId Id
        +SideId Side
        +Hex Hex
        +Hex Speed
        +int Facing
        +ShipStatus Status
        +int ShieldPort
        +int ShieldStarboard
        +int ShieldBow
    }
    class ComponentState {
        +Sector Sector
        +int CellsAlive
        +int Stock
        +bool Powered
        +Functional bool
    }
    class SquadronState {
        +SquadronId Id
        +Mission Mission
        +Maneuver Maneuver
        +Posture Posture
        +bool Broken
        +Commander Commander
    }
    class SwarmState {
        +SwarmId Id
        +int Count
        +Hex Hex
        +IsMissile bool
    }
    class ContactTable {
        +Tracks
    }
    class Contact {
        +int TrackId
        +ContactLevel Level
        +Hex LastHex
        +int LastSeenImpulse
    }
    class SideRelations {
        +PostureOf(a, b) SidePosture
        +MayFire(shooter, target) bool
    }
    class ShipDesign {
        +string Id
        +HullCategory Hull
    }
    class ComponentDef {
        +string Id
        +int Volume
        +Effects
    }
    BattleState *-- "1..*" ShipState
    BattleState *-- "0..*" SquadronState
    BattleState *-- "0..*" SwarmState
    BattleState *-- "0..*" ContactTable : une par coalition
    BattleState *-- "1" SideRelations
    ContactTable *-- "0..*" Contact
    ShipState *-- "0..*" ComponentState
    ShipState --> ShipDesign : modèle
    ComponentState --> ComponentDef : fiche
    ShipState ..> SquadronState : Squadron
```

`ShipDesign` et `ComponentDef` viennent du catalogue et ne changent jamais pendant une partie. `ShipState` et `ComponentState` portent ce qui change. Mille croiseurs partagent donc un seul modèle : c'est l'idée du patron Type Object, décrit par Robert Nystrom dans Game Programming Patterns.

## Un composant et ses effets

Un composant n'a pas de classe à lui : c'est une fiche qui porte une liste d'effets. Un module nouveau s'écrit donc dans les données. Seul un effet nouveau demande du code.

```mermaid
classDiagram
    class ComponentDef {
        +int Volume
        +double Mass
        +int Crew
        +int Points
        +bool Volatile
        +int Redundancy
        +EffectsOf~T~()
    }
    class ComponentEffect {
        <<abstract>>
        +int Energy
    }
    ComponentDef *-- "0..*" ComponentEffect
    ComponentEffect <|-- EnergyProduction
    ComponentEffect <|-- Thrust
    ComponentEffect <|-- Shield
    ComponentEffect <|-- Sensor
    ComponentEffect <|-- WeaponMount
    ComponentEffect <|-- Storage
    ComponentEffect <|-- Workshop
    note for ComponentEffect "Autres effets : Jammer, Bay, FlightControl, Command, DamageControl, Infirmary, HyperDrive, StationDrive, Quarters"
```

## La vie d'un composant

```mermaid
stateDiagram-v2
    state "Nominal, rendement 100 %" as nominal
    state "Endommagé, hors service" as damaged
    state "Détruit" as destroyed
    [*] --> nominal
    nominal --> nominal : pertes dans la redondance
    nominal --> damaged : pertes au-delà de la redondance
    damaged --> nominal : cases réparées
    nominal --> destroyed : dernière case ou explosion
    damaged --> destroyed : dernière case ou explosion
    destroyed --> damaged : atelier lourd, si le module n'a pas explosé
```

C'est tout ou rien (n° 1056) : un composant fonctionne à plein, ou pas du tout. Un module d'une seule case qu'un atelier lourd refait redevient directement nominal.

## La vie d'un vaisseau en bataille

```mermaid
stateDiagram-v2
    [*] --> Active
    Active --> Wreck : plus aucun réacteur
    Active --> Destroyed : plus aucune case au cœur
    Active --> Escaped : sortie atteinte en rompant ou détaché
    Wreck --> Destroyed : de nouveaux coups vident le cœur
    Wreck --> [*]
    Destroyed --> [*]
    Escaped --> [*]
```

## Du coup au but à la perte

```mermaid
flowchart TD
    hit["Coup au but"] --> sector["Secteur touché,<br/>selon l'angle d'arrivée"]
    sector --> shield["Le bouclier absorbe,<br/>usé par la perturbation"]
    shield --> armor["L'armure arrête,<br/>réduite par la pénétration"]
    armor --> left{"Points restants ?"}
    left -->|non| stopped["Coup arrêté"]
    left -->|oui| core{"Le cœur est-il atteint ?<br/>chance = cases détruites du secteur ÷ ses cases"}
    core -->|oui| corecell["Une case du cœur détruite"]
    core -->|non| cell["Une case du secteur détruite"]
    corecell --> more{"Encore un point ?"}
    cell --> more
    more -->|oui| core
    more -->|non| status["Composants, puis vaisseau :<br/>état mis à jour"]
```

Trois valeurs par arme (n° 783) correspondent aux trois barrières : perturbation du bouclier, pénétration de l'armure, destruction de coque. Un module volatil touché peut exploser et abîmer ses voisins, dans une chaîne bornée à huit maillons.

## L'IA de combat

[`BattleRunner`](../../src/SpaceOpera.Ai/BattleRunner.cs) fait tourner la bataille : il demande leurs commandes aux IA, puis appelle `Step`, jusqu'à obtenir une issue.

```mermaid
classDiagram
    class IBattleAi {
        <<interface>>
        +SideId Side
        +Decide(view) IReadOnlyList~ICommand~
    }
    class SideAi {
        mission, escadre, vaisseau
    }
    class NationAi {
        choix du plan, refus de la rencontre
    }
    class FixedHeadingAi {
        IA de test
    }
    IBattleAi <|.. SideAi
    IBattleAi <|.. NationAi
    IBattleAi <|.. FixedHeadingAi
    NationAi *-- SideAi : délègue la conduite
    BattleRunner ..> IBattleAi
    BattleRunner ..> BattleRules
```

[`SideAi`](../../src/SpaceOpera.Ai/SideAi.cs) descend trois couches à chaque impulse :

1. **mission** : quelle manœuvre, contre quelle piste ;
2. **escadre** : quelle distance, quelle vitesse commune ;
3. **vaisseau** : quel cap, quel flanc, quelles sorties de parasites.

Elle ne vise, ne poursuit et ne craint que les camps que les règles l'autorisent à viser (n° 1826, 1770) : un allié, ou un neutre hors feu libre, n'est pas une cible. `SideView.MayEngage` le lui dit pour chaque piste. La bataille continue tant qu'un camp armé a le droit de viser un camp en ligne, neutre compris s'il est en feu libre (`BattleRules.CheckEnd`, n° 1829, 1930).

La couche nation écarte aussi les sacrifices inutiles, quand l'avantage perçu du camp entier est sous 25 (`NationAi.SuicidalAdvantage`) :

| Qui | Ce qui est refusé | Sauf |
|---|---|---|
| une escadre qui n'a encore rien perdu (n° 746) | l'attaque : elle gagne la sortie | si elle défend, ou si c'est une station |
| un vaisseau seul, même après des pertes (n° 2065) | l'attaque : il gagne la sortie | de même, ou s'il couvre une alliée en repli |
| les parasites d'un porteur (n° 2065) | la frappe et la supériorité ; les groupes en vol sont rappelés | s'il faut tenir à tout prix, ou couvrir une alliée ou la fuite du porteur (n° 1804) |

Une alliée en repli est une autre escadre du camp, rompue ou dont le porteur fuit sous la couverture de son groupe. Si elle se replie après le refus d'un vaisseau seul, ce refus tombe et il juge de nouveau. Une frappe retenue ne repart qu'à 35 d'avantage perçu, pour ne pas osciller autour du seuil.

La protection et la reconnaissance continuent. Chaque refus passe par la commande `DeclineAttack`, qui ne change rien à la bataille : elle inscrit `AttackDeclined` ou `StrikeDeclined` au journal, avec l'avantage perçu et le seuil.

Elle ne tire jamais au sort. Le hasard reste dans les règles, ce qui permet d'attribuer un résultat soit à la décision, soit à la chance.

## Brancher le moteur sur la carte

[`NavalEngine`](../../src/SpaceOpera.Ai/NavalEngine.cs) traduit dans les deux sens. À l'aller, il fabrique un `ShipState` pour chaque `Ship`, place le défenseur au centre et les arrivants à 300 hexagones autour. Au retour, il rend les avaries, les stocks et un bilan par vaisseau. Il n'ajoute aucune règle. Une force y forme une seule escadre, et la bataille dure au plus un cycle, soit 2 000 impulses.

Chaque camp y est mené par `NationAi`, qui choisit ses plans et refuse une attaque suicidaire (n° 746). La demande de bataille porte pour cela le jugement de chaque nation, et `NavalEngine.DoctrineOf` en tire sa doctrine :

| Jugement de la nation | Doctrine | Aux commandes |
|---|---|---|
| prudente | `prudente` | prudente |
| équilibrée, mineure ou nation non synthétique | `standard` | prudente |
| téméraire | `offensive` | audacieuse |
| chaotique | celle de son humeur du moment (n° 2046) | selon l'humeur |

## Essayer

```sh
dotnet run --project src/SpaceOpera.Runner -- run duel.patrouille-escorte 42
dotnet run --project src/SpaceOpera.Runner -- chronicle duel.patrouille-escorte 42 --nation 0,1
dotnet run --project src/SpaceOpera.Ui -- 42
```
