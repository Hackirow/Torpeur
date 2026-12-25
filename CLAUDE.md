# Conventions du dépôt Torpeur

- Code (identifiants, noms de fichiers, messages de commit) en anglais ; documentation et commentaires en français.
- Namespace racine `SpaceOpera` (décision n° 242). Projets : Core, Data, Ai, Runner, Tests.
- « Module » est le terme générique (famille, conception, fiche : `ModuleFamilyDef`, `ModuleDesigner`). Le module naval installé dans un secteur est un composant : `ComponentDef`, `ComponentState`, `components.json` (n° 1230). Les dotations et les bâtiments gardent leur nom.
- La spécification « Spécification tranche 1 » de la base documentaire fait foi. Une règle absente de la spécification n'est pas codée.
- Statuts : « Acté » = décision de JB ; « Retenu (CODE) » = choix technique du fil CODE ; « Proposé » = en attente.
- Le cœur est déterministe : aucun `System.Random`, aucune horloge, aucun ordre de dictionnaire non trié dans les règles. Tout tirage passe par `Rng.Draw` avec un `DrawPurpose`.
- Toute règle nouvelle écrit ses événements dans le journal avec leur cause.
- Les valeurs numériques sont des valeurs de départ, réglées par duels d'équilibrage.
- Code économe : seulement sur un périmètre solide, visible et stable (n° 240).
- La documentation technique vit dans `docs/technical` (fil DOC, n° 1947 à 1950). Une PR qui change une frontière, un contrat, un format de fichier ou l'ordre d'un traitement met à jour la page concernée. Le wiki garde les règles, les décisions, la cible et les questions ouvertes.
- `TreatWarningsAsErrors` est actif ; `dotnet test Torpeur.slnx` doit passer avant tout push.
