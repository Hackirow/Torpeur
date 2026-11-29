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

    public static DesignStats Compute(ShipDesign design, Catalog catalog)
    {
        double mass = 0, points = 0;
        int produced = 0, demand = 0, portWeaponEnergy = 0, crew = 0, command = 0, beds = 0, thrust = 0, bays = 0, portShield = 0;
        double? hyper = null;

        foreach (var (sector, layout) in design.Sectors)
        {
            foreach (var placement in layout.Modules)
            {
                var m = catalog.Module(placement.ModuleId);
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
                if (sector == Sector.Port)
                {
                    portWeaponEnergy += m.EffectsOf<WeaponMount>().Sum(e => e.Energy) * n;
                    portShield += m.EffectsOf<Shield>().Sum(e => e.Stock) * n;
                }
            }
            double armor = layout.Armor * layout.Cells / ArmorDivisor;
            mass += armor;
            points += armor;
        }

        return new DesignStats(
            design.Id, design.Cells, mass, thrust / mass, produced, demand,
            EnergyDemandOneFlank: demand - portWeaponEnergy,
            crew, command, beds, hyper, points, bays, portShield,
            Upkeep: Math.Pow(mass, UpkeepExponent));
    }
}
