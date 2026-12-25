# 2. Méthodes

Six méthodes traversent tout le code. Qui les connaît peut lire n'importe quel fichier du dépôt. Leurs arguments complets sont en [page 8](08-decisions.md).

## 2.1 Déterminisme

**Règle.** Même situation, même graine et mêmes ordres donnent la même partie, au bit près (n° 293).

Quatre interdits en découlent dans les règles : aucun `System.Random`, aucune horloge système, aucun parcours d'une collection dont l'ordre n'est pas fixé, aucun calcul partagé entre fils d'exécution. `Runner` lance bien plusieurs duels en parallèle, mais chaque duel est isolé et reste séquentiel.

**Ce que cela apporte.** Un bogue se rejoue avec sa graine. Deux réglages se comparent sur les mêmes tirages. Une sauvegarde n'a pas à contenir l'état d'un générateur aléatoire.

**Limite.** Le mouvement et les probabilités de tir utilisent des `double`. L'identité est donc garantie pour un même runtime, pas d'une plateforme à l'autre. Glenn Fiedler décrit ce piège dans [Floating Point Determinism](https://gafferongames.com/post/floating_point_determinism).

## 2.2 Aléa à clés

Un générateur classique avance à chaque appel : ajouter un tirage quelque part décale tous les suivants. Ici, un tirage est une fonction pure de sa clé. [`Rng.Draw`](../../src/SpaceOpera.Core/Random/Rng.cs) mélange cinq valeurs et ne garde aucun état.

```mermaid
flowchart LR
    seed["graine de la partie"] --> mix
    purpose["usage<br/>DrawPurpose"] --> mix
    impulse["moment<br/>impulse ou cycle"] --> mix
    actor["acteur<br/>vaisseau, système…"] --> mix
    index["rang du tirage"] --> mix
    mix["Rng.Draw<br/>mélange SplitMix64"] --> bits["64 bits"]
    bits --> uniform["Uniform<br/>réel dans [0, 1["]
    bits --> below["Below<br/>entier dans [0, n["]
```

Chaque usage a son flux : modifier la détection ne change aucun jet de dégâts. C'est la famille des générateurs « à compteur », décrite par Salmon et ses collègues dans [Parallel Random Numbers: As Easy as 1, 2, 3](https://www.thesalmons.org/john/random123) (2011).

`RngStream` sert quand un même acteur tire plusieurs fois : il fait avancer le rang à chaque appel.

**Piège.** Deux tirages avec la même clé donnent la même valeur. Un nouvel usage prend donc un nouveau numéro dans `DrawPurpose`, et un numéro existant ne change jamais.

## 2.3 Journal causal

Chaque règle écrit ce qu'elle fait dans un [`BattleJournal`](../../src/SpaceOpera.Core/Journal/BattleJournal.cs). Malgré son nom, il sert aussi à la boucle stratégique.

```mermaid
classDiagram
    class BattleJournal {
        +Events
        +Add(impulse, phase, type, source, target, cause, values) EventId
        +Fingerprint() string
    }
    class BattleEvent {
        +EventId Id
        +int Impulse
        +string Phase
        +string Type
        +int Source
        +int Target
        +EventId? Cause
        +IReadOnlyList~double~ Values
    }
    BattleJournal *-- "0..*" BattleEvent
    BattleEvent ..> BattleEvent : Cause
```

`Cause` renvoie à l'événement qui a provoqué celui-ci. On remonte ainsi la chaîne d'une perte :

```mermaid
flowchart RL
    destroyed["ShipDestroyed"] -->|cause| cell["CellDestroyed"] -->|cause| hit["Hit"]
```

Le journal a trois lecteurs :

- **les tests** comparent son empreinte SHA-256, calculée par `Fingerprint` ;
- **les ministres** : [`ReportSystem`](../../src/SpaceOpera.Core/Reports/ReportSystem.cs) fabrique leurs rapports à partir de lui, sans rien recalculer ;
- **la joueuse** : [`Disclosure`](../../src/SpaceOpera.Core/Journal/Disclosure.cs) ne lui montre que ce que son camp sait. Un type d'événement qui n'y est pas classé reste caché.

**Limites.**

- Le champ `Impulse` porte un impulse en bataille, mais un cycle dans la boucle stratégique.
- Dans la boucle stratégique, beaucoup d'événements ont encore une cause vide, dont `SceneCalled`, qui ne renvoie pas à l'interruption qui l'a appelée.
- Le journal n'entre pas dans la sauvegarde.
- Le journal détaillé d'une bataille jouée sur la carte n'est pas conservé : la scène navale n'en écrit que le résumé.

