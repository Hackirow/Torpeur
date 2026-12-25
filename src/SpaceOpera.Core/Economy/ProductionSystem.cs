namespace SpaceOpera.Core.Economy;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Generation;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Production des édifices, deuxième des sept systèmes de cycle (n° 1818). Chaque édifice applique la formule du
/// n° 1528, QTÉ = BASE × DISPO × MOD :
/// <list type="bullet">
/// <item>BASE : rendement par équipe × équipes pourvues ;</item>
/// <item>DISPO, de 0 à 100 : le plus faible taux de ses entrées, celles qu'on lui apporte (matières en stock,
/// énergie de la grille) et celles du lieu (pureté du gisement, fertilité) ;</item>
/// <item>MOD, de 0 à 200 : voisinage et complexe, portés par l'édifice.</item>
/// </list>
/// Les fiches sont écrites par shift ; le jeu calcule au cycle, soit un dixième (n° 1541). Le calcul est en entiers,
/// avec un seul arrondi vers le bas, et chaque terme va au journal. Les édifices passent dans l'ordre de la situation :
/// placer l'extraction avant la transformation la sert dans le même cycle. La Gestion n'est pas encore comptée.
/// </summary>
public sealed class ProductionSystem : ICycleSystem
{
    public const string Energy = "energy";
    /// <summary>Services rendus aux habitants : un flux local, ni stocké, ni vendu, ni transporté (n° 1946).</summary>
    public const string Service = "service";
    /// <summary>Énergie de base qu'un édifice consomme, par cycle et par équipe (n° 1854).</summary>
    public const int EnergyPerTeamCycle = 10;

    private readonly World _world;
    private readonly IReadOnlyDictionary<string, BuildingDef> _defs;

    private readonly GenerationRules? _climate;

    /// <param name="climate">Règles du soleil et du vent (n° 1849). Sans elles, aucune centrale ne suit le climat de son lieu.</param>
    public ProductionSystem(World world, IReadOnlyDictionary<string, BuildingDef> defs, GenerationRules? climate = null)
    {
        _world = world;
        _defs = defs;
        _climate = climate;
        foreach (var building in world.Planets.SelectMany(p => p.Buildings).Where(b => !defs.ContainsKey(b.Kind)))
            throw new ArgumentException($"{building.Id} : sorte d'édifice inconnue {building.Kind}", nameof(world));
    }

