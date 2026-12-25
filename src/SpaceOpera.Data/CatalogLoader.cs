namespace SpaceOpera.Data;

using System.Text.Json;
using SpaceOpera.Core.Definitions;

/// <summary>Chargement des fichiers JSON de définitions. Les effets sont lus explicitement par leur « kind ».</summary>
public static class CatalogLoader
{
    public static Catalog LoadFromDirectory(string directory)
    {
        var modules = new Dictionary<string, ComponentDef>(LoadComponents(File.ReadAllText(Path.Combine(directory, "components.json"))), StringComparer.Ordinal);
        var designs = LoadDesigns(File.ReadAllText(Path.Combine(directory, "designs.json")));
        string weaponsPath = Path.Combine(directory, "weapons.json");
        var weapons = new Dictionary<string, WeaponDef>(
            File.Exists(weaponsPath) ? LoadWeapons(File.ReadAllText(weaponsPath)) : new Dictionary<string, WeaponDef>(), StringComparer.Ordinal);
        string missilesPath = Path.Combine(directory, "missiles.json");
        string parasitesPath = Path.Combine(directory, "parasites.json");
        string doctrinesPath = Path.Combine(directory, "doctrines.json");
        string scenariosPath = Path.Combine(directory, "scenarios.json");
        string plansPath = Path.Combine(directory, "plans.json");
        string glossaryPath = Path.Combine(directory, "glossary.fr.json");
        string familiesPath = Path.Combine(directory, "module-families.json");
        string modelsPath = Path.Combine(directory, "module-models.json");
        var families = File.Exists(familiesPath) ? LoadModuleFamilies(File.ReadAllText(familiesPath)) : Core.Design.ModuleFamilies.Empty;
        var models = File.Exists(modelsPath) ? CompileModels(LoadModuleModels(File.ReadAllText(modelsPath)), families, modules, weapons)
            : new SortedDictionary<string, CompiledModel>(StringComparer.Ordinal);
        var catalog = new Catalog
        {
            Components = modules, Designs = designs, Weapons = weapons,
            Missiles = File.Exists(missilesPath) ? LoadMissiles(File.ReadAllText(missilesPath)) : new Dictionary<string, MissileDef>(),
            Parasites = File.Exists(parasitesPath) ? LoadParasites(File.ReadAllText(parasitesPath)) : new Dictionary<string, ParasiteDef>(),
            Doctrines = File.Exists(doctrinesPath) ? LoadDoctrines(File.ReadAllText(doctrinesPath)) : new Dictionary<string, Doctrine>(),
            Scenarios = File.Exists(scenariosPath) ? LoadScenarios(File.ReadAllText(scenariosPath)) : new Dictionary<string, ScenarioDef>(),
            Plans = File.Exists(plansPath) ? LoadPlans(File.ReadAllText(plansPath)) : new Dictionary<string, Core.Plans.PlanDef>(),
            Glossary = File.Exists(glossaryPath) ? LoadGlossary(File.ReadAllText(glossaryPath)) : new Dictionary<string, GlossaryTerm>(),
            ModuleFamilies = families,
            ModuleModels = models,
        };
        var errors = designs.Values.SelectMany(d => DesignValidator.Validate(d, catalog))
            .Concat(DesignValidator.ValidateReferences(catalog))
            .Concat(catalog.Scenarios.Values.SelectMany(sc => ScenarioBuilder.Validate(sc, catalog)))
            .Concat(catalog.Doctrines.Values.SelectMany(d => d.PlanTypes.Where(id => !catalog.Plans.ContainsKey(id))
                .Select(id => $"{d.Id} : plan type inconnu {id}"))).ToList();
        if (errors.Count > 0) throw new CatalogException(errors);
        return catalog;
    }

