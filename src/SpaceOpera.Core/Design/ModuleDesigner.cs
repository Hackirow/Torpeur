namespace SpaceOpera.Core.Design;

/// <summary>
/// Modèle de module conçu par l'ingénieur : famille, taille (emplacements), position des curseurs,
/// portée cible pour le senseur et le brouilleur (n° 861), niveau technologique (curseurs plafonnés à 50 au niveau 1, n° 798).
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
    string? Date = null)
{
    public int Slider(string id) => Sliders.GetValueOrDefault(id);
}

/// <summary>Ligne de la fiche : valeur par emplacement, total, champ de recherche ; valeurs nulles = encore à fixer.</summary>
public sealed record SheetLine(DesignProperty Property, double? PerSlot, double? Total);

/// <summary>Bande verte, jaune, rouge (n° 861) : puissance effective à 50 %, 100 % et 200 % de la portée cible.</summary>
public sealed record RangeBand(double Short, double Nominal, double Long, double ShortPower, double NominalPower, double LongPower);

/// <summary>Contenu d'un module logistique (n° 864, 874) : capacité utile, chance de survie à un coup au but, masse pleine.</summary>
public sealed record StorageSheet(string Resource, double Capacity, int SurvivalPercent, double FullMass);

/// <summary>Fiche calculée d'un modèle : ce que l'IHM de consultation et l'aperçu de conception affichent.</summary>
public sealed record ModuleSheet(
    ModuleFamilyDef Family,
    ModuleDesign Design,
    IReadOnlyList<SheetLine> Lines,
    int Sailors,
    int Specialists,
    RangeBand? Band,
    StorageSheet? Storage,
    IReadOnlyList<string> Issues)
{
    public SheetLine? Line(string property) => Lines.FirstOrDefault(l => l.Property.Id == property);
    public int Crew => Sailors + Specialists;
}

/// <summary>
/// Calcul de la fiche d'un module à partir de sa famille et de sa conception (onglet « Modules navals ») :
/// valeur par emplacement → rendement d'échelle → curseurs (pourcentages cumulés, bornés à 0) → total.
/// Calcul pur et déterministe, sans effet sur la bataille : le moteur garde le catalogue de niveau 1 (modules.json)
/// tant que les familles revues ne sont pas branchées.
/// </summary>
public static class ModuleDesigner
{
    /// <summary>Curseur commun à toutes les familles (n° 798).</summary>
    public const string Automation = "automation";
    /// <summary>Curseur commun aux modules logistiques (n° 874), de 0 à 50 %.</summary>
    public const string Safety = "safety";
    public const int MaxSize = 12;

    public static ModuleDesign Default(ModuleFamilyDef family) =>
        new(family.Id, family.Label, 1, new SortedDictionary<string, int>(StringComparer.Ordinal), family.TargetRange);

    public static int Cap(DesignSlider slider, int level) => level <= 1 ? Math.Min(slider.Max, slider.Level1Max) : slider.Max;

    /// <summary>Curseurs de la famille, suivis des curseurs communs (sécurité pour la logistique, automatisation).</summary>
    public static IReadOnlyList<DesignSlider> SlidersOf(ModuleFamilyDef family)
    {
        var list = new List<DesignSlider>(family.Sliders);
        if (family.Storage is not null)
            list.Add(new DesignSlider(Safety, "Sécurité", [new SliderEffect("capacity", -1)], Max: 50, Level1Max: 50,
                Note: "Part de capacité sacrifiée ; survie à un coup au but = 2 × sécurité, −10 par emplacement au-delà de 2 (n° 874)"));
        list.Add(new DesignSlider(Automation, "Automatisation", [],
            Note: "Équipage × (100 − X) ÷ 100, arrondi au supérieur ; part de spécialistes 50 + X ÷ 2 (n° 798)"));
        return list;
    }

