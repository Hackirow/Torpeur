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
        var catalog = new Catalog { Modules = modules, Designs = designs, Weapons = weapons };
        var errors = designs.Values.SelectMany(d => DesignValidator.Validate(d, catalog)).ToList();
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
            var design = new ShipDesign(d.GetProperty("id").GetString()!, Enum.Parse<HullCategory>(d.GetProperty("hull").GetString()!), sectors);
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
