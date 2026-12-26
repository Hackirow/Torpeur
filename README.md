# Torpeur

Jeu de guerre spatial au tour par tour, en C# (.NET 10). Ce dépôt porte la tranche 1 (combat naval déterministe, catalogue, IA de combat, outils d'équilibrage) et la tranche 2, en cours (boucle stratégique à trois constellations).

La spécification fait foi : onglet « Spécification tranche 1 » de la base documentaire du projet.

**Comprendre le code :** la [documentation technique](docs/technical/README.md) explique l'architecture, les méthodes et leurs arguments, avec des diagrammes UML.

## Structure

| Projet | Rôle |
|---|---|
| `src/SpaceOpera.Core` | Règles, état de bataille, état des secteurs, unité terrestre (Force, Cohésion, percée), aléa à clés, journal causal, moves D100, statistiques. Aucune dépendance. |
| `src/SpaceOpera.Data` | Chargement et validation des fichiers JSON de `data/`, caractéristiques des plans. |
| `src/SpaceOpera.Ai` | IA de combat (couches flotte, escadre, vaisseau). |
| `src/SpaceOpera.Game` | Console : joue la boucle stratégique complète. |
| `src/SpaceOpera.Bench` | Console : ouvre une scène ou un système de cycle seul. |
| `src/SpaceOpera.Ui` | Interface Avalonia : lecture d'une bataille, atelier des modules. |
| `src/SpaceOpera.Runner` | Console : tableau des plans, bataille de démonstration, puis duels d'équilibrage. |
| `tests/SpaceOpera.Tests` | Tests xUnit : déterminisme, aléa, arcs, valeurs du catalogue, statistiques. |

## Commandes

```sh
dotnet build Torpeur.slnx
dotnet test Torpeur.slnx
dotnet run --project src/SpaceOpera.Runner -- designs        # remplace calc.py
dotnet run --project src/SpaceOpera.Runner -- run duel.patrouille-escorte 42   # bataille de démonstration, graine 42
dotnet run --project src/SpaceOpera.Runner -- situation tranche2   # carte de la tranche 2, validée au chargement
dotnet run --project src/SpaceOpera.Runner -- diplomacy            # scores entre nations, traités en vigueur et ouverts
dotnet run --project src/SpaceOpera.Runner -- market --shifts 6   # prix par planète, échanges et trésors
dotnet run --project src/SpaceOpera.Runner -- colonise force-a c6   # une force fonde une colonie, jusqu'à la province
dotnet run --project src/SpaceOpera.Runner -- systems                      # étoile et éléments tirés pour chaque système
dotnet run --project src/SpaceOpera.Game -- --shifts 6 --order force-a:c6   # la boucle complète de la tranche 2
dotnet run --project src/SpaceOpera.Game -- --shifts 4 --war nation-a:nation-b --order force-a:b1   # une guerre : la scène navale tranche la bataille
dotnet run --project src/SpaceOpera.Bench -- list                                                # bancs d'essai : les scènes qui s'ouvrent seules
dotnet run --project src/SpaceOpera.Game -- --situation tranche2-synthetics --shifts 12 --synthetic nation-a:balanced --synthetic nation-b:aggressive   # deux Synthétiques jouent seuls
dotnet run --project src/SpaceOpera.Game -- --shifts 3 --exercises nation-a   # école et exercices au port (n° 1936 à 1938)
dotnet run -c Release --project src/SpaceOpera.Bench -- tournament --trial equal --seeds 20   # 1 600 parties automatiques, jugées sur les critères du n° 1933 ; autres situations : half, extra, nine
dotnet run --project src/SpaceOpera.Bench -- naval --place b1 --move force-a:b1 --war nation-a:nation-b   # la scène navale seule
dotnet run --project src/SpaceOpera.Bench -- naval --place c6 --move force-a:c6 --move force-b:c6 --engage force-a:free   # feu libre sur une neutre, sans guerre
dotnet run --project src/SpaceOpera.Bench -- strategy --system production,market --cycles 20     # deux systèmes de cycle seuls
```

## Principes

- Déterminisme : même graine et mêmes commandes donnent le même journal, vérifié par une empreinte SHA-256.
- Aléa à clés (graine, usage, impulse, acteur, index) : nombres aléatoires communs pour comparer deux variantes.
- Toutes les valeurs numériques sont des valeurs de départ, à équilibrer par simulation.
- Code en anglais, documentation et commentaires en français.
