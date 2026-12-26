# 7. Données

## En bref

Le dossier [`data/`](../../data) contient tout ce que l'équilibrage peut changer. `SpaceOpera.Data` lit ces fichiers, les vérifie, et rend des objets que le cœur utilise. Une donnée fausse arrête le chargement et donne la liste des fautes trouvées, pas seulement la première.

## Définitions et situations

| | Définitions | Situations |
|---|---|---|
| Dossier | `data/*.json` | `data/situations/*.json` |
| Répond à | Qu'est-ce qui existe ? | Où en est la partie ? |
| Change pendant une partie | Non | Oui |
| Objet C# | `Catalog`, `BuildingDef`, `GenerationRules`, `MarketRules`, `SceneRoutes` | `World` |
| Exemple | la fiche d'un croiseur | le croiseur n° 12, deux cases en moins |

Une situation ne recopie jamais une définition : elle la cite par son identifiant.

## Du fichier à l'objet

```mermaid
flowchart LR
    subgraph defs["data/"]
        combat["components, designs, weapons,<br/>missiles, parasites, doctrines,<br/>plans, scenarios, glossary.fr"]
        modules["module-families<br/>module-models"]
        buildings["buildings"]
        generation["generation"]
        market["market"]
        routes["scenes"]
        trials["trials"]
        situations["situations/*"]
        pictos["ui-pictos"]
    end
    subgraph data["SpaceOpera.Data"]
        cl["CatalogLoader"]
        mc["ModuleCompiler"]
        bl["BuildingLoader"]
        gl["GenerationLoader"]
        ml["MarketRulesLoader"]
        rl["SceneRoutesLoader"]
        sl["SituationLoader"]
    end
    combat --> cl
    modules --> cl
    cl --> mc
    cl --> catalog(["Catalog"])
    buildings --> bl --> bd(["BuildingDef"])
    generation --> gl --> gr(["GenerationRules"])
    market --> ml --> mr(["MarketRules"])
    routes --> rl --> sr(["SceneRoutes"])
    situations --> sl --> world(["World"])
    pictos --> ui["SpaceOpera.Ui<br/>les lit seul"]
    trials --> bench["SpaceOpera.Bench<br/>le lit seul"]
```

## Charger le catalogue

```mermaid
sequenceDiagram
    participant A as Application
    participant L as CatalogLoader
    participant M as ModuleCompiler
    participant V as Validateurs
    A->>L: LoadFromDirectory("data")
    L->>L: lit chaque fichier JSON
    L->>M: compile les modèles de modules
    M-->>L: ComponentDef et WeaponDef
    L->>V: DesignValidator, ScenarioBuilder.Validate
    V-->>L: liste de fautes
    alt aucune faute
        L-->>A: Catalog
    else au moins une
        L-->>A: CatalogException avec toute la liste
    end
```

Exception à la liste complète : un fichier mal formé, ou un modèle de module impossible, arrête la lecture tout de suite.

Les validateurs vérifient par exemple qu'un secteur ne déborde pas de ses cases, qu'une arme citée existe, que son montage convient au secteur, que les parasites tiennent dans les baies, et que l'équipage ne dépasse pas la capacité du pont.

`SituationLoader` suit le même chemin avec [`SituationValidator`](../../src/SpaceOpera.Data/SituationValidator.cs).

## Le modèle d'un vaisseau

```mermaid
classDiagram
    class Catalog {
        +Components
        +Designs
        +Weapons
        +Doctrines
        +Scenarios
        +Plans
    }
    class ShipDesign {
        +string Id
        +HullCategory Hull
        +WeaponFamily? Favored
        +int Cells
    }
    class SectorLayout {
        +int Cells
        +int Armor
    }
    class ComponentPlacement {
        +string ComponentId
        +int Count
        +Mount? Mount
    }
    class ComponentDef {
        +string Id
        +int Volume
        +Effects
    }
    class WeaponDef {
        +string Id
        +WeaponFamily Family
        +int ShieldDisruption
        +int Penetration
        +int HullDestruction
        +double Range
    }
    Catalog *-- "0..*" ShipDesign
    Catalog *-- "0..*" ComponentDef
    Catalog *-- "0..*" WeaponDef
    ShipDesign *-- "1..*" SectorLayout : par secteur
    SectorLayout *-- "0..*" ComponentPlacement
    ComponentPlacement ..> ComponentDef : ComponentId
    ComponentDef ..> WeaponDef : WeaponMount.WeaponId
```

Un modèle ne stocke que des choix de conception (n° 78). Masse, équipage et points se calculent dans [`DesignStats`](../../src/SpaceOpera.Data/DesignStats.cs) : une valeur calculée ne peut donc pas contredire le modèle.

## De la famille de modules au composant

Une famille décrit comment un module évolue avec sa taille et les réglages de l'ingénieure. Un modèle est une conception précise de cette famille.

```mermaid
flowchart LR
    family["ModuleFamilyDef<br/>module-families.json"] --> designer["ModuleDesigner.Compute<br/>Core.Design"]
    model["ModuleModel<br/>module-models.json"] --> designer
    designer --> sheet["ModuleSheet<br/>la fiche de l'atelier"]
    sheet --> compiler["ModuleCompiler.Compile<br/>Data"]
    compiler --> component["ComponentDef<br/>pour le moteur naval"]
    compiler -->|canon, rayon| weapon["WeaponDef"]
```

La fiche vue dans l'atelier et le composant joué en bataille viennent du même calcul. Les familles que le moteur ne sait pas encore jouer sont absentes de `ModuleCompiler.Supported`. Les modèles de vaisseaux de `designs.json` emploient encore les composants écrits à la main dans `components.json`.

## Essayer

```sh
dotnet run --project src/SpaceOpera.Runner -- designs              # caractéristiques calculées
dotnet run --project src/SpaceOpera.Runner -- models               # modèles de modules compilés
dotnet run --project src/SpaceOpera.Runner -- situation tranche2   # une situation, validée
```
