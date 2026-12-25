# 9. Guides pratiques

## Par où commencer

```mermaid
flowchart TD
    q{"Que faut-il changer ?"}
    q -->|une valeur| v["Modifier le JSON de data/<br/>puis lancer les tests"]
    q -->|une règle qui revient à chaque cycle| c["9.1 Système de cycle"]
    q -->|un moteur appelé par un événement| s["9.2 Scène"]
    q -->|un hasard| r["9.3 Tirage"]
    q -->|un champ dans un fichier| d["9.4 Donnée"]
    q -->|une trace| e["9.5 Événement"]
    c --> e
    s --> e
    r --> e
```

Avant tout code : la règle est-elle actée et le GO donné ? Sinon, elle ne se code pas.

## 9.1 Ajouter un système de cycle

1. Créer un dossier dans `src/SpaceOpera.Core`, un par domaine.
2. Écrire une classe qui réalise `ICycleSystem`.
3. Lire et modifier `World`, écrire au journal, lever une interruption si la joueuse doit être prévenue.
4. L'ajouter à sa place dans `StrategicLoop.Systems`. L'ordre se décide : il change les résultats.
5. L'essayer seul avec `Bench strategy --system`, puis dans la boucle.

```csharp
public sealed class RepairSystem(World world) : ICycleSystem
{
    public string Name => "Repair";

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        foreach (var ship in world.Ships.OrderBy(s => s.Id))
        {
            // la règle, puis l'événement qui en garde la trace
        }
    }
}
```

Cet exemple est fictif. Un système ne garde pas d'état qui changerait la suite de la partie : cet état va dans `World`, sinon une partie reprise diverge.

## 9.2 Ajouter une scène

```mermaid
flowchart LR
    a["Entrée et sortie :<br/>SceneInput, SceneOutput"] --> b["Classe IScene :<br/>Prepare, Play, Apply"]
    b --> c["Ligne dans<br/>data/scenes.json"]
    c --> d["Scène passée à<br/>StrategicLoop.Create"]
    d --> e["Entrée dans Bench"]
    e --> f["Test avec un faux moteur"]
```

- `Prepare` copie, `Play` ne touche pas à `World`, `Apply` est la seule à écrire.
- `Touches` déclare chaque objet que la sortie modifie. Un oubli ne se voit pas.
- Si le moteur vit hors de `Core`, `Core` déclare une interface, comme `INavalEngine`.
- `scenes.json` n'accepte que les types de `InterruptKind.Decided`. Un type déclaré ailleurs, comme `province-founded`, y est refusé.

## 9.3 Ajouter un tirage

1. Ajouter une valeur à la fin de `DrawPurpose`, avec un numéro neuf.
2. Choisir une clé qui n'arrive qu'une fois : moment, acteur, rang.
3. Appeler `Rng`, ou `RngStream` si l'acteur tire plusieurs fois.
4. Écrire le résultat au journal.

Ne jamais renuméroter ni réutiliser une valeur : toutes les parties changeraient.

## 9.4 Ajouter une donnée

1. Ajouter le champ au fichier JSON et au `record` de définition.
2. Le lire dans le chargeur du fichier. `CatalogLoader` lit les effets un par un, donc un effet nouveau demande une ligne.
3. Le vérifier, avec un message qui nomme l'objet fautif.
4. Tester une valeur juste et une valeur fausse.

Pour un champ de l'état de partie, ajouter aussi un cas au test de sauvegarde et de reprise.

## 9.5 Ajouter un événement

1. Appeler `journal.Add` avec la phase, le type, la source, la cible et la cause.
2. En bataille, classer le type dans la table de `Disclosure`. Sinon il reste caché à la joueuse, et [`DisclosureTests`](../../tests/SpaceOpera.Tests/DisclosureTests.cs) échoue s'il apparaît dans un scénario du catalogue.
3. Dans la boucle, ajouter un cas à `ReportSystem` si une ministre doit le rapporter. Un événement sans cas n'est pas rapporté, et rien ne le signale.

Le sens de `Source`, de `Target` et de `Values` dépend du type d'événement. Il se lit à l'endroit qui l'écrit.

## 9.6 Chercher un bogue

```mermaid
flowchart TD
    a["Noter la situation,<br/>la graine et les ordres"] --> b["Rejouer : même résultat ?"]
    b -->|non| c["Bogue de déterminisme :<br/>ordre de parcours, clé, état caché"]
    b -->|oui| d["Lire le journal,<br/>remonter les causes"]
    d --> e["Isoler dans Bench<br/>ou dans un test"]
    e --> f["Corriger, garder le test"]
    c --> e
```

```sh
dotnet run --project src/SpaceOpera.Runner -- journal duel.patrouille-escorte 42     # le journal d'une bataille
dotnet run --project src/SpaceOpera.Runner -- chronicle duel.patrouille-escorte 42 --nation 0,1   # le récit des choix de l'IA
dotnet test Torpeur.slnx --filter MarketTests                                        # une seule famille de tests
```

## 9.7 Avant de demander une fusion

- `dotnet test Torpeur.slnx` passe, sans avertissement de compilation.
- Le code est en anglais, les commentaires et la documentation en français.
- Chaque règle cite son numéro de décision.
- Les pages concernées de cette documentation sont à jour, diagrammes compris.

## Petit lexique technique

| Terme | Sens dans ce dépôt |
|---|---|
| Boîte noire | Un morceau dont on ne connaît que l'entrée et la sortie |
| Contrat | Les types échangés entre deux morceaux du code |
| Empreinte | Résumé SHA-256 d'un journal : deux empreintes égales, deux parties identiques |
| Graine | Le nombre dont découlent tous les tirages d'une partie |
| Instantané | L'état lu par toutes les scènes d'un cycle, avant qu'aucune n'écrive |
| Interruption | Un fait qui arrête le pas de décision en fin de cycle |
| Inversion de dépendance | Le cœur déclare ce dont il a besoin, un autre projet le fournit |
| Orchestrateur | La classe qui enchaîne l'horloge et les scènes |
| Système de cycle | Une règle rejouée à chaque cycle |