## 2.4 Décider par commandes

En bataille, personne ne modifie l'état directement. L'IA reçoit une vue, et rend des commandes que les règles acceptent ou refusent.

```mermaid
sequenceDiagram
    participant S as BattleState (vérité)
    participant V as SideView (copie du camp)
    participant A as IBattleAi
    participant R as BattleRules
    S->>V: SideView.Of(state, side)
    V->>A: Decide(view)
    A-->>R: liste de ICommand
    R->>R: valide chaque commande
    alt acceptée
        R->>S: modifie l'état
    else refusée
        R->>S: CommandRejected au journal
    end
```

La vue ne contient que les vaisseaux du camp et sa table de contacts (n° 370). L'IA ne peut donc pas tricher, même par erreur. Une joueuse passerait par les mêmes commandes : tout le monde suit les mêmes règles. C'est le patron [Commande](https://mail.gameprogrammingpatterns.com/command.html) de Robert Nystrom.

**Limite.** Sur la carte stratégique, la seule décision codée est l'ordre de mouvement, `StrategicLoop.OrderMove`. Les systèmes de cycle, qui sont des règles et non des décisions, modifient `World` directement.

## 2.5 Données séparées des règles

Le code sait ce qu'est une arme. Le fichier [`weapons.json`](../../data/weapons.json) dit quelles armes existent. Régler le jeu ne demande donc pas de recompiler, et une donnée fausse arrête le chargement avec la liste complète des fautes. Voir la [page 7](07-data.md).

## 2.6 Compter en entiers

Les règles comptent en entiers sur une base 100 (n° 590), avec un seul arrondi, vers le bas, à la fin du calcul. L'ordre des opérations compte donc. Voici le calcul de [`ProductionSystem`](../../src/SpaceOpera.Core/Economy/ProductionSystem.cs), qui multiplie d'abord et divise une seule fois :

```csharp
long quantity = @base * availability * modifier / (100L * 100 * UniversalClock.CyclesPerShift);
```

La géométrie, la détection et les probabilités de tir restent en `double` (n° 293).

## 2.7 Tester

| Famille de tests | Ce qu'elle prouve | Exemple |
|---|---|---|
| Règle | Une formule donne la valeur attendue | [`MarketTests`](../../tests/SpaceOpera.Tests/MarketTests.cs) |
| Déterminisme | Deux exécutions donnent le même journal | [`DeterminismTests`](../../tests/SpaceOpera.Tests/DeterminismTests.cs) |
| Contrat | Une scène rend la bonne sortie, même avec un faux moteur | [`NavalSceneTests`](../../tests/SpaceOpera.Tests/NavalSceneTests.cs) |
| Frontière | Aucun moteur n'en référence un autre | [`ArchitectureTests`](../../tests/SpaceOpera.Tests/ArchitectureTests.cs) |
| Documentation | Les liens et les noms cités dans ces pages existent encore | [`DocumentationTests`](../../tests/SpaceOpera.Tests/DocumentationTests.cs) |
| Boucle | Les systèmes s'accordent, et une partie reprise finit comme une partie continue | [`StrategicLoopTests`](../../tests/SpaceOpera.Tests/StrategicLoopTests.cs) |

Le test qui sauvegarde au cycle 23, recharge, puis compare avec la partie jouée d'un trait est le plus utile de la boucle. Un champ oublié dans la sauvegarde le fait échouer, dès lors que ce champ change la suite de la partie.

## 2.8 Du besoin au code

```mermaid
flowchart TD
    need["Besoin de jeu"] --> pq["Proposition ou question,<br/>avec thèse, antithèse, synthèse"]
    pq --> jb{"JB valide ?"}
    jb -->|non| pq
    jb -->|oui| decision["Décision numérotée,<br/>page du wiki à jour"]
    decision --> go{"Conception complète<br/>et GO de code ?"}
    go -->|non| wait["En attente"]
    go -->|oui| lot["Un lot : code, tests,<br/>documentation technique"]
    lot --> pr["Une seule demande de fusion<br/>ouverte à la fois"]
    pr --> ci{"Compilation et tests<br/>au vert ?"}
    ci -->|non| lot
    ci -->|oui| merge["JB fusionne"]
    merge --> check["Vérification rapide sur main"]
```

L'intégration continue ([`ci.yml`](../../.github/workflows/ci.yml)) compile et joue tous les tests à chaque demande de fusion.
