namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;

/// <summary>
/// Une instance de module dans un secteur. N cases = N points de vie ; le rendement suit les cases vivantes
/// et l'équipage présent (P7). Les valeurs de rendement sont en pourcentage entier (n° 590).
/// </summary>
public sealed class ModuleState
{
    public required ModuleDef Def { get; init; }
    public required Sector Sector { get; init; }
    public Mount? Mount { get; init; }
    /// <summary>Arme portée par le module, s'il en porte une.</summary>
    public WeaponDef? Weapon { get; init; }

    public int CellsAlive { get; set; }
    public int CrewPresent { get; set; }
    public int CrewWounded { get; set; }
    /// <summary>Rounds avant la prochaine salve ou réparation.</summary>
    public int Cooldown { get; set; }
    /// <summary>Contenu d'une soute ou d'un réservoir.</summary>
    public int Stock { get; set; }
    /// <summary>Servi en énergie ce round (phase 2).</summary>
    public bool Powered { get; set; }

    public bool Alive => CellsAlive > 0;

    /// <summary>Rendement en % : cases vivantes ÷ volume, multiplié par équipage présent ÷ postes (borné à 100).</summary>
    public int EfficiencyPercent
    {
        get
        {
            if (Def.Volume == 0 || CellsAlive == 0) return 0;
            int cells = 100 * CellsAlive / Def.Volume;
            int crew = Def.Crew == 0 ? 100 : Math.Min(100, 100 * CrewPresent / Def.Crew);
            return cells * crew / 100;
        }
    }

    public ModuleState Clone() => (ModuleState)MemberwiseClone();

    /// <summary>Instancie les modules d'un plan : un état par exemplaire, dans l'ordre des secteurs puis des placements.</summary>
    public static ModuleState[] FromDesign(ShipDesign design, Func<string, ModuleDef> lookup, Func<string, WeaponDef>? weapons = null)
    {
        var list = new List<ModuleState>();
        foreach (var (sector, layout) in design.Sectors.OrderBy(kv => kv.Key))
            foreach (var placement in layout.Modules)
            {
                var def = lookup(placement.ModuleId);
                int stock = def.EffectsOf<Storage>().Sum(s => s.Capacity);
                var weapon = weapons is null ? null : def.EffectsOf<WeaponMount>().Select(w => weapons(w.WeaponId)).FirstOrDefault();
                for (int i = 0; i < placement.Count; i++)
                    list.Add(new ModuleState
                    {
                        Def = def, Sector = sector, Mount = placement.Mount, Weapon = weapon,
                        CellsAlive = def.Volume, CrewPresent = def.Crew, Stock = stock,
                    });
            }
        return [.. list];
    }
}
