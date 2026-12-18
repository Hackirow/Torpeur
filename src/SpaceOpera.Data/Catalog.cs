namespace SpaceOpera.Data;

using SpaceOpera.Core.Definitions;

/// <summary>Ensemble des définitions chargées et validées.</summary>
public sealed class Catalog
{
    public required IReadOnlyDictionary<string, ComponentDef> Components { get; init; }
    public required IReadOnlyDictionary<string, ShipDesign> Designs { get; init; }
    public IReadOnlyDictionary<string, WeaponDef> Weapons { get; init; } = new Dictionary<string, WeaponDef>();
    public IReadOnlyDictionary<string, MissileDef> Missiles { get; init; } = new Dictionary<string, MissileDef>();
    public IReadOnlyDictionary<string, ParasiteDef> Parasites { get; init; } = new Dictionary<string, ParasiteDef>();
    public IReadOnlyDictionary<string, Doctrine> Doctrines { get; init; } = new Dictionary<string, Doctrine>();
    public IReadOnlyDictionary<string, ScenarioDef> Scenarios { get; init; } = new Dictionary<string, ScenarioDef>();
    /// <summary>Plans types (plans.json, n° 728).</summary>
    public IReadOnlyDictionary<string, Core.Plans.PlanDef> Plans { get; init; } = new Dictionary<string, Core.Plans.PlanDef>();

    /// <summary>Définitions en jeu pour les infobulles (glossary.fr.json, n° 882), par clé.</summary>
    public IReadOnlyDictionary<string, GlossaryTerm> Glossary { get; init; } = new Dictionary<string, GlossaryTerm>();
    /// <summary>Familles de modules revues, pour les IHM de consultation et de conception (onglet « Modules navals »).</summary>
    public Core.Design.ModuleFamilies ModuleFamilies { get; init; } = Core.Design.ModuleFamilies.Empty;
    /// <summary>Modèles homologués compilés depuis les familles revues (module-models.json), déjà versés dans <see cref="Components"/>.</summary>
    public IReadOnlyDictionary<string, CompiledModel> ModuleModels { get; init; } = new SortedDictionary<string, CompiledModel>(StringComparer.Ordinal);

    /// <summary>Définition d'une clé, ou null si le glossaire ne l'a pas.</summary>
    public GlossaryTerm? Term(string key) => Glossary.GetValueOrDefault(key);

    public Core.Plans.PlanDef Plan(string id) =>
        Plans.TryGetValue(id, out var p) ? p : throw new KeyNotFoundException($"Plan inconnu : {id}");

    public ScenarioDef Scenario(string id) =>
        Scenarios.TryGetValue(id, out var s) ? s : throw new KeyNotFoundException($"Scénario inconnu : {id}");

    public ComponentDef Component(string id) =>
        Components.TryGetValue(id, out var m) ? m : throw new KeyNotFoundException($"Composant inconnu : {id}");

    public WeaponDef Weapon(string id) =>
        Weapons.TryGetValue(id, out var w) ? w : throw new KeyNotFoundException($"Arme inconnue : {id}");

    public MissileDef Missile(string id) =>
        Missiles.TryGetValue(id, out var m) ? m : throw new KeyNotFoundException($"Missile inconnu : {id}");

    /// <summary>Doctrine par identifiant ; la doctrine standard du code si le catalogue n'en a pas.</summary>
    public Doctrine Doctrine(string id) =>
        Doctrines.TryGetValue(id, out var d) ? d
        : id == Core.Definitions.Doctrine.Standard.Id ? Core.Definitions.Doctrine.Standard
        : throw new KeyNotFoundException($"Doctrine inconnue : {id}");

    public ParasiteDef Parasite(string id) =>
        Parasites.TryGetValue(id, out var p) ? p : throw new KeyNotFoundException($"Parasite inconnu : {id}");
}
