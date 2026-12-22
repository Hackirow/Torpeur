namespace SpaceOpera.Data;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Design;

/// <summary>Modèle de module homologué (module-models.json) : identifiant de catalogue et conception de l'ingénieur.</summary>
public sealed record ModuleModel(string Id, ModuleDesign Design);

/// <summary>Modèle compilé : fiche de l'atelier, module du moteur et, pour une arme, sa définition de tir.</summary>
public sealed record CompiledModel(ModuleModel Model, ModuleSheet Sheet, ComponentDef Component, WeaponDef? Weapon);

/// <summary>
/// Branchement des familles revues sur le moteur de bataille (GO du 14/12) : la fiche calculée par
/// <see cref="ModuleDesigner"/> devient un <see cref="ComponentDef"/> à effets typés, et un canon reçoit son <see cref="WeaponDef"/>.
/// Correspondances Retenu (CODE), valeurs de départ :
/// générateur → production (puissance) ; propulseur → poussée et énergie ; senseur → force = puissance ÷ 10 ;
/// déflecteur → capacité, puissance (régénération), énergie ; brouilleur → esquive = puissance ÷ 500 (base 100 ; le moteur compte
/// encore les brouilleurs servis) ; réservoir → condensat ; Rack → munitions ou ordonnance, Magasin → rations ou kits, selon la ressource choisie (n° 1026) ;
/// canon → arme à coups = affûts, dégâts et portée par calibre, précision ÷ 100, chute 0,5 (n° 890), munition = calibre par coup ;
/// atelier → réparation au combat (cadence, consommation de kits, taille des réparations) ;
/// rayon → arme à charge (accumulation, transformation, valeurs par unité de charge, n° 925-932) ;
/// tout canon et tout rayon intercepte missiles et parasites (n° 916 : chaque missile en vol est une cible pour les canons et les rayons).
/// Volatils : générateur (n° 575), réservoir, Rack (n° 723, 1026). Le stock d'énergie du générateur n'est pas encore lu par le moteur.
/// </summary>
public static class ModuleCompiler
{
    /// <summary>Familles que le moteur sait jouer ; les autres attendent leur mécanique (rayon, lanceur, management, équipage).</summary>
    public static readonly IReadOnlyList<string> Supported =
        ["generator", "thruster", "stationdrive", "sensor", "deflector", "jammer", "tank", "rack", "store", "cannon", "ray", "workshop"];

    /// <summary>Familles volatiles par nature ; un module de stockage l'est selon sa ressource (n° 1026).</summary>
    private static readonly HashSet<string> VolatileFamilies = new(["generator", "tank"], StringComparer.Ordinal);

    /// <summary>Stock du moteur pour chaque ressource de stockage (n° 1026, 1029, 1030).</summary>
    public static readonly IReadOnlyDictionary<string, StockKind> StockOf = new SortedDictionary<string, StockKind>(StringComparer.Ordinal)
    {
        ["condensat"] = StockKind.Fuel, ["munitions"] = StockKind.Ammo, ["ordonnance"] = StockKind.Ordnance,
        ["rations"] = StockKind.Rations, ["kits"] = StockKind.Kits,
    };

    /// <summary>Points de valeur par emplacement (n° 1018, 1025, À équilibrer).</summary>
    public static readonly IReadOnlyDictionary<string, int> PointsPerSlot = new SortedDictionary<string, int>(StringComparer.Ordinal)
    {
        ["generator"] = 4, ["thruster"] = 3, ["sensor"] = 3, ["deflector"] = 5, ["jammer"] = 4,
        ["tank"] = 1, ["rack"] = 4, ["store"] = 2, ["cannon"] = 3, ["ray"] = 3, ["workshop"] = 3, ["stationdrive"] = 3,
    };

    public static string WeaponIdOf(string modelId) => modelId + ".w";