    public static IReadOnlyDictionary<string, ComponentDef> LoadComponents(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, ComponentDef>(StringComparer.Ordinal);
        foreach (var m in doc.RootElement.GetProperty("components").EnumerateArray())
        {
            var def = new ComponentDef(
                Id: m.GetProperty("id").GetString()!,
                Volume: m.GetProperty("volume").GetInt32(),
                Mass: m.GetProperty("mass").GetDouble(),
                Crew: m.GetProperty("crew").GetInt32(),
                Points: m.GetProperty("points").GetInt32(),
                Volatile: m.TryGetProperty("volatile", out var v) && v.GetBoolean(),
                Effects: m.GetProperty("effects").EnumerateArray().Select(ReadEffect).ToList(),
                // Redondance (n° 1053, 1058) : cases, 0 sauf mention tant que le coût de la protection n'est pas fixé.
                Redundancy: m.TryGetProperty("redundancy", out var r) ? r.GetInt32() : ComponentDef.RedundancyOf(m.GetProperty("volume").GetInt32()));
            if (!result.TryAdd(def.Id, def)) throw new CatalogException([$"Composant en double : {def.Id}"]);
        }
        return result;
    }

    public static IReadOnlyDictionary<string, Doctrine> LoadDoctrines(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, Doctrine>(StringComparer.Ordinal);
        foreach (var d in doc.RootElement.GetProperty("doctrines").EnumerateArray())
        {
            var order = d.GetProperty("energyPriority").EnumerateArray().Select(e => Enum.Parse<EnergyUse>(e.GetString()!)).ToList();
            var def = new Doctrine(
                Id: d.GetProperty("id").GetString()!,
                EnergyPriority: order,
                InterceptSharePercent: d.GetProperty("interceptSharePercent").GetInt32(),
                RiskAcceptedPercent: d.GetProperty("riskAcceptedPercent").GetInt32(),
                Posture: Enum.Parse<Posture>(d.GetProperty("posture").GetString()!),
                ParasiteEchelons: d.TryGetProperty("parasiteEchelons", out var pe)
                    ? new ParasiteEchelons(pe.GetProperty("aileMax").GetInt32(), pe.GetProperty("escadrilleMax").GetInt32()) : null)
            {
                PlanTypes = d.TryGetProperty("plans", out var pl) ? [.. pl.EnumerateArray().Select(x => x.GetString()!)] : [],
                RayFirePercent = d.TryGetProperty("rayFirePercent", out var rf) ? rf.GetInt32() : 100,
                PivotPercent = d.TryGetProperty("pivotPercent", out var pv) ? pv.GetInt32() : 50,
            };
            var errors = new List<string>();
            if (order.Distinct().Count() != order.Count) errors.Add($"{def.Id} : usage d'énergie en double");
            if (def.InterceptSharePercent is < 0 or > 100) errors.Add($"{def.Id} : part d'interception hors de 0 à 100");
            if (def.RayFirePercent is < 1 or > 100) errors.Add($"{def.Id} : rythme de tir des rayons hors de 1 à 100");
            if (def.PivotPercent is < 1 or > 100) errors.Add($"{def.Id} : instant du pivot hors de 1 à 100");
            if (def.RiskAcceptedPercent is < 0 or > 100) errors.Add($"{def.Id} : risque accepté hors de 0 à 100");
            if (def.ParasiteEchelons is { } e && (e.AileMax < 1 || e.EscadrilleMax <= e.AileMax))
                errors.Add($"{def.Id} : seuils de rangs de parasites invalides");
            if (!result.TryAdd(def.Id, def)) errors.Add($"Doctrine en double : {def.Id}");
            if (errors.Count > 0) throw new CatalogException(errors);
        }
        return result;
    }

