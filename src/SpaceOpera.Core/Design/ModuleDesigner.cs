namespace SpaceOpera.Core.Design;

/// <summary>
/// Modèle de module conçu par l'ingénieur : famille, taille (emplacements), position des curseurs,
/// portée cible pour le senseur et le brouilleur (n° 861), niveau technologique. <see cref="Sliders"/> : cran de chaque curseur,
/// de −2 à +2 pour un axe (n° 961), indice dans <see cref="DesignSlider.Steps"/> sinon.
/// Le plan porte aussi la date, le lieu (planète ou système) et le responsable (personnage) de la conception (JB, 13/12) ;
/// en texte libre tant que le calendrier, les lieux et les personnages n'existent pas dans le code.
/// </summary>
public sealed record ModuleDesign(
    string FamilyId,
    string Name,
    int Size,
    IReadOnlyDictionary<string, int> Sliders,
    double? TargetRange = null,
    int Level = 1,
    string? Designer = null,
    string? Place = null,
    string? Date = null,
    IReadOnlyDictionary<string, int>? Dimensions = null,
    string? Resource = null)
{
}

/// <summary>Ligne de la fiche : valeur par emplacement, total, champ de recherche ; valeurs nulles = encore à fixer.</summary>
public sealed record SheetLine(DesignProperty Property, double? PerSlot, double? Total);

/// <summary>Bande verte, jaune, rouge (n° 861) : puissance effective à 50 %, 100 % et 200 % de la portée cible.</summary>
public sealed record RangeBand(double Short, double Nominal, double Long, double ShortPower, double NominalPower, double LongPower);

/// <summary>
/// Contenu d'un module logistique (n° 864, 874) : ressource choisie, capacité utile (null = à fixer), chance de survie à un
/// masse pleine, contenu volatil. La sécurité du réservoir et du Rack a fusionné dans la redondance commune (n° 1055).
/// </summary>
public sealed record StorageSheet(string Resource, double? Capacity, double FullMass, bool Volatile = false);

/// <summary>
/// Fiche calculée d'un modèle : ce que l'IHM de consultation et l'aperçu de conception affichent.
/// <see cref="ProtectionCells"/> : cases ajoutées par la protection (n° 1058, 1065), qui sont aussi la redondance du module.
/// </summary>
public sealed record ModuleSheet(
    ModuleFamilyDef Family,
    ModuleDesign Design,
    IReadOnlyList<SheetLine> Lines,
    int Sailors,
    int Specialists,
    RangeBand? Band,
    StorageSheet? Storage,
    IReadOnlyList<string> Issues,
    int ProtectionCells = 0)
{
    /// <summary>Cases du module : emplacements de la conception plus cases de protection.</summary>
    public int Cells => Design.Size + ProtectionCells;
    public SheetLine? Line(string property) => Lines.FirstOrDefault(l => l.Property.Id == property);
    public int Crew => Sailors + Specialists;
}

/// <summary>
/// Calcul de la fiche d'un module à partir de sa famille et de sa conception (onglet « Modules navals ») :
/// valeur par emplacement → rendement d'échelle → curseurs (pourcentages cumulés, bornés à 0) → total.
/// Calcul pur et déterministe. Les modèles homologués (module-models.json) sont compilés vers le moteur par
/// SpaceOpera.Data.ModuleCompiler pour les familles branchées ; les autres restent au catalogue de niveau 1 (components.json).
/// </summary>
public static class ModuleDesigner
{
    /// <summary>Curseur commun à toutes les familles : axe manuel ↔ automatisé (n° 961, 972 : ±25/50 % d'équipage).</summary>
    public const string Automation = "automation";
    /// <summary>
    /// Dimension commune à tous les modules (n° 1058, 1065, 1066) : 0, 25, 50, 75 ou 100 % de redondance, 0 % par défaut.
    /// Elle se paie en cases ajoutées (part des emplacements arrondie à l'inférieur), avec la masse et les points en
    /// proportion, sans toucher à la capacité : 4 cases à 25 % = 5 cases dont 1 encaissée. Remplace la sécurité (n° 1055).
    /// </summary>
    public const string Protection = "protection";
    public static readonly IReadOnlyList<int> ProtectionPercents = [0, 25, 50, 75, 100];
    /// <summary>Valeur de X au cran léger et au cran lourd (n° 970 : 25 et 50, même table pour tous les curseurs, à équilibrer).</summary>
    public static readonly IReadOnlyList<int> Notches = [25, 50];

