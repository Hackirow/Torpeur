# Documentation technique de Torpeur

Cette documentation explique comment le code de Torpeur est construit et pourquoi. Elle s'adresse à une personne qui débute en C# ou qui découvre le projet, et qui doit pouvoir contrôler le code sans l'avoir écrit (n° 1794).

## Où trouver quoi

| Question | Document |
|---|---|
| Que fait le jeu, et selon quelles règles ? | Le wiki, qui réunit le document de conception (GDD) et le lore : [base documentaire](https://claude.ai/artifact/A5FnV2kGXibx2NSytKB8p6) |
| Qu'est-ce qui est décidé ? | La [feuille « Décisions »](https://claude.ai/artifact/YKrs5dPnqzYET3Kqk9zzfy), qui fait foi. Un renvoi « n° 1789 » désigne sa colonne A |
| Comment le code le fait-il, et pourquoi ainsi ? | Cette documentation |
| Que fait exactement telle méthode ? | Les commentaires `///` dans le code |

Une règle de jeu ne se recopie pas ici : la page renvoie à son numéro. En cas d'écart, la décision l'emporte sur la documentation, et l'écart se signale.

## Les pages

| Page | Ce qu'on y apprend | Diagrammes |
|---|---|---|
| [1. Vue d'ensemble](01-overview.md) | Les projets, leurs dépendances, le trajet d'une partie | contexte, paquets, composants |
| [2. Méthodes](02-methods.md) | Déterminisme, aléa, journal, commandes, tests | séquence, classes, activité |
| [3. État de partie](03-game-state.md) | Ce qu'une sauvegarde contient | classes, états |
| [4. Boucle stratégique](04-strategic-loop.md) | L'horloge et les sept systèmes de cycle | séquence, activité, états |
| [5. Scènes et orchestrateur](05-scenes.md) | Comment une bataille se branche sur la carte | classes, séquence, activité |
| [6. Moteur naval](06-naval-engine.md) | Un impulse en dix phases, et l'IA de combat | activité, classes, états |
| [7. Données](07-data.md) | Du fichier JSON à l'objet validé | composants, classes, séquence |
| [8. Choix et arguments](08-decisions.md) | Thèse, antithèse et synthèse de chaque grand choix | carte des choix |
| [9. Guides pratiques](09-guides.md) | Ajouter un système, une scène, un tirage, une donnée | activité |

Pour une première lecture : pages 1, 2, puis 4. Les autres se lisent selon le besoin.

## Lire les diagrammes

Les diagrammes suivent UML et s'écrivent en [Mermaid](https://docs.github.com/en/get-started/writing-on-github/working-with-advanced-formatting/creating-diagrams), un format texte que GitHub dessine dans la page. Ils se relisent donc et se comparent comme du code.

| Diagramme UML | Il répond à | Écriture Mermaid |
|---|---|---|
| Classes | Quelles données, reliées comment ? | `classDiagram` |
| Séquence | Qui appelle qui, dans quel ordre ? | `sequenceDiagram` |
| États | Par quels états passe un objet ? | `stateDiagram-v2` |
| Activité | Quelles étapes, quels choix ? | `flowchart` |
| Paquets, composants | Qui dépend de qui ? | `flowchart` |

Mermaid n'a pas de syntaxe propre pour les diagrammes d'activité, de paquets et de composants : `flowchart` les remplace. Conventions communes :

- une flèche pleine de A vers B se lit « A utilise B » dans un diagramme de paquets, « puis » dans une activité ;
- un losange plein (`*--`) marque la composition : le contenant possède le contenu ;
- une flèche pointillée marque un renvoi par identifiant, ou une dépendance qui ne crée pas l'objet ;
- un diagramme de classes ne montre que les membres utiles à l'explication, jamais tous.

## Statuts

- **Acté** : décidé par JB, avec un numéro.
- **Retenu (CODE)** : choix technique d'un fil de code, sans décision de jeu.
- **Proposé** : avancé, pas encore validé.
- **Pas encore codé** : prévu par une décision, absent du dépôt.

## Tenir la documentation à jour

Une demande de fusion qui change une frontière, un contrat, un format de fichier ou l'ordre d'un traitement met à jour la page concernée dans la même demande (n° 1949). Un test vérifie que les liens et les noms cités existent encore (n° 1950) ; il ne juge pas le sens des phrases, donc la relecture reste nécessaire. Le changement d'une valeur ou d'un détail interne n'en demande pas. La documentation ne garde pas d'historique : Git s'en charge.

État décrit : `main` au 25 décembre 2026 (commit `de13be2`).
