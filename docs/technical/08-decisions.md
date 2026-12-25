# 8. Choix et arguments

## En bref

Chaque choix se lit en trois temps : la thèse, l'antithèse, puis la synthèse retenue (n° 1525). La forme s'inspire des Architecture Decision Records de [Michael Nygard](https://cognitect.com/blog/2011/11/15/documenting-architecture-decisions) : un choix sans son contexte finit suivi sans être compris, ou défait sans précaution.

**D'où viennent les arguments.** La décision numérotée fait foi. La mention « échange ARC » signale une dialectique menée avec JB avant la décision. La mention « argumentaire DOC » signale une justification écrite après coup pour cette documentation, à partir du code et de la décision : elle explique le choix, elle n'a pas été validée.

## Comment les choix se tiennent

```mermaid
flowchart TD
    readable["Lisible et vérifiable<br/>par une débutante (n° 1794)"]
    balance["Équilibrer par simulation"]
    fair["Joueuse et Synthétiques :<br/>mêmes règles"]
    readable --> scene["8.1 Scène = boîte noire"]
    readable --> state["8.2 État unique"]
    readable --> orch["8.4 Orchestrateur écrit à la main"]
    balance --> det["8.6 Aléa à clés"]
    balance --> json["8.9 Données en JSON"]
    fair --> cmd["8.8 Commandes et vue partielle"]
    scene --> exe["8.3 Trois exécutables"]
    scene --> plug["8.10 Bataille branchée sans règle neuve"]
    state --> ship["8.11 Vaisseau durable"]
    orch --> simul["8.5 Scènes simultanées"]
    det --> simul
    det --> journal["8.7 Journal causal"]
    det --> int["8.12 Compter en entiers"]
    scene --> ns["8.13 Namespaces avant projets"]
```

## 8.1 Une scène est un moteur chargé avec un contexte

n° 1789, Acté · échange ARC · voir [page 5](05-scenes.md)

- **Thèse.** Les moteurs de jeu lancent une scène seule. Godot joue la scène ouverte, Unity en charge plusieurs ensemble. On teste ainsi un morceau sans jouer tout le jeu.
- **Antithèse.** Une scène qui s'appuie sur un état global ne tourne plus seule. C'est un piège connu du [chargement de plusieurs scènes](https://docs.unity3d.com/6000.4/Documentation/Manual/setupmultiplescenes.html).
- **Synthèse.** Reprendre l'idée, pas la technique. Une scène reçoit tout en entrée et rend tout en sortie, comme dans l'[architecture hexagonale](https://jmgarridopaz.github.io/content/hexagonalarchitecture) d'Alistair Cockburn ou dans [Storybook](https://storybook.js.org/docs/why-storybook), qui affiche un composant seul sur des données d'exemple.
- **Prix à payer.** Il faut copier les données à l'aller et reporter les résultats au retour.

## 8.2 Un seul état de partie

n° 1790, Acté · argumentaire DOC · voir [page 3](03-game-state.md)

- **Thèse.** Un objet unique rend la sauvegarde triviale et montre toute la partie d'un coup.
- **Antithèse.** Un objet que tout le monde modifie devient vite un fourre-tout, où l'on ne sait plus qui a changé quoi.
- **Synthèse.** L'état est unique, mais ses données n'ont presque pas de comportement. Les règles vivent dans un namespace par domaine, et le journal dit qui a changé quoi.
- **Prix à payer.** Le compilateur n'empêche pas un système d'écrire dans le domaine d'un autre. Seuls la relecture et le journal le montrent.

## 8.3 Trois exécutables

n° 1792, Acté · échange ARC · voir [page 1](01-overview.md)

- **Thèse.** Une application par moteur isole parfaitement chaque essai.
- **Antithèse.** Chaque application recopie alors le chargement, les options et l'affichage, et ces copies divergent.
- **Synthèse.** `Bench` ouvre une scène par son nom, `Game` joue la boucle, `Runner` mesure par duels. Tous partagent les mêmes bibliothèques.

## 8.4 Un orchestrateur écrit à la main

n° 1798, Acté · échange ARC · voir [page 5](05-scenes.md)

- **Thèse.** Des moteurs de workflow existent, comme Elsa Workflows ou Temporal. Ils savent enchaîner, reprendre et tracer des étapes.
- **Antithèse.** Ils sont faits pour des services distants : horloge réelle, attente asynchrone, reprise après panne. Cela heurte le déterminisme et cache le déroulé à une débutante.
- **Synthèse.** Une classe C# courte et une table JSON. L'idée gardée est celle de l'orchestration : un seul chef appelle les étapes et note chaque passage. Elle vient des [Sagas](https://www.cs.princeton.edu/research/techreps/598) de Garcia-Molina et Salem (1987).
- **Limite honnête.** Une saga sait aussi défaire une étape. Rien de tel n'est codé ici : une scène qui échoue lève une exception et arrête la partie.

## 8.5 Des scènes simultanées, dans un ordre tiré

n° 1807, Acté · argumentaire DOC · voir [page 5](05-scenes.md)

- **Thèse.** Un ordre fixe, par exemple alphabétique, est simple et reproductible.
- **Antithèse.** Il avantage toujours le même lieu, sans aucune raison dans le jeu.
- **Synthèse.** Toutes les scènes lisent le même instantané. L'ordre ne compte que si deux résultats touchent le même objet, et il est alors tiré de la graine : juste et rejouable.

## 8.6 L'aléa à clés

n° 297, Acté · argumentaire DOC · voir [page 2](02-methods.md)

- **Thèse.** Un générateur classique à graine suffit à rejouer une partie.
- **Antithèse.** Son état avance à chaque appel. Un tirage ajouté dans la détection change alors tous les tirs suivants, et comparer deux réglages ne mesure plus que du bruit.
- **Synthèse.** Un tirage est calculé à partir de sa clé, comme dans les [générateurs à compteur](https://en.wikipedia.org/wiki/Counter-based_random_number_generator). Deux variantes reçoivent les mêmes hasards : c'est la technique des nombres aléatoires communs, connue en simulation.
- **Prix à payer.** Une clé réutilisée par erreur donne deux fois la même valeur, sans rien signaler.

## 8.7 Un journal causal, pas une source de vérité

Retenu (CODE) · argumentaire DOC · voir [page 2](02-methods.md)

- **Thèse.** Avec l'[Event Sourcing](https://martinfowler.com/eaaDev/EventSourcing.html) décrit par Martin Fowler, les événements sont l'état : on reconstruit tout en les rejouant.
- **Antithèse.** Chaque changement de format casse alors les vieilles sauvegardes, et lire l'état courant demande un détour.
- **Synthèse.** L'état fait foi, le journal l'explique. Il sert aux tests, aux rapports et à la joueuse.
- **Prix à payer.** Rien ne garantit qu'un changement d'état soit journalisé : c'est une discipline, pas une contrainte technique.

## 8.8 Décider par commandes, sur une vue partielle

n° 370, 727 et 1790, Actés · argumentaire DOC · voir [page 2](02-methods.md)

- **Thèse.** Donner tout l'état à l'IA est plus simple, et beaucoup de jeux compensent une IA faible en la laissant tricher.
- **Antithèse.** Le projet promet les mêmes règles pour la joueuse et les Synthétiques. Une triche découverte ruine la confiance.
- **Synthèse.** L'IA reçoit une copie filtrée et rend des commandes que les règles valident. Tricher demanderait de changer la signature d'une méthode, ce qui se verrait en relecture.
- **Prix à payer.** Une copie par camp à chaque impulse.

## 8.9 Des données en JSON, validées au chargement

Retenu (CODE) · argumentaire DOC · voir [page 7](07-data.md)

- **Thèse.** Écrire les fiches en C# donne la vérification du compilateur.
- **Antithèse.** Chaque réglage demande alors une compilation, et l'équilibrage en essaie des centaines.
- **Synthèse.** Les valeurs sont en JSON, et des validateurs remplacent le compilateur : ils connaissent les règles du jeu, pas seulement les types.

## 8.10 La bataille branchée sans règle nouvelle

n° 1795, Acté · échange ARC · voir [page 6](06-naval-engine.md)

- **Thèse.** Résoudre les batailles par un calcul rapide suffirait à la boucle stratégique.
- **Antithèse.** Deux résolutions donnent deux vérités. Dans la série Total War, la bataille automatique et la bataille jouée peuvent ainsi rendre des issues différentes.
- **Synthèse.** La carte appelle le vrai moteur naval, par une interface. `NavalEngine` traduit et n'ajoute aucune règle.
- **Prix à payer.** Une bataille coûte jusqu'à 2 000 impulses de calcul.

## 8.11 Un vaisseau durable, distinct de son état de combat

n° 1815, Acté · argumentaire DOC · voir [page 3](03-game-state.md)

- **Thèse.** Garder un seul objet éviterait toute conversion.
- **Antithèse.** La sauvegarde porterait alors des données qui n'ont de sens que pendant quelques minutes de combat, comme la vitesse ou l'énergie du moment.
- **Synthèse.** `Ship` garde l'histoire, `ShipState` garde l'instant. « Chaque vaisseau a une histoire » devient une donnée.

## 8.12 Compter en entiers, sauf la géométrie

n° 590 et 293, Actés · argumentaire DOC · voir [page 2](02-methods.md)

- **Thèse.** Tout en `double` simplifie l'écriture.
- **Antithèse.** Les arrondis binaires s'accumulent, et une joueuse ne peut plus refaire le calcul de tête.
- **Synthèse.** Les règles comptent en entiers sur une base 100. Les angles, les distances et les probabilités restent en `double`.
- **Prix à payer.** L'identité au bit près n'est garantie que pour un même runtime.

## 8.13 Des namespaces avant des projets

n° 1793 et 240, Actés · argumentaire DOC · voir [page 1](01-overview.md)

- **Thèse.** Un projet par domaine ferait vérifier les frontières par le compilateur.
- **Antithèse.** Une frontière posée trop tôt est fausse, et chaque correction coûte alors un déplacement entre projets.
- **Synthèse.** Un domaine reste un namespace de `Core` tant qu'il bouge. Un test d'architecture garde les frontières en attendant.
- **Prix à payer.** Ce test lit du texte : il voit `Core.Battle`, mais pas une référence relative comme `Battle.ShipState`.

## 8.14 Cette documentation dans le dépôt

n° 1947 et 1948, Actés · argumentaire DOC

- **Thèse.** Tout mettre dans le wiki donne une seule adresse.
- **Antithèse.** Le wiki ne change pas en même temps que le code. Une page peut décrire un code qui n'existe plus, et rien ne le montre.
- **Synthèse.** Le wiki garde les règles et les décisions. Le dépôt garde l'explication du code, en Markdown et en Mermaid, relue dans la même demande de fusion que le code qu'elle décrit.
- **Prix à payer.** Deux adresses, donc un renvoi à tenir de chaque côté.

## Ajouter un choix

Copier ce gabarit, puis relier le choix à la carte du haut de page :

```markdown
## 8.N Titre qui énonce le choix

n° …, statut · origine de l'argument · voir page …

- **Thèse.** …
- **Antithèse.** …
- **Synthèse.** …
- **Prix à payer.** …
```