    private static readonly DesignDimension ProtectionDimension = new(Protection, "Protection", 0, ProtectionPercents.Count - 1, 0,
        Note: "Cases ajoutées au module, avec masse et points en proportion ; elles sont encaissées sans perte de fonction (n° 1058, 1065, 1066)",
        Options: ProtectionPercents.Select(p => $"{p} %").ToArray());

    /// <summary>Dimensions de la famille, suivies de la protection commune ; les dotations terrestres n'en ont pas (n° 1058, réservée aux modules).</summary>
    public static IReadOnlyList<DesignDimension> DimensionsOf(ModuleFamilyDef family) =>
        family.Ground ? family.Dimensions ?? [] : [.. family.Dimensions ?? [], ProtectionDimension];

    /// <summary>Cases de protection d'une conception : part des emplacements, arrondie à l'inférieur (n° 1053, 1065).</summary>
    public static int ProtectionCellsOf(ModuleDesign design)
    {
        int index = Math.Clamp(Dimension(ProtectionDimension, design), 0, ProtectionPercents.Count - 1);
        return design.Size * ProtectionPercents[index] / 100;
    }
    public const int MaxSize = 12;

    public static ModuleDesign Default(ModuleFamilyDef family)
    {
        var design = new ModuleDesign(family.Id, family.Label, 1, new SortedDictionary<string, int>(StringComparer.Ordinal), family.TargetRange);
        return design with { Size = Math.Max(1, MinSizeOf(family, design)) };
    }

    /// <summary>Valeur d'une dimension, ou sa valeur par défaut.</summary>
    public static int Dimension(DesignDimension dimension, ModuleDesign design) =>
        design.Dimensions is { } d && d.TryGetValue(dimension.Id, out int v) ? v : dimension.Default;

    /// <summary>Libellé de l'option retenue d'une dimension à options, sinon null.</summary>
    public static string? OptionLabel(DesignDimension dimension, ModuleDesign design) =>
        dimension.Options is { Count: > 0 } o ? o[Math.Clamp(Dimension(dimension, design), 0, o.Count - 1)] : null;