    public static IReadOnlyDictionary<string, ScenarioDef> LoadScenarios(string json)
    {
        using var doc = JsonDocument.Parse(json);
        static Core.Geometry.Vec2 Point(JsonElement e) => new(e[0].GetDouble(), e[1].GetDouble());
        static int? OptInt(JsonElement e, string name) =>
            e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
        var result = new Dictionary<string, ScenarioDef>(StringComparer.Ordinal);
        foreach (var s in doc.RootElement.GetProperty("scenarios").EnumerateArray())
        {
            var map = s.GetProperty("map");
            static ScenarioEmergence Zone(JsonElement em) =>
                new(em.GetProperty("side").GetInt32(), Point(em.GetProperty("center")), em.GetProperty("radius").GetDouble());
            // Une zone, ou une liste de zones, une par arrivant (n° 1828).
            var zones = !s.TryGetProperty("emergence", out var em) ? []
                : em.ValueKind == JsonValueKind.Object ? [Zone(em)]
                : em.ValueKind == JsonValueKind.Array ? em.EnumerateArray().Select(Zone).ToList()
                : new List<ScenarioEmergence>();
            ScenarioEmergence? emergence = zones.Count > 0 ? zones[0] : null;
            var squadrons = s.GetProperty("squadrons").EnumerateArray().Select(q => new ScenarioSquadron(
                Id: q.GetProperty("id").GetInt32(),
                Side: q.GetProperty("side").GetInt32(),
                Doctrine: q.TryGetProperty("doctrine", out var d) ? d.GetString()! : Doctrine.Standard.Id,
                Mission: Enum.Parse<Mission>(q.GetProperty("mission").GetString()!),
                Waypoints: q.TryGetProperty("waypoints", out var w) ? w.EnumerateArray().Select(Point).ToList() : [],
                Ships: q.GetProperty("ships").EnumerateArray().Select(sh => new ScenarioShip(
                    sh.GetProperty("design").GetString()!, Point(sh.GetProperty("position")),
                    sh.TryGetProperty("heading", out var h) ? h.GetDouble() : 0)).ToList(),
                Commander: q.TryGetProperty("commander", out var cmd) ? ReadCommander(cmd) : null,
                Echelon: q.TryGetProperty("echelon", out var ech) ? Enum.Parse<NavalEchelon>(ech.GetString()!) : NavalEchelon.Escadre,
                Plan: q.TryGetProperty("plan", out var plan) ? plan.GetString() : null,
                Emission: q.TryGetProperty("emission", out var emission) ? Enum.Parse<Emission>(emission.GetString()!) : Emission.Normal,
                Maneuver: q.TryGetProperty("maneuver", out var man) ? Enum.Parse<Maneuver>(man.GetString()!) : null,
                EngagementRange: q.TryGetProperty("range", out var rng) ? rng.GetInt32() : 0,
                Experience: q.TryGetProperty("experience", out var xp) ? xp.GetInt32() : Core.Battle.CrewExperience.Default)).ToList();
            var def = new ScenarioDef(
                Id: s.GetProperty("id").GetString()!,
                Description: s.TryGetProperty("description", out var desc) ? desc.GetString() ?? "" : "",
                DurationCycles: OptInt(s, "durationCycles") ?? ScenarioDef.MinDurationCycles,
                Seeds: OptInt(s, "seeds") ?? 1000,
                Defender: OptInt(s, "defender"),
                Budget: OptInt(s, "budget"),
                ExitPoints: map.TryGetProperty("exitPoints", out var ex) ? ex.EnumerateArray().Select(Point).ToList() : [],
                ExitRadius: map.TryGetProperty("exitRadius", out var r) ? r.GetDouble() : 20,
                Emergence: emergence,
                Squadrons: squadrons)
            {
                ImpulseLimit = OptInt(s, "impulseLimit"),
                ClutterPercent = OptInt(map, "clutterPercent") ?? 0,
                MoreEmergences = [.. zones.Skip(1)],
                Postures = s.TryGetProperty("postures", out var ps) ? [.. ps.EnumerateArray().Select(p => new ScenarioPosture(
                    p.GetProperty("sides")[0].GetInt32(), p.GetProperty("sides")[1].GetInt32(),
                    Enum.Parse<Core.Battle.SidePosture>(p.GetProperty("posture").GetString()!)))] : [],
                Engagements = s.TryGetProperty("engagement", out var en) ? [.. en.EnumerateArray().Select(x => new ScenarioEngagement(
                    x.GetProperty("side").GetInt32(), Enum.Parse<Core.Battle.EngagementRule>(x.GetProperty("rule").GetString()!)))] : [],
            };
            if (def.ClutterPercent < 0) throw new CatalogException([$"Scénario {def.Id} : clutterPercent négatif"]);
            if (!result.TryAdd(def.Id, def)) throw new CatalogException([$"Scénario en double : {def.Id}"]);
        }
        return result;
    }

