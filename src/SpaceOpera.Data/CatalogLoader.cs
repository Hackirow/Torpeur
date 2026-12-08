namespace SpaceOpera.Data;

using System.Text.Json;
using SpaceOpera.Core.Definitions;

/// <summary>Chargement des fichiers JSON de définitions. Les effets sont lus explicitement par leur « kind ».</summary>
public static class CatalogLoader
{
    public static Catalog LoadFromDirectory(string directory)
    {
        var modules = LoadModules(File.ReadAllText(Path.Combine(directory, "modules.json")));
        var designs = LoadDesigns(File.ReadAllText(Path.Combine(directory, "designs.json")));
        string weaponsPath = Path.Combine(directory, "weapons.json");
        var weapons = File.Exists(weaponsPath) ? LoadWeapons(File.ReadAllText(weaponsPath)) : new Dictionary<string, WeaponDef>();
        string missilesPath = Path.Combine(directory, "missiles.json");
        string parasitesPath = Path.Combine(directory, "parasites.json");
        string doctrinesPath = Path.Combine(directory, "doctrines.json");
        var catalog = new Catalog
        {
            Modules = modules, Designs = designs, Weapons = weapons,
            Missiles = File.Exists(missilesPath) ? LoadMissiles(File.ReadAllText(missilesPath)) : new Dictionary<string, MissileDef>(),
            Parasites = File.Exists(parasitesPath) ? LoadParasites(File.ReadAllText(parasitesPath)) : new Dictionary<string, ParasiteDef>(),
            Doctrines = File.Exists(doctrinesPath) ? LoadDoctrines(File.ReadAllText(doctrinesPath)) : new Dictionary<string, Doctrine>(),
        };
        var errors = designs.Values.SelectMany(d => DesignValidator.Validate(d, catalog))
            .Concat(DesignValidator.ValidateReferences(catalog)).ToList();
        if (errors.Count > 0) throw new CatalogException(errors);
        return catalog;
    }

    public static IReadOnlyDictionary<string, ModuleDef> LoadModules(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var result = new Dictionary<string, ModuleDef>(StringComparer.Ordinal);
        foreach (var m in doc.RootElement.GetProperty("modules").EnumerateArray())
        {
            var def = new ModuleDef(
                Id: m.GetProperty("id").GetString()!,
                Volume: m.GetProperty("volume").GetInt32(),
                Mass: m.GetProperty("mass").GetDouble(),
                Crew: m.GetProperty("crew").GetInt32(),
                Points: m.GetProperty("points").GetInt32(),
                Volatile: m.TryGetProperty("volatile", out var v) && v.GetBoolean(),
                Effects: m.GetProperty("effects").EnumerateArray().Select(ReadEffect).ToList());
            if (!result.TryAdd(def.Id, def)) throw new CatalogException([$"Module en double : {def.Id}"]);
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
                Posture: Enum.Parse<Posture>(d.GetProperty("posture").GetString()!));
            var errors = new List<string>();
            if (order.Distinct().Count() != order.Count) errors.Add($"{def.Id} : usage d'énergie en double");
            if (def.InterceptSharePercent is < 0 or > 100) errors.Add($"{def.Id} : part d'interception hors de 0 à 100");
            if (def.RiskAcceptedPercent is < 0 or > 100) errors.Add($"{def.Id} : risque accepté hors de 0 à 100");
            if (!result.TryAdd(def.Id, def)) errors.Add($"Doctrine en double : {def.Id}");
            if (errors.Count > 0) throw new CatalogException(errors);
        }
        return result;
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
                ModuleDamage: w.GetProperty("moduleDamage").GetInt32(),
                ShieldDamage: w.GetProperty("shieldDamage").GetInt32(),
                Penetration: w.GetProperty("penetration").GetInt32(),
                Range: w.GetProperty("range").GetDouble(),
                Accuracy: w.GetProperty("accuracy").GetDouble(),
                Falloff: w.GetProperty("falloff").GetDouble(),
                AmmoPerShot: w.GetProperty("ammoPerShot").GetInt32(),
                ShotsPerRound: w.GetProperty("shotsPerRound").GetInt32(),
                RoundsBetweenSalvos: w.GetProperty("roundsBetweenSalvos").GetInt32(),
                CanIntercept: w.GetProperty("canIntercept").GetBoolean(),
                MissileId: w.TryGetProperty("missile", out var m) ? m.GetString() : null);
            if (!result.TryAdd(def.Id, def)) throw new CatalogException([$"Arme en double : {def.Id}"]);
        }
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
                m.GetProperty("moduleDamage").GetInt32(), m.GetProperty("shieldDamage").GetInt32(), m.GetProperty("penetration").GetInt32(),
                m.GetProperty("speed").GetDouble(), m.GetProperty("enduranceRounds").GetInt32(), m.GetProperty("accuracy").GetDouble(),
                m.GetProperty("unguidedFactor").GetDouble(), m.GetProperty("hitPoints").GetInt32(),
                m.GetProperty("fuel").GetInt32(), m.GetProperty("ammo").GetInt32());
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
                p.GetProperty("enduranceRounds").GetInt32(), p.GetProperty("evasion").GetDouble(),
                p.GetProperty("weapons").EnumerateArray().Select(w => w.GetString()!).ToList(),
                p.GetProperty("crew").GetInt32(), p.GetProperty("rearmRounds").GetInt32(),
                p.GetProperty("fuelPerSortie").GetInt32(), p.GetProperty("ammoPerSortie").GetInt32(),
                p.GetProperty("shotsPerSortie").GetInt32(), p.GetProperty("points").GetInt32());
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
                var sector = Enum.Parse<Sector>(s.Name, ignoreCase: true);
                var placements = s.Value.GetProperty("modules").EnumerateArray().Select(p => new ModulePlacement(
                    p.GetProperty("module").GetString()!,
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
            var design = new ShipDesign(d.GetProperty("id").GetString()!, Enum.Parse<HullCategory>(d.GetProperty("hull").GetString()!), sectors, hangar);
            if (!result.TryAdd(design.Id, design)) throw new CatalogException([$"Modèle en double : {design.Id}"]);
        }
        return result;
    }

    private static ModuleEffect ReadEffect(JsonElement e)
    {
        int Int(string name, int fallback = 0) => e.TryGetProperty(name, out var p) ? p.GetInt32() : fallback;
        double Dbl(string name) => e.GetProperty(name).GetDouble();
        string kind = e.GetProperty("kind").GetString()!;
        int energy = Int("energy");
        return kind switch
        {
            "EnergyProduction" => new EnergyProduction(Int("amount")),
            "Thrust" => new Thrust(Int("amount"), energy),
            "Shield" => new Shield(Int("stock"), Int("regen"), energy),
            "Sensor" => new Sensor(Dbl("strength"), energy),
            "FireControl" => new FireControl(Int("guidedSalvos"), energy),
            "Jammer" => new Jammer(Dbl("evasion"), energy),
            "Weapon" => new WeaponMount(e.GetProperty("weapon").GetString()!, energy),
            "Bay" => new Bay(Int("slots"), energy),
            "Command" => new Command(Int("crewCapacity"), energy),
            "DamageControl" => new DamageControl(Int("roundsPerRepair"), energy),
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