    private static Dictionary<string, double> DimensionValues(ModuleFamilyDef family, ModuleDesign design)
    {
        var vars = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var dim in DimensionsOf(family))
        {
            int value = Math.Clamp(Dimension(dim, design), dim.Min, dim.Max);
            vars[dim.Id] = value;
            for (int i = 0; i < (dim.Options?.Count ?? 0); i++) vars[dim.OptionVariable(i)] = i == value ? 1 : 0;
        }
        return vars;
    }

    /// <summary>Taille minimale imposée par les dimensions (canon, n° 890).</summary>
    public static int MinSizeOf(ModuleFamilyDef family, ModuleDesign design) =>
        family.MinSize is { } f ? (int)Math.Ceiling(Formula.Evaluate(f, DimensionValues(family, design))) : 1;

    /// <summary>Variable de formule qui vaut le cran du curseur (−2 à +2 pour un axe).</summary>
    public static string NotchVariable(string sliderId) => "n_" + sliderId;

    /// <summary>Cran choisi, ou le cran central par défaut (n° 972 : neutre d'un axe, 25 % de sécurité).</summary>
    public static int Notch(DesignSlider slider, ModuleDesign design) =>
        design.Sliders.TryGetValue(slider.Id, out int n) ? n : slider.Steps is { } st ? st.Count / 2 : 0;

    /// <summary>Crans permis : −2 à +2 pour un axe, 0 à n − 1 pour une liste.</summary>
    public static (int Min, int Max) Range(DesignSlider slider) => slider.Steps is { } st ? (0, st.Count - 1) : (-2, 2);

    /// <summary>Valeur X d'un cran (n° 961) ; les 5 crans sont des choix de conception ouverts dès le niveau 1 ; la technologie n'agit que sur les valeurs de base (n° 971).</summary>
    public static int X(DesignSlider slider, int notch)
    {
        var (min, max) = Range(slider);
        notch = Math.Clamp(notch, min, max);
        if (slider.Steps is { } st) return st[notch];
        return notch == 0 ? 0 : Math.Sign(notch) * Notches[Math.Abs(notch) - 1];
    }

    /// <summary>Ressource retenue d'un module de stockage (n° 863, 1026) : celle de la conception, ou la première permise.</summary>
    public static StorageChoice? ChosenResource(ModuleFamilyDef family, ModuleDesign design) =>
        family.Storage?.Choices is { Count: > 0 } choices
            ? choices.FirstOrDefault(c => c.Resource == design.Resource) ?? choices[0]
            : null;

    /// <summary>Curseurs de la famille, suivis des curseurs communs (sécurité pour la logistique, automatisation).</summary>
    public static IReadOnlyList<DesignSlider> SlidersOf(ModuleFamilyDef family)
    {
        var list = new List<DesignSlider>(family.Sliders);
        if (family.Ground)
            list.Add(new DesignSlider(Automation, "Encadrement", [new SliderEffect("defense", 1), new SliderEffect("cohesion", 1)], Minus: "soldats", Plus: "experts",
                Note: "Plus d'experts : meilleure Défense et meilleure Cohésion, coût plus élevé, recrutement en strate moyenne (n° 1106)"));
        else
            list.Add(new DesignSlider(Automation, "Automatisation", [], Minus: "manuel", Plus: "automatisation",
                Note: "Automatisé : équipage −X %, part de spécialistes 50 + X ÷ 2. Manuel : équipage +X %, en marins"));
        return list;
    }

    public static ModuleSheet Compute(ModuleFamilyDef family, ModuleDesign design)
    {
        var issues = new List<string>();
        int size = design.Size;
        if (size < 1 || size > MaxSize) issues.Add($"Taille hors bornes : {size} (1 à {MaxSize})");
        size = Math.Clamp(size, 1, MaxSize);
        var sliders = SlidersOf(family);
        var vars = DimensionValues(family, design);
        foreach (var dim in DimensionsOf(family))
        {
            int value = Dimension(dim, design);
            if (value < dim.Min || value > dim.Max) issues.Add($"{dim.Label} : {value} hors bornes ({dim.Min} à {dim.Max})");
        }
        int minSize = MinSizeOf(family, design);
        if (size < minSize) issues.Add($"Taille insuffisante : {size} emplacement(s) pour {minSize} requis");
        vars["size"] = size;
        // Cran de chaque curseur, lisible par les formules et les contrôles (portée de l'artillerie, n° 1129).
        foreach (var slider in sliders) vars[NotchVariable(slider.Id)] = Math.Clamp(Notch(slider, design), Range(slider).Min, Range(slider).Max);
        foreach (var (id, value) in design.Sliders.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var slider = sliders.FirstOrDefault(s => s.Id == id);
            if (slider is null) { issues.Add($"Curseur inconnu : {id}"); continue; }
            var (min, max) = Range(slider);
            if (value < min || value > max) issues.Add($"{slider.Label} : cran {value} hors bornes ({min} à {max})");
        }

        int protection = family.Ground ? 0 : ProtectionCellsOf(design with { Size = size });

        // Pourcentages cumulés des curseurs, par propriété.
        var percent = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var slider in sliders)
        {
            int x = X(slider, Notch(slider, design));
            foreach (var e in slider.Effects)
                percent[e.Property] = percent.GetValueOrDefault(e.Property) + e.Percent * x;
        }
        foreach (var dim in DimensionsOf(family))
            foreach (var e in dim.Effects ?? [])
                percent[e.Property] = percent.GetValueOrDefault(e.Property) + e.Percent * vars[dim.Id];
        var chosen = ChosenResource(family, design);
        if (design.Resource is { } wanted && family.Storage is { } storageRule
            && (storageRule.Choices is { Count: > 0 } ch ? ch.All(c => c.Resource != wanted) : storageRule.Resource != wanted))
            issues.Add($"Ressource non permise : {wanted}");
        foreach (var check in family.Checks ?? [])
            if (Formula.Evaluate(check.Formula, vars) < 0) issues.Add(check.Message);

        // Propriétés dans l'ordre de la fiche : base (valeur par emplacement ou formule), échelle, curseurs, total.
        var perSlot = new Dictionary<string, double?>(StringComparer.Ordinal);
        var lines = new List<SheetLine>();
        foreach (var p in family.Properties)
        {
            double? slot;
            if (p.SameAs is { } src) slot = perSlot.GetValueOrDefault(src) * p.Factor;
            else
            {
                double? v = p.Formula is { } f ? Formula.Evaluate(f, vars)
                    : p.Id == "capacity" && chosen is not null ? chosen.PerSlot : p.PerSlot;
                if (v is { } baseValue)
                {
                    foreach (var rule in family.Scale.Where(r => r.Properties.Contains(p.Id)))
                    {
                        double bonus = Math.Min(rule.Cap, Math.Max(0, size - rule.From) * rule.Step);
                        baseValue = rule.Kind == ScaleKind.Flat ? baseValue + bonus : baseValue * (1 + bonus / 100);
                    }
                    v = Math.Max(0, baseValue * (1 + percent.GetValueOrDefault(p.Id) / 100));
                }
                slot = v;
            }
            perSlot[p.Id] = slot;
            double? total = slot is { } s ? (p.Aggregate == Aggregate.Sum ? s * size : s) : null;
            // Protection (n° 1065) : la masse suit les cases ajoutées ; capacité et autres propriétés inchangées.
            if (p.Id == "mass" && protection > 0 && total is { } m) total = m * (size + protection) / size;
            if (total is { } t) vars[p.Id] = t;
            lines.Add(new SheetLine(p, p.Aggregate == Aggregate.Sum ? slot : null, total));
        }

        // Automatisation, axe manuel ↔ automatisé (n° 961, 972). Automatisé : équipage × (100 − X) ÷ 100 arrondi au
        // supérieur, part de spécialistes 50 + X ÷ 2 (n° 798). Manuel : équipage × (100 + X) ÷ 100, le surplus en marins.
        // Neutre : l'équipage de la fiche, qui peut n'avoir que des marins (Retenu CODE).
        var autoSlider = sliders.First(sl => sl.Id == Automation);
        int auto = X(autoSlider, Notch(autoSlider, design));
        int baseCrew = (family.Sailors + family.Specialists) * size;
        int crew = (int)Math.Ceiling(baseCrew * (100 - auto) / 100.0);
        int specialists = auto <= 0 ? family.Specialists * size : (int)Math.Ceiling(crew * (50 + auto / 2.0) / 100.0);
        if (family.Ground)
        {
            // Encadrement (n° 1106) : effectif inchangé, experts × (100 + X) ÷ 100, le reste en soldats (Retenu CODE).
            // Effectif réglé par une dimension (hommes par véhicule, n° 1121) : experts au prorata (Retenu CODE).
            int fileCrew = baseCrew;
            if (family.Crew is { } crewFormula)
                crew = baseCrew = (int)Math.Round(Formula.Evaluate(crewFormula, vars) * size, MidpointRounding.AwayFromZero);
            else crew = baseCrew;
            double experts = fileCrew == 0 ? 0 : family.Specialists * size * (double)baseCrew / fileCrew;
            specialists = (int)Math.Round(experts * (100 + auto) / 100.0, MidpointRounding.AwayFromZero);
        }
        specialists = Math.Min(crew, specialists);

        RangeBand? band = null;
        if (design.TargetRange is { } r && lines.FirstOrDefault(l => l.Property.Id == "power")?.Total is { } power)
            band = new RangeBand(r / 2, r, r * 2, power * 2, power, power / 2); // puissance × portée ÷ distance (n° 835)

        StorageSheet? storage = null;
        if (family.Storage is { } st && lines.Any(l => l.Property.Id == "capacity"))
        {
            double? capacity = lines.First(l => l.Property.Id == "capacity").Total;
            double emptyMass = lines.FirstOrDefault(l => l.Property.Id == "mass")?.Total ?? 0;
            double fill = chosen?.FillMassPer ?? st.FillMassPer;
            double full = emptyMass + (fill > 0 && capacity is { } cap ? cap / fill : 0);
            storage = new StorageSheet(chosen?.Resource ?? st.Resource, capacity, full, chosen?.Volatile ?? false);
        }

        return new ModuleSheet(family, design with { Size = size }, lines, crew - specialists, specialists, band, storage, issues, protection);
    }
}
