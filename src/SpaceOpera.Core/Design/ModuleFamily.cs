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
/// <see cref="SameAs"/> : la propriété recopie une autre, × <see cref="Factor"/> (signature du senseur = sa puissance,
/// n° 836 ; du générateur = production ÷ 10, n° 964). <see cref="Formula"/> : valeur calculée (<see cref="Design.Formula"/>)
/// à partir des dimensions, de la taille (<c>size</c>) et des totaux des propriétés précédentes ; par emplacement si
/// <see cref="Aggregate.Sum"/>, telle quelle si <see cref="Aggregate.Rate"/>.
/// </summary>
public sealed record DesignProperty(
    string Id,
    string Label,
    string? Unit = null,
    double? PerSlot = null,
    string? Field = null,
    Aggregate Aggregate = Aggregate.Sum,
    string? SameAs = null,
    string? Note = null,
    double Factor = 1,
    string? Formula = null);

/// <summary>Effet d'un curseur : <see cref="Percent"/> % de la propriété par point de curseur (n° 798).</summary>
public sealed record SliderEffect(string Property, double Percent);

/// <summary>
/// Curseur de conception à 5 crans (n° 961, remplace le n° 798) : un axe entre deux pôles, lourd <see cref="Minus"/>,
/// léger, neutre (sans effet), léger, lourd <see cref="Plus"/>. Le cran c (−2 à +2) vaut X = signe(c) × <see cref="ModuleDesigner.Notches"/>,
/// appliqué aux effets en pourcentage (pôle plus = effets tels qu'écrits, pôle moins = effets inversés).
/// <see cref="Steps"/> : curseur à sens unique, X lu directement dans la liste (sécurité logistique 0/12/25/37/50).
/// <see cref="Provisional"/> : ratio non encore acté.
/// </summary>
public sealed record DesignSlider(
    string Id,
    string Label,
    IReadOnlyList<SliderEffect> Effects,
    string? Minus = null,
    string? Plus = null,
    IReadOnlyList<int>? Steps = null,
    bool Provisional = false,
    string? Note = null);

/// <summary>
/// Dimension d'un module (n° 973) : tout ce qui n'est pas un curseur, réglé pas à pas (calibre, affûts…). Elle nourrit
/// les formules ; ses <see cref="Effects"/> éventuels donnent <c>Percent</c> % par pas, comme un curseur sans la règle
/// un pour un (générateur, n° 982). <see cref="Unit"/> : libellé du pas (« × 10 % »…).
/// <see cref="Options"/> : dimension à options exclusives (taille des réparations, spécialité du chantier, n° 1041, 1044) ;
/// la valeur est l'indice de l'option retenue, et les formules lisent aussi <c>id_i</c> = 1 pour l'option retenue, 0 sinon.
/// </summary>
public sealed record DesignDimension(
    string Id,
    string Label,
    int Min,
    int Max,
    int Default,
    string? Note = null,
    IReadOnlyList<SliderEffect>? Effects = null,
    string? Minus = null,
    string? Plus = null,
    IReadOnlyList<string>? Options = null)
{
    /// <summary>Nom de la variable de formule qui vaut 1 quand l'option <paramref name="index"/> est retenue.</summary>
    public string OptionVariable(int index) => $"{Id}_{index}";
}

/// <summary>Part d'une répartition (n° 1007) : libellé court et formule du nombre d'emplacements qu'elle occupe.</summary>
public sealed record SplitPart(string Label, string Slots);

/// <summary>Contrainte d'une famille : la formule doit rester positive ou nulle, sinon <see cref="Message"/> (n° 976).</summary>
public sealed record DesignCheck(string Formula, string Message);

/// <summary>Rendement d'échelle : <see cref="Step"/> par emplacement au-delà du <see cref="From"/>-ième, jusqu'à <see cref="Cap"/>.</summary>
public sealed record ScaleRule(IReadOnlyList<string> Properties, ScaleKind Kind, int From, double Step, double Cap);

/// <summary>
/// Stockage d'un module logistique (n° 863-878) : ressource, masse ajoutée par unité de contenu.
/// <see cref="Choices"/> : ressources permises, une seule par modèle, choisie à la conception (n° 863, 1026) ;
/// la première est celle par défaut.
/// </summary>
public sealed record StorageRule(string Resource, double FillMassPer = 0, IReadOnlyList<StorageChoice>? Choices = null);

/// <summary>Ressource permise d'un module de stockage : capacité par emplacement (null = à fixer), masse par unité, contenu volatil.</summary>
public sealed record StorageChoice(string Resource, double? PerSlot, double FillMassPer = 0, bool Volatile = false);

/// <summary>
/// Famille de modules navals (n° 789) : base commune (taille, masse, équipage) plus ses propriétés propres,
/// ses curseurs et son arc (n° 847, 848). <see cref="TargetRange"/> : portée cible de conception (n° 861).
/// <see cref="Dimensions"/> : réglages pas à pas (n° 973) ; <see cref="MinSize"/> : formule de la taille minimale
/// (canon : calibre × affûts ≤ 4 par emplacement, n° 890). <see cref="CrewPending"/> : équipage pas encore chiffré
/// par la revue, affiché « à fixer ». <see cref="Split"/> : répartition des emplacements dessinée en barre partagée ;
/// <see cref="NoComfort"/> : module de logement sans confort (n° 1002, 1007). <see cref="Ground"/> : dotation terrestre
/// (n° 1072, 1108) : valeurs par compagnie, personnel en soldats et experts, curseur commun Encadrement au lieu de
/// l'automatisation (n° 1106). <see cref="Crew"/> : formule de l'effectif hors officiers par emplacement, quand une
/// dimension le règle (cavalerie, hommes par véhicule, n° 1121) ; les experts suivent au prorata.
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
    string? GlossaryKey = null,
    IReadOnlyList<DesignDimension>? Dimensions = null,
    string? MinSize = null,
    IReadOnlyList<DesignCheck>? Checks = null,
    bool CrewPending = false,
    IReadOnlyList<SplitPart>? Split = null,
    bool NoComfort = false,
    bool Ground = false,
    string? Crew = null)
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
