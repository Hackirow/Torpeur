namespace SpaceOpera.Core.Design;

/// <summary>
/// Agrégation d'une propriété sur la taille du module (n° 789) : <see cref="Sum"/> = valeur par emplacement × taille
/// (puissance, masse) ; <see cref="Rate"/> = taux qui ne s'additionne pas (indice de risque, précision de base).
/// </summary>
public enum Aggregate { Sum, Rate }

/// <summary>Règle d'échelle (n° 791, 797, 804) : <see cref="Flat"/> ajoute <c>Step</c> par emplacement, <see cref="Percent"/> ajoute <c>Step</c> %.</summary>
public enum ScaleKind { Flat, Percent }

/// <summary>
/// Propriété d'une famille de modules, telle que la fiche de l'onglet « Modules navals » la donne.
/// <see cref="PerSlot"/> nul = valeur encore à fixer : l'IHM l'affiche comme telle, sans l'inventer.
/// <see cref="SameAs"/> : la propriété recopie une autre (signature du senseur = sa puissance, n° 836).
/// </summary>
public sealed record DesignProperty(
    string Id,
    string Label,
    string? Unit = null,
    double? PerSlot = null,
    string? Field = null,
    Aggregate Aggregate = Aggregate.Sum,
    string? SameAs = null,
    string? Note = null);

/// <summary>Effet d'un curseur : <see cref="Percent"/> % de la propriété par point de curseur (n° 798).</summary>
public sealed record SliderEffect(string Property, double Percent);

/// <summary>
/// Curseur de conception (n° 792, 798) : de 0 à <see cref="Max"/>, plafonné à <see cref="Level1Max"/> au niveau 1.
/// <see cref="Provisional"/> : ratio repris par analogie, à confirmer par GAMEPLAY.
/// </summary>
public sealed record DesignSlider(
    string Id,
    string Label,
    IReadOnlyList<SliderEffect> Effects,
    int Max = 100,
    int Level1Max = 50,
    bool Provisional = false,
    string? Note = null);

/// <summary>Rendement d'échelle : <see cref="Step"/> par emplacement au-delà du <see cref="From"/>-ième, jusqu'à <see cref="Cap"/>.</summary>
public sealed record ScaleRule(IReadOnlyList<string> Properties, ScaleKind Kind, int From, double Step, double Cap);

/// <summary>Stockage d'un module logistique (n° 863-878) : ressource, masse ajoutée par unité de contenu.</summary>
public sealed record StorageRule(string Resource, double FillMassPer = 0);

/// <summary>
/// Famille de modules navals (n° 789) : base commune (taille, masse, équipage) plus ses propriétés propres,
/// ses curseurs et son arc (n° 847, 848). <see cref="TargetRange"/> : portée cible de conception (n° 861).
/// </summary>
public sealed record ModuleFamilyDef(
    string Id,
    string Label,
    string Group,
    int Arc,
    IReadOnlyList<string> Sectors,
    int Sailors,
    int Specialists,
    IReadOnlyList<DesignProperty> Properties,
    IReadOnlyList<DesignSlider> Sliders,
    IReadOnlyList<ScaleRule> Scale,
    double? TargetRange,
    StorageRule? Storage,
    string Decisions,
    string? GlossaryKey = null)
{
    public DesignProperty? Property(string id) => Properties.FirstOrDefault(p => p.Id == id);
}

/// <summary>Famille de l'IHM (énergie et mobilité, détection et protection…) : <see cref="Ready"/> = revue bouclée et codée.</summary>
public sealed record ModuleGroupDef(string Id, string Label, bool Ready);

/// <summary>Catalogue des familles, dans l'ordre de la revue.</summary>
public sealed record ModuleFamilies(IReadOnlyList<ModuleGroupDef> Groups, IReadOnlyList<ModuleFamilyDef> Families)
{
    public static readonly ModuleFamilies Empty = new([], []);

    public ModuleFamilyDef Family(string id) =>
        Families.FirstOrDefault(f => f.Id == id) ?? throw new KeyNotFoundException($"Famille de modules inconnue : {id}");
}
