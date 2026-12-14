namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;

/// <summary>
/// Une instance de module dans un secteur. N cases = N points de vie. États (n° 1053, 1054, 1056) : nominal tant que les
/// cases perdues restent dans la redondance du modèle, et il fonctionne alors pleinement ; endommagé au-delà, il ne
/// fonctionne plus (Atelier) ; détruit quand toutes ses cases sont touchées ou qu'il a explosé (chantier). Plein ou rien :
/// ni les cases perdues dans la redondance ni l'équipage manquant ne réduisent le rendement (Retenu CODE, remplace P7).
/// </summary>
public sealed class ModuleState
{
    public required ModuleDef Def { get; init; }
    public required Sector Sector { get; init; }
    public Mount? Mount { get; init; }
    /// <summary>Arme portée par le module, s'il en porte une.</summary>
    public WeaponDef? Weapon { get; init; }
    /// <summary>Missile tiré par un lanceur.</summary>
    public MissileDef? Missile { get; init; }

    public int CellsAlive { get; set; }
    public int CrewPresent { get; set; }
    public int CrewWounded { get; set; }
    /// <summary>Rounds avant la prochaine salve ou réparation.</summary>
    public int Cooldown { get; set; }
    /// <summary>Charge d'un rayon à charge, en unités de puissance (n° 927).</summary>
    public int Charge { get; set; }
    /// <summary>Atelier : centièmes de case réparée en attente, et centièmes de pièce dus (n° 1040).</summary>
    public int RepairCarry { get; set; }
    public int PartsCarry { get; set; }
    /// <summary>Module volatil qui a explosé : seul le chantier le refait (n° 1035, 1041).</summary>
    public bool Exploded { get; set; }
    /// <summary>Contenu d'une soute ou d'un réservoir.</summary>
    public int Stock { get; set; }
    /// <summary>Servi en énergie ce round (phase 2).</summary>
    public bool Powered { get; set; }
    /// <summary>Tirs gardés pour l'interception ce round (phase 5 vers phase 7).</summary>
    public int ReservedShots { get; set; }
    /// <summary>Reste de la part d'interception, en centièmes de tir, reporté au round suivant (Retenu CODE).</summary>
    public int InterceptCarry { get; set; }

    /// <summary>Module volatil qui a explosé : détruit, seul le chantier le refait (n° 1055).</summary>
    public bool Exploded { get; set; }

    /// <summary>Cases perdues.</summary>
    public int CellsLost => Def.Volume - CellsAlive;
    /// <summary>Détruit : toutes les cases touchées ou explosion (n° 1054) ; il revient au chantier.</summary>
    public bool Destroyed => CellsAlive == 0 || Exploded;
    /// <summary>Endommagé : pertes au-delà de la redondance, hors service, réparable à l'Atelier (n° 1054).</summary>
    public bool Damaged => !Destroyed && CellsLost > Def.Redundancy;
    /// <summary>Nominal, donc pleinement fonctionnel (n° 1053, 1056).</summary>
    public bool Functional => !Destroyed && CellsLost <= Def.Redundancy;

    /// <summary>Rendement en % : 100 si le module est nominal, 0 sinon (n° 1056, plein ou rien).</summary>
    public int EfficiencyPercent => Def.Volume > 0 && Functional ? 100 : 0;

    public ModuleState Clone() => (ModuleState)MemberwiseClone();

    /// <summary>Instancie les modules d'un plan : un état par exemplaire, dans l'ordre des secteurs puis des placements.</summary>
    public static ModuleState[] FromDesign(ShipDesign design, Func<string, ModuleDef> lookup, Func<string, WeaponDef>? weapons = null, Func<string, MissileDef>? missiles = null)
    {
        var list = new List<ModuleState>();
        foreach (var (sector, layout) in design.Sectors.OrderBy(kv => kv.Key))
            foreach (var placement in layout.Modules)
            {
                var def = lookup(placement.ModuleId);
                int stock = def.EffectsOf<Storage>().Sum(s => s.Capacity);
                var weapon = weapons is null ? null : def.EffectsOf<WeaponMount>().Select(w => weapons(w.WeaponId)).FirstOrDefault();
                var missile = weapon?.MissileId is { } mid && missiles is not null ? missiles(mid) : null;
                // Une arme de station sans montage prend celui de son côté (n° 687).
                var mount = placement.Mount ?? (design.IsStation && def.EffectsOf<WeaponMount>().Any() ? Stations.MountOf(sector) : null);
                for (int i = 0; i < placement.Count; i++)
                    list.Add(new ModuleState
                    {
                        Def = def, Sector = sector, Mount = mount, Weapon = weapon, Missile = missile,
                        CellsAlive = def.Volume, CrewPresent = def.Crew, Stock = stock,
                    });
            }
        return [.. list];
    }
}