    public static ModuleSheet Compute(ModuleFamilyDef family, ModuleDesign design)
    {
        var issues = new List<string>();
        int size = design.Size;
        if (size < 1 || size > MaxSize) issues.Add($"Taille hors bornes : {size} (1 à {MaxSize})");
        size = Math.Clamp(size, 1, MaxSize);
        var sliders = SlidersOf(family);
        foreach (var (id, value) in design.Sliders.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var slider = sliders.FirstOrDefault(s => s.Id == id);
            if (slider is null) { issues.Add($"Curseur inconnu : {id}"); continue; }
            int cap = Cap(slider, design.Level);
            if (value < 0 || value > cap) issues.Add($"{slider.Label} : {value} hors bornes (0 à {cap} au niveau {design.Level})");
        }

        // Pourcentages cumulés des curseurs, par propriété.
        var percent = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var slider in sliders)
        {
            int x = Math.Clamp(design.Slider(slider.Id), 0, Cap(slider, design.Level));
            foreach (var e in slider.Effects)
                percent[e.Property] = percent.GetValueOrDefault(e.Property) + e.Percent * x;
        }

        var perSlot = new Dictionary<string, double?>(StringComparer.Ordinal);
        foreach (var p in family.Properties.Where(p => p.SameAs is null))
        {
            double? v = p.PerSlot;
            if (v is { } baseValue)
            {
                foreach (var rule in family.Scale.Where(r => r.Properties.Contains(p.Id)))
                {
                    double bonus = Math.Min(rule.Cap, Math.Max(0, size - rule.From) * rule.Step);
                    baseValue = rule.Kind == ScaleKind.Flat ? baseValue + bonus : baseValue * (1 + bonus / 100);
                }
                v = Math.Max(0, baseValue * (1 + percent.GetValueOrDefault(p.Id) / 100));
            }
            perSlot[p.Id] = v;
        }

        var lines = new List<SheetLine>();
        foreach (var p in family.Properties)
        {
            double? slot = p.SameAs is { } src ? perSlot.GetValueOrDefault(src) : perSlot[p.Id];
            double? total = slot is { } s ? (p.Aggregate == Aggregate.Sum ? s * size : s) : null;
            lines.Add(new SheetLine(p, slot, total));
        }

        // Automatisation (n° 798) : la part de spécialistes ne s'applique qu'au module automatisé (Retenu CODE :
        // sans automatisation, l'équipage reste celui de la fiche, qui peut n'avoir que des marins).
        int auto = Math.Clamp(design.Slider(Automation), 0, 50);
        int baseCrew = (family.Sailors + family.Specialists) * size;
        int crew = (int)Math.Ceiling(baseCrew * (100 - auto) / 100.0);
        int specialists = auto == 0 ? family.Specialists * size : (int)Math.Ceiling(crew * (50 + auto / 2.0) / 100.0);
        specialists = Math.Min(crew, specialists);

        RangeBand? band = null;
        if (design.TargetRange is { } r && lines.FirstOrDefault(l => l.Property.Id == "power")?.Total is { } power)
            band = new RangeBand(r / 2, r, r * 2, power * 2, power, power / 2); // puissance × portée ÷ distance (n° 835)

        StorageSheet? storage = null;
        if (family.Storage is { } st && lines.FirstOrDefault(l => l.Property.Id == "capacity")?.Total is { } capacity)
        {
            int safety = Math.Clamp(design.Slider(Safety), 0, 50);
            int survival = Math.Clamp(2 * safety - 10 * Math.Max(0, size - 2), 0, 100);
            double emptyMass = lines.FirstOrDefault(l => l.Property.Id == "mass")?.Total ?? 0;
            double full = emptyMass + (st.FillMassPer > 0 ? capacity / st.FillMassPer : 0);
            storage = new StorageSheet(st.Resource, capacity, survival, full);
        }

        return new ModuleSheet(family, design with { Size = size }, lines, crew - specialists, specialists, band, storage, issues);
    }
}