    public static CompiledModel Compile(ModuleModel model, ModuleFamilyDef family)
    {
        if (!Supported.Contains(family.Id))
            throw new CatalogException([$"{model.Id} : famille {family.Id} pas encore branchée sur le moteur"]);
        var sheet = ModuleDesigner.Compute(family, model.Design);
        if (sheet.Issues.Count > 0)
            throw new CatalogException(sheet.Issues.Select(i => $"{model.Id} : {i}").ToList());

        int size = sheet.Design.Size;
        double V(string property) => sheet.Line(property)?.Total
            ?? throw new CatalogException([$"{model.Id} : {family.Id}.{property} sans valeur"]);
        int I(string property) => (int)Math.Round(V(property), MidpointRounding.AwayFromZero);

        WeaponDef? weapon = null;
        ComponentEffect effect = family.Id switch
        {
            "generator" => new EnergyProduction(I("power")),
            "thruster" => new Thrust(I("thrust"), I("energy")),
            // Moteur de station (n° 1060, 1063) : puissance et énergie de rotation ; le maintien d'orbite relève du régime de repos.
            "stationdrive" => new StationDrive(I("power"), I("energy")),
            "sensor" => new Sensor(V("power") / 10.0, I("energy")),
            "deflector" => new Shield(I("capacity"), I("power"), I("energy")),
            "jammer" => new Jammer(V("power") / 50.0 / BaseScale.Factor, I("energy")),
            "tank" or "rack" or "store" => new Storage(StockOf[sheet.Storage!.Resource], I("capacity")),
            "cannon" or "ray" => new WeaponMount(WeaponIdOf(model.Id), I("energy")),
            // Atelier (n° 1040, 1041) : cadence et consommation en centièmes ; taille des réparations lourde = option 1.
            "workshop" => new Workshop(I("upkeep"), (int)Math.Round(V("cadence") * 100), (int)Math.Round(V("consumption") * 100),
                family.Dimensions!.First(d => d.Id == "repairSize") is var rs && ModuleDesigner.Dimension(rs, sheet.Design) == 1),
            _ => throw new InvalidOperationException(family.Id),
        };
        if (family.Id == "cannon")
        {
            int shots = I("shots");
            weapon = new WeaponDef(WeaponIdOf(model.Id), WeaponFamily.Cannon,
                ShieldDisruption: I("disruption"), Penetration: I("penetration"), HullDestruction: I("destruction"),
                Range: V("range"), Accuracy: V("precision") / 100.0, Falloff: 0.5,
                AmmoPerShot: shots > 0 ? I("ammo") / shots : 0, ShotsPerImpulse: shots, ImpulsesBetweenSalvos: 0,
                CanIntercept: true, Calibre: ModuleDesigner.Dimension(family.Dimensions!.First(d => d.Id == "calibre"), sheet.Design));
        }
        if (family.Id == "ray")
        {
            // Rayon à charge (n° 925-932) : valeurs par unité de charge, portée d'une seconde-lumière (60 cases, n° 924),
            // atténuation 1 − distance ÷ 120 (chute 0,5), précision constante (n° 923), intercepte (n° 916).
            weapon = new WeaponDef(WeaponIdOf(model.Id), WeaponFamily.Ray,
                ShieldDisruption: I("disruption"), Penetration: I("penetration"), HullDestruction: I("destruction"),
                Range: V("range"), Accuracy: V("precision") / 100.0, Falloff: 0.5,
                AmmoPerShot: 0, ShotsPerImpulse: 1, ImpulsesBetweenSalvos: 0, CanIntercept: true,
                Charge: new RayCharge(I("accumulation"), I("transformation")), Calibre: size);
        }
        // Protection (n° 1058, 1065, 1066) : les cases ajoutées comptent dans le volume et les points, et sont la redondance.
        var module = new ComponentDef(model.Id, sheet.Cells, V("mass"), sheet.Crew,
            PointsPerSlot[family.Id] * sheet.Cells, VolatileFamilies.Contains(family.Id) || sheet.Storage?.Volatile == true, [effect],
            Redundancy: sheet.ProtectionCells);
        return new CompiledModel(model, sheet, module, weapon);
    }
}
