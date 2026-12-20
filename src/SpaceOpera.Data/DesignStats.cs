namespace SpaceOpera.Data;

using SpaceOpera.Core.Definitions;

/// <summary>
/// Valeurs dérivées d'un modèle, calculées et jamais stockées (n° 78). Reprend calc.py.
/// Correction par rapport à calc.py : le pont léger compte dans la capacité de commandement.
/// </summary>
public sealed record DesignStats(
    string DesignId,
    int Cells,
    double Mass,
    double Acceleration,
    int EnergyProduced,
    int EnergyDemand,
    int EnergyDemandOneFlank,
    int Crew,
    int CommandCapacity,
    int Beds,
    double? HyperMaxMass,
    double Points,
    int BaySlots,
    int ShieldPerFlank,
    double Upkeep)
{
    /// <summary>Exposant de l'entretien : entretien = masse puissance 1,2 (n° 126).</summary>
    public const double UpkeepExponent = 1.2;

    /// <summary>L'armure pèse et coûte armure × cases du secteur ÷ 5.</summary>
    public const double ArmorDivisor = 5.0;

    /// <summary>
    /// Valeur d'un porteur (n° 1459) : son groupe embarqué compte à un coût théorique moyen par place de hangar, et non
    /// selon la composition exacte du hangar. 6 points par place, le taux du chasseur et du bombardier (rapport TEST
    /// n° 12, addendum 2) : valeur de départ, à équilibrer.
    /// </summary>
    public const int EmbarkedPointsPerPlace = 6;

    public static DesignStats Compute(ShipDesign design, Catalog catalog)
    {
        double mass = 0, points = 0;
        int produced = 0, demand = 0, portWeaponEnergy = 0, crew = 0, command = 0, beds = 0, thrust = 0, bays = 0, portShield = 0;
        double? hyper = null;

        foreach (var (sector, layout) in design.Sectors)
        {
            foreach (var placement in layout.Components)
            {
                var m = catalog.Component(placement.ComponentId);
                int n = placement.Count;
                mass += m.Mass * n;
                points += m.Points * n;
                crew += m.Crew * n;
                demand += m.EnergyDemand * n;
                produced += m.EffectsOf<EnergyProduction>().Sum(e => e.Amount) * n;
                command += m.EffectsOf<Command>().Sum(e => e.CrewCapacity) * n;
                beds += m.EffectsOf<Quarters>().Sum(e => e.Beds) * n;
                thrust += m.EffectsOf<Thrust>().Sum(e => e.Amount) * n;
                bays += m.EffectsOf<Bay>().Sum(e => e.Slots) * n;
                foreach (var h in m.EffectsOf<HyperDrive>()) hyper = Math.Max(hyper ?? 0, h.MaxMass);
                if (sector == Sector.Port && !design.IsStation)
                    portWeaponEnergy += m.EffectsOf<WeaponMount>().Sum(e => e.Energy) * n;
                if (sector == Sector.Port)
                    portShield += m.EffectsOf<Shield>().Sum(e => e.Stock) * n;
            }
            double armor = layout.Armor * layout.Cells / ArmorDivisor;
            mass += armor;
            // Les points de valeur ne passent pas en base 100 (étalons économiques, n° 1175, 1238).
            points += armor / BaseScale.Factor;
        }

        points += bays * EmbarkedPointsPerPlace;

        return new DesignStats(
            design.Id, design.Cells, mass, thrust / mass, produced, demand,
            EnergyDemandOneFlank: demand - portWeaponEnergy,
            crew, command, beds, hyper, points, bays, portShield,
            Upkeep: Math.Pow(mass / BaseScale.Factor, UpkeepExponent));
    }
}

/// <summary>
/// Redondance militaire (n° 656, Retenu CODE, valeurs de départ), sur le modèle des frégates modernes :
/// au moins deux réacteurs, deux senseurs et deux conduites de tir, répartis dans au moins deux secteurs ;
/// deux ponts dans deux secteurs à partir de l'escorteur ; production d'énergie au moins égale à
/// 110 % de la demande à un flanc engagé. Ne s'applique qu'aux coques militaires.
/// </summary>
public static class Redundancy
{
    public const int EnergyMarginPercent = 10;

    public static bool IsMilitary(HullCategory hull) =>
        hull is HullCategory.Patrol or HullCategory.Escort or HullCategory.Cruiser or HullCategory.Carrier or HullCategory.Battleship
            or HullCategory.Station;

    /// <summary>Manques de redondance d'un modèle militaire ; vide s'il est conforme.</summary>
    public static IReadOnlyList<string> Shortfalls(ShipDesign design, Catalog catalog)
    {
        var missing = new List<string>();
        if (!IsMilitary(design.Hull)) return missing;
        void Doubled(string what, Func<ComponentDef, bool> has)
        {
            var sectors = design.Sectors.Where(kv => kv.Value.Components.Any(p => has(catalog.Component(p.ComponentId)))).Select(kv => kv.Key).ToList();
            int count = design.Sectors.Values.SelectMany(l => l.Components).Where(p => has(catalog.Component(p.ComponentId))).Sum(p => p.Count);
            if (count < 2 || sectors.Count < 2) missing.Add(what);
        }
        Doubled("réacteurs", m => m.EffectsOf<EnergyProduction>().Any());
        Doubled("senseurs", m => m.EffectsOf<Sensor>().Any());
        if (design.Hull != HullCategory.Patrol) Doubled("ponts", m => m.EffectsOf<Command>().Any());
        var stats = DesignStats.Compute(design, catalog);
        if (stats.EnergyProduced * 100 < stats.EnergyDemandOneFlank * (100 + EnergyMarginPercent)) missing.Add("marge d'énergie");
        return missing;
    }
}