    public string Name => "Production";

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        for (int p = 0; p < _world.Planets.Count; p++)
        {
            var planet = _world.Planets[p];
            int power = PowerRate(planet);
            planet.Services = 0;
            // Le soleil et le vent d'une centrale vont au journal une fois par shift, à son premier cycle.
            if (cycle % UniversalClock.CyclesPerShift == 0) LogClimate(planet, p, cycle, journal);
            foreach (var building in planet.Buildings)
            {
                var def = _defs[building.Kind];
                int supply = Supply(planet, building, def, power);
                int availability = Math.Min(supply, Site(building, def));
                Produce(planet, building, def, availability, cycle, p, journal);

                // Pénurie : une entrée manque (matière ou énergie). Elle n'est signalée qu'à son apparition.
                if (supply < 100 && building.LastSupply == 100 && building.Teams > 0)
                    raise(new Interrupt(InterruptKind.Shortage, cycle, p, building.Id, planet.System));
                building.LastSupply = supply;

                if (def.UsesDeposit && building.Deposit is { Stock: 0 } && availability > 0)
                    raise(new Interrupt(InterruptKind.Depletion, cycle, p, building.Id, planet.System));
            }
        }
    }

    /// <summary>
    /// Taux d'énergie de la grille commune de la planète (n° 1278), sur 100 : énergie produite par les centrales,
    /// divisée par l'énergie demandée. L'énergie est un flux (n° 1855) : elle ne se stocke pas d'un cycle à l'autre.
    /// <list type="bullet">
    /// <item>offre : rendement de la centrale × équipes × MOD, où MOD porte le soleil et le vent (n° 1849) ;</item>
    /// <item>demande : 10 par cycle et par équipe (n° 1854), plus l'énergie de la recette de l'édifice (n° 1336).</item>
    /// </list>
    /// En pénurie, tous les édifices sont servis au même taux ; les priorités de la directive viendront avec elle.
    /// </summary>
    private int PowerRate(Planet planet)
    {
        // Tout est compté par shift, pour comparer l'offre et la demande sans division intermédiaire.
        long supply = 0, demand = 0;
        foreach (var building in planet.Buildings)
        {
            var def = _defs[building.Kind];
            if (def.GivesEnergy)
                supply += (long)def.Outputs[Energy] * building.Teams * Math.Clamp(building.Modifier + ClimateBonus(planet, def), 0, 200) / 100;
            if (!def.IsPowerPlant)
                demand += (long)building.Teams * (EnergyPerTeamCycle * UniversalClock.CyclesPerShift + def.Energy);
        }
        return demand == 0 ? 100 : (int)Math.Min(100, supply * 100 / demand);
    }

    /// <summary>
    /// Part du climat dans le MOD d'une centrale, en % (n° 1849, 1914) : 2 % par point d'écart à 50 de l'indice de
    /// soleil (centrale solaire) ou de vent (éolienne) de l'élément que la planète occupe. Rend 0 quand la fiche ne
    /// suit pas le climat, ou quand la planète ne dit pas son élément.
    /// </summary>
    public int ClimateBonus(Planet planet, BuildingDef def) =>
        ClimateIndex(planet, def) is { } index ? BodyValues.ModOf(index, _climate!) : 0;

    private int? ClimateIndex(Planet planet, BuildingDef def)
    {
        if (_climate is null || def.Climate == ClimateSource.None || planet.Body is null) return null;
        var system = _world.System(planet.System);
        if (system.Star is not { } star || system.Bodies.FirstOrDefault(b => b.Id == planet.Body) is not { } body) return null;
        return def.Climate == ClimateSource.Sun ? BodyValues.Sun(body, _climate.Star(star), _climate) : BodyValues.Wind(body);
    }

    private void LogClimate(Planet planet, int planetIndex, long cycle, BattleJournal journal)
    {
        for (int b = 0; b < planet.Buildings.Count; b++)
        {
            var def = _defs[planet.Buildings[b].Kind];
            if (ClimateIndex(planet, def) is not { } index) continue;
            journal.Add((int)Math.Min(int.MaxValue, cycle), Name, "ClimateApplied:" + def.Climate, planetIndex, b, null,
                index, BodyValues.ModOf(index, _climate!));
        }
    }

    /// <summary>Taux d'approvisionnement, sur 100 : le plus faible entre l'énergie et chaque matière en stock.</summary>
    private static int Supply(Planet planet, Building building, BuildingDef def, int power)
    {
        int supply = def.IsPowerPlant ? 100 : power;
        foreach (var (resource, perTeam) in def.Inputs)
        {
            long need = PerCycle((long)perTeam * building.Teams);
            if (need > 0) supply = (int)Math.Min(supply, planet.Stock(resource) * 100 / need);
        }
        return Math.Max(0, supply);
    }

    /// <summary>Taux du lieu, sur 100 : fertilité du district pour une ferme, pureté du gisement pour une extraction.</summary>
    private static int Site(Building building, BuildingDef def)
    {
        if (building.Teams <= 0) return 0;
        int site = 100;
        if (def.UsesFertility) site = Math.Min(site, Math.Clamp(building.Fertility ?? 0, 0, 100));
        if (def.UsesDeposit)
            site = Math.Min(site, building.Deposit is { Stock: > 0 } deposit ? Math.Clamp(deposit.Rate, 0, 100) : 0);
        return site;
    }

    private static void Produce(Planet planet, Building building, BuildingDef def, int availability, long cycle, int planetIndex,
        BattleJournal journal)
    {
        int modifier = Math.Clamp(building.Modifier, 0, 200);
        foreach (var (resource, perTeam) in def.Inputs)
        {
            // La demande du marché est le besoin entier de l'édifice, servi ou non (n° 1967).
            long need = PerCycle((long)perTeam * building.Teams);
            planet.AddDemand(resource, need);
            planet.Add(resource, -(need * availability / 100));
        }

        foreach (var (resource, perTeam) in def.Outputs)
        {
            if (resource == Energy) continue;
            long @base = (long)perTeam * building.Teams;
            long quantity = @base * availability * modifier / (100L * 100 * UniversalClock.CyclesPerShift);
            if (def.UsesDeposit && building.Deposit is { } deposit)
            {
                quantity = Math.Min(quantity, deposit.Stock);
                deposit.Stock -= quantity;
            }
            if (resource == Service) planet.Services += quantity;
            else
            {
                planet.Add(resource, quantity);
                planet.AddOffer(resource, quantity);
            }
            journal.Add((int)Math.Min(int.MaxValue, cycle), "Production", "Produced:" + resource, planetIndex,
                planet.Buildings.IndexOf(building), null, @base, availability, modifier, quantity);
        }
    }

    /// <summary>Quantité par cycle d'une quantité par shift.</summary>
    private static long PerCycle(long perShift) => perShift / UniversalClock.CyclesPerShift;
}