    /// <summary>
    /// Plans types (n° 728) : étapes avec brique, points de passage, posture, émission, conditions de passage et d'abandon,
    /// repli et suites. Une condition s'écrit { "kind": "Contact" }, { "kind": "Elapsed", "value": 30 }
    /// ou { "kind": "StockBelowPercent", "stock": "Ammo", "value": 20 }.
    /// </summary>
    public static IReadOnlyDictionary<string, Core.Plans.PlanDef> LoadPlans(string json)
    {
        using var doc = JsonDocument.Parse(json);
        static Core.Plans.PlanCondition? Condition(JsonElement e, string name) =>
            e.TryGetProperty(name, out var c) && c.ValueKind == JsonValueKind.Object
                ? new Core.Plans.PlanCondition(Enum.Parse<Core.Plans.ConditionKind>(c.GetProperty("kind").GetString()!),
                    c.TryGetProperty("value", out var v) ? v.GetInt32() : 0,
                    c.TryGetProperty("stock", out var k) ? Enum.Parse<StockKind>(k.GetString()!) : StockKind.Ammo)
                : null;
        static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var t) ? t.GetString() : null;
        var result = new Dictionary<string, Core.Plans.PlanDef>(StringComparer.Ordinal);
        foreach (var p in doc.RootElement.GetProperty("plans").EnumerateArray())
        {
            var steps = p.GetProperty("steps").EnumerateArray().Select(s => new Core.Plans.StepDef(
                Id: s.GetProperty("id").GetString()!,
                Brick: Enum.Parse<Core.Plans.StepBrick>(s.GetProperty("brick").GetString()!),
                Waypoints: s.TryGetProperty("waypoints", out var w)
                    ? [.. w.EnumerateArray().Select(x => new Core.Geometry.Vec2(x[0].GetDouble(), x[1].GetDouble()))] : [],
                Posture: s.TryGetProperty("posture", out var po) ? Enum.Parse<Posture>(po.GetString()!) : null,
                Pass: Condition(s, "pass"),
                Abort: Condition(s, "abort"),
                Fallback: Text(s, "fallback"),
                OnSuccess: Text(s, "onSuccess"),
                OnSetback: Text(s, "onSetback"),
                Emission: s.TryGetProperty("emission", out var em) ? Enum.Parse<Emission>(em.GetString()!) : null,
                Order: s.TryGetProperty("order", out var or) ? Enum.Parse<Core.Plans.DefenseOrder>(or.GetString()!) : null)).ToList();
            var def = new Core.Plans.PlanDef(p.GetProperty("id").GetString()!, steps);
            var errors = def.Validate().ToList();
            if (!result.TryAdd(def.Id, def)) errors.Add($"Plan en double : {def.Id}");
            if (errors.Count > 0) throw new CatalogException(errors);
        }
        return result;
    }

    /// <summary>Commandant d'un scénario (n° 649) : valeurs sur 100, 50 par défaut ; tempérament Prudent ou Bold.</summary>
    private static Core.Battle.Commander ReadCommander(JsonElement c)
    {
        int Get(string name) => c.TryGetProperty(name, out var v) ? v.GetInt32() : 50;
        return new Core.Battle.Commander(Get("charisma"), Get("squadron"), Get("perception"), Get("astrogation"),
            c.TryGetProperty("temperament", out var t) ? Enum.Parse<Core.Battle.Temperament>(t.GetString()!) : Core.Battle.Temperament.Prudent,
            c.TryGetProperty("rank", out var rk) ? (MilitaryRank)rk.GetInt32() : null);
    }

    public static IReadOnlyDictionary<string, WeaponDef> LoadWeapons(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, WeaponDef>(StringComparer.Ordinal);
        foreach (var w in doc.RootElement.GetProperty("weapons").EnumerateArray())
        {
            var def = new WeaponDef(
                Id: w.GetProperty("id").GetString()!,
                Family: Enum.Parse<WeaponFamily>(w.GetProperty("family").GetString()!),
                ShieldDisruption: Int(w, "shieldDisruption", "shieldDamage"),
                Penetration: w.GetProperty("penetration").GetInt32(),
                HullDestruction: Int(w, "hullDestruction", "moduleDamage"),
                Range: w.GetProperty("range").GetDouble(),
                Accuracy: w.GetProperty("accuracy").GetDouble(),
                Falloff: w.GetProperty("falloff").GetDouble(),
                AmmoPerShot: w.GetProperty("ammoPerShot").GetInt32(),
                ShotsPerImpulse: w.GetProperty("shotsPerImpulse").GetInt32(),
                ImpulsesBetweenSalvos: w.GetProperty("impulsesBetweenSalvos").GetInt32(),
                CanIntercept: w.GetProperty("canIntercept").GetBoolean(),
                MissileId: w.TryGetProperty("missile", out var m) ? m.GetString() : null,
                Calibre: w.TryGetProperty("calibre", out var cal) ? cal.GetInt32() : 0);
            if (!result.TryAdd(def.Id, def)) throw new CatalogException([$"Arme en double : {def.Id}"]);
        }
        return result;
    }

    /// <summary>Entier sous son nom du n° 783, ou sous son ancien nom (fichiers antérieurs à la PR 33).</summary>
    private static int Int(JsonElement e, string name, string legacy) =>
        (e.TryGetProperty(name, out var v) ? v : e.GetProperty(legacy)).GetInt32();

    /// <summary>Glossaire du joueur (n° 882) : clés uniques, terme et définition non vides, définition de 160 caractères au plus.</summary>
    public static IReadOnlyDictionary<string, GlossaryTerm> LoadGlossary(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, GlossaryTerm>(StringComparer.Ordinal);
        var errors = new List<string>();
        foreach (var t in doc.RootElement.GetProperty("terms").EnumerateArray())
        {
            var term = new GlossaryTerm(t.GetProperty("id").GetString()!, t.GetProperty("term").GetString() ?? "",
                t.GetProperty("definition").GetString() ?? "");
            if (string.IsNullOrWhiteSpace(term.Term) || string.IsNullOrWhiteSpace(term.Definition))
                errors.Add($"Glossaire : {term.Id} sans terme ou sans définition");
            if (term.Definition.Length > Glossary.MaxDefinitionLength)
                errors.Add($"Glossaire : définition de {term.Id} trop longue ({term.Definition.Length} > {Glossary.MaxDefinitionLength})");
            if (!result.TryAdd(term.Id, term)) errors.Add($"Glossaire : clé en double {term.Id}");
        }
        if (errors.Count > 0) throw new CatalogException(errors);
        return result;
    }

    private static readonly JsonSerializerOptions FamilyOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        RespectRequiredConstructorParameters = false,
    };

    /// <summary>
    /// Familles de modules revues (onglet « Modules navals ») : identifiants uniques, groupe connu, effets de curseurs
    /// sur des propriétés de la famille, propriétés recopiées (sameAs) existantes.
    /// </summary>
    public static Core.Design.ModuleFamilies LoadModuleFamilies(string json)
    {
        var families = JsonSerializer.Deserialize<Core.Design.ModuleFamilies>(json, FamilyOptions)
            ?? throw new CatalogException(["Familles de modules : fichier vide"]);
        var errors = new List<string>();
        var groups = families.Groups.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var dup in families.Families.GroupBy(f => f.Id).Where(g => g.Count() > 1))
            errors.Add($"Familles de modules : famille en double {dup.Key}");
        foreach (var f in families.Families)
        {
            if (!groups.Contains(f.Group)) errors.Add($"{f.Id} : groupe inconnu {f.Group}");
            var props = f.Properties.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var p in f.Properties.Where(p => p.SameAs is not null && !props.Contains(p.SameAs)))
                errors.Add($"{f.Id} : {p.Id} recopie une propriété inconnue {p.SameAs}");
            foreach (var e in f.Sliders.SelectMany(s => s.Effects).Where(e => !props.Contains(e.Property)))
                errors.Add($"{f.Id} : curseur sur une propriété inconnue {e.Property}");
            foreach (var r in f.Scale.SelectMany(r => r.Properties).Where(p => !props.Contains(p)))
                errors.Add($"{f.Id} : échelle sur une propriété inconnue {r}");
            // Formules : dimensions, taille et propriétés déjà calculées (plus haut dans la fiche) seulement.
            var known = new HashSet<string>((f.Dimensions ?? []).Select(d => d.Id), StringComparer.Ordinal) { "size" };
            foreach (var sl in Core.Design.ModuleDesigner.SlidersOf(f)) known.Add(Core.Design.ModuleDesigner.NotchVariable(sl.Id));
            foreach (var d in f.Dimensions ?? [])
            {
                if (d.Min > d.Max || d.Default < d.Min || d.Default > d.Max) errors.Add($"{f.Id} : bornes de la dimension {d.Id} invalides");
                if (d.Options is { } options)
                {
                    if (d.Min != 0 || d.Max != options.Count - 1) errors.Add($"{f.Id} : la dimension {d.Id} doit aller de 0 à {options.Count - 1} (une valeur par option)");
                    for (int i = 0; i < options.Count; i++) known.Add(d.OptionVariable(i));
                }
            }
            foreach (var e in (f.Dimensions ?? []).SelectMany(d => d.Effects ?? []).Where(e => !props.Contains(e.Property)))
                errors.Add($"{f.Id} : dimension sur une propriété inconnue {e.Property}");
            foreach (var id in (f.Split ?? []).SelectMany(sp => Core.Design.Formula.Identifiers(sp.Slots)).Where(id => !known.Contains(id)))
                errors.Add($"{f.Id} : répartition sur un identifiant inconnu {id}");
            foreach (var id in (f.Checks ?? []).SelectMany(c => Core.Design.Formula.Identifiers(c.Formula)).Where(id => !known.Contains(id)))
                errors.Add($"{f.Id} : contrôle sur un identifiant inconnu {id}");
            if (f.MinSize is { } ms)
                foreach (var id in Core.Design.Formula.Identifiers(ms).Where(id => id != "size" && !known.Contains(id)))
                    errors.Add($"{f.Id} : taille minimale sur un identifiant inconnu {id}");
            foreach (var p in f.Properties)
            {
                if (p.Formula is { } formula)
                {
                    foreach (var id in Core.Design.Formula.Identifiers(formula).Where(id => !known.Contains(id)))
                        errors.Add($"{f.Id} : {p.Id} emploie un identifiant inconnu ou calculé plus bas {id}");
                    try { Core.Design.Formula.Evaluate(formula, known.ToDictionary(k => k, _ => 1.0, StringComparer.Ordinal)); }
                    catch (Exception ex) when (ex is FormatException or KeyNotFoundException) { errors.Add($"{f.Id} : {ex.Message}"); }
                }
                known.Add(p.Id);
            }
            if (f.Storage is not null && !props.Contains("capacity")) errors.Add($"{f.Id} : module logistique sans capacité");
            foreach (var dup in (f.Storage?.Choices ?? []).GroupBy(c => c.Resource).Where(g => g.Count() > 1))
                errors.Add($"{f.Id} : ressource en double {dup.Key}");
        }
        if (errors.Count > 0) throw new CatalogException(errors);
        return families;
    }

    /// <summary>Modèles homologués (module-models.json) : identifiant, famille, taille, crans, dimensions, plan (date, lieu, responsable).</summary>
    public static IReadOnlyList<ModuleModel> LoadModuleModels(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new List<ModuleModel>();
        foreach (var m in doc.RootElement.GetProperty("models").EnumerateArray())
        {
            static SortedDictionary<string, int> Ints(JsonElement e, string name)
            {
                var d = new SortedDictionary<string, int>(StringComparer.Ordinal);
                if (e.TryGetProperty(name, out var o)) foreach (var p in o.EnumerateObject()) d[p.Name] = p.Value.GetInt32();
                return d;
            }
            static string? Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) ? v.GetString() : null;
            string id = m.GetProperty("id").GetString()!;
            var design = new Core.Design.ModuleDesign(
                m.GetProperty("family").GetString()!, Str(m, "name") ?? id, m.GetProperty("size").GetInt32(), Ints(m, "sliders"),
                m.TryGetProperty("targetRange", out var tr) ? tr.GetDouble() : null, 1,
                Str(m, "designer"), Str(m, "place"), Str(m, "date"), Ints(m, "dimensions"), Str(m, "resource"));
            result.Add(new ModuleModel(id, design));
        }
        return result;
    }

    /// <summary>
    /// Compile les modèles homologués et les ajoute au catalogue du moteur (modules et armes) ; un identifiant déjà pris
    /// par le catalogue de niveau 1 est une erreur.
    /// </summary>
    public static SortedDictionary<string, CompiledModel> CompileModels(IReadOnlyList<ModuleModel> models, Core.Design.ModuleFamilies families,
        Dictionary<string, ComponentDef> modules, Dictionary<string, WeaponDef> weapons)
    {
        var errors = new List<string>();
        var result = new SortedDictionary<string, CompiledModel>(StringComparer.Ordinal);
        foreach (var model in models)
        {
            var family = families.Families.FirstOrDefault(f => f.Id == model.Design.FamilyId);
            if (family is null) { errors.Add($"{model.Id} : famille inconnue {model.Design.FamilyId}"); continue; }
            try
            {
                var compiled = ModuleCompiler.Compile(model, family);
                if (!modules.TryAdd(model.Id, compiled.Component)) { errors.Add($"Composant en double : {model.Id}"); continue; }
                if (compiled.Weapon is { } w && !weapons.TryAdd(w.Id, w)) { errors.Add($"Arme en double : {w.Id}"); continue; }
                result[model.Id] = compiled;
            }
            catch (CatalogException ex) { errors.AddRange(ex.Errors); }
        }
        if (errors.Count > 0) throw new CatalogException(errors);
        return result;
    }

    public static IReadOnlyDictionary<string, MissileDef> LoadMissiles(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, MissileDef>(StringComparer.Ordinal);
        foreach (var m in doc.RootElement.GetProperty("missiles").EnumerateArray())
        {
            var def = new MissileDef(
                m.GetProperty("id").GetString()!,
                Int(m, "shieldDisruption", "shieldDamage"), m.GetProperty("penetration").GetInt32(), Int(m, "hullDestruction", "moduleDamage"),
                m.GetProperty("speed").GetDouble(), m.GetProperty("enduranceImpulses").GetInt32(), m.GetProperty("accuracy").GetDouble(),
                m.GetProperty("unguidedFactor").GetDouble(), m.GetProperty("hitPoints").GetInt32(),
                m.GetProperty("ordnance").GetInt32());
            if (!result.TryAdd(def.Id, def)) throw new CatalogException([$"Missile en double : {def.Id}"]);
        }
        return result;
    }

    public static IReadOnlyDictionary<string, ParasiteDef> LoadParasites(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, ParasiteDef>(StringComparer.Ordinal);
        foreach (var p in doc.RootElement.GetProperty("parasites").EnumerateArray())
        {
            var def = new ParasiteDef(
                p.GetProperty("id").GetString()!, Enum.Parse<ParasiteRole>(p.GetProperty("role").GetString()!),
                p.GetProperty("baySlots").GetInt32(), p.GetProperty("hitPoints").GetInt32(), p.GetProperty("acceleration").GetDouble(),
                p.GetProperty("enduranceImpulses").GetInt32(), p.GetProperty("evasion").GetDouble(),
                p.GetProperty("weapons").EnumerateArray().Select(w => w.GetString()!).ToList(),
                p.GetProperty("crew").GetInt32(), p.GetProperty("rearmImpulses").GetInt32(),
                p.GetProperty("fuelPerSortie").GetInt32(), p.GetProperty("ammoPerSortie").GetInt32(),
                p.GetProperty("shotsPerSortie").GetInt32(), p.GetProperty("points").GetInt32(),
                p.TryGetProperty("sensors", out var sensors) ? sensors.GetDouble() : 0);
            if (!result.TryAdd(def.Id, def)) throw new CatalogException([$"Parasite en double : {def.Id}"]);
        }
        return result;
    }

    public static IReadOnlyDictionary<string, ShipDesign> LoadDesigns(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, ShipDesign>(StringComparer.Ordinal);
        foreach (var d in doc.RootElement.GetProperty("designs").EnumerateArray())
        {
            var sectors = new Dictionary<Sector, SectorLayout>();
            foreach (var s in d.GetProperty("sectors").EnumerateObject())
            {
                // Une station nomme ses flancs a, b, c (n° 1367) ; ses armes sont montées en flanc.
                var flank = Stations.FromFlank(s.Name);
                var sector = flank ?? Enum.Parse<Sector>(s.Name, ignoreCase: true);
                var placements = s.Value.GetProperty("components").EnumerateArray().Select(p => new ComponentPlacement(
                    p.GetProperty("component").GetString()!,
                    p.TryGetProperty("count", out var c) ? c.GetInt32() : 1,
                    p.TryGetProperty("mount", out var mo) ? Enum.Parse<Mount>(mo.GetString()!) : null)).ToList();
                sectors[sector] = new SectorLayout(
                    s.Value.GetProperty("cells").GetInt32(),
                    s.Value.TryGetProperty("armor", out var a) ? a.GetInt32() : 0,
                    placements);
            }
            Dictionary<string, int>? hangar = null;
            if (d.TryGetProperty("hangar", out var h))
                hangar = h.EnumerateObject().ToDictionary(x => x.Name, x => x.Value.GetInt32(), StringComparer.Ordinal);
            StationClass? station = d.TryGetProperty("station", out var st) ? Enum.Parse<StationClass>(st.GetString()!) : null;
            WeaponFamily? favored = d.TryGetProperty("favored", out var fav) ? Enum.Parse<WeaponFamily>(fav.GetString()!) : null;
            var design = new ShipDesign(d.GetProperty("id").GetString()!, Enum.Parse<HullCategory>(d.GetProperty("hull").GetString()!), sectors, hangar, station, favored);
            if (!result.TryAdd(design.Id, design)) throw new CatalogException([$"Modèle en double : {design.Id}"]);
        }
        return result;
    }

    private static ComponentEffect ReadEffect(JsonElement e)
    {
        int Int(string name, int fallback = 0) => e.TryGetProperty(name, out var p) ? p.GetInt32() : fallback;
        double Dbl(string name) => e.GetProperty(name).GetDouble();
        string kind = e.GetProperty("kind").GetString()!;
        int energy = Int("energy");
        // Arc du module (n° 1405) : "arc": { "axis": 1, "flank": 2 }, en faces.
        ArcSize? Arc() => e.TryGetProperty("arc", out var a)
            ? new ArcSize(a.GetProperty("axis").GetInt32(), a.GetProperty("flank").GetInt32()) : null;
        return kind switch
        {
            "EnergyProduction" => new EnergyProduction(Int("amount")),
            "Thrust" => new Thrust(Int("amount"), energy),
            "StationDrive" => new StationDrive(Int("power"), energy),
            "Shield" => new Shield(Int("stock"), Int("regen"), energy),
            "Sensor" => new Sensor(Dbl("strength"), energy, Arc()),
            "Jammer" => new Jammer(Dbl("evasion"), energy),
            "Weapon" => new WeaponMount(e.GetProperty("weapon").GetString()!, energy, Int("links"), Arc()),
            "Bay" => new Bay(Int("slots"), energy, Int("throughput", Bay.DefaultThroughput)),
            "Tower" => new FlightControl(Int("operations"), Int("supervised"), energy),
            "Command" => new Command(Int("crewCapacity"), energy),
            "DamageControl" => new DamageControl(Int("impulsesPerRepair"), energy),
            "Workshop" => new Workshop(Int("upkeep"), Int("cellsPercent"), Int("kitsPercent"), e.TryGetProperty("heavy", out var h) && h.GetBoolean(), energy),
            "Infirmary" => new Infirmary(energy),
            "HyperDrive" => new HyperDrive(Dbl("maxMass"), energy),
            "Storage" => new Storage(Enum.Parse<StockKind>(e.GetProperty("stock").GetString()!), Int("capacity")),
            "Quarters" => new Quarters(Int("beds")),
            _ => throw new CatalogException([$"Effet inconnu : {kind}"]),
        };
    }
}

public sealed class CatalogException(IReadOnlyList<string> errors)
    : Exception("Définitions invalides :\n" + string.Join("\n", errors))
{
    public IReadOnlyList<string> Errors { get; } = errors;
}
