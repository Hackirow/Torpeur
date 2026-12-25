namespace SpaceOpera.Core.Colonisation;

using SpaceOpera.Core.Generation;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Colonisation, quatrième des sept systèmes de cycle (n° 1818), selon le n° 1851 :
/// <list type="number">
/// <item>une force qui porte un vaisseau colonial et stationne dans un système sauvage y fonde une colonie ; le
/// vaisseau est consommé ;</item>
/// <item>la colonie s'installe en 40 cycles (n° 1958) ; une force étrangère présente suspend le décompte ;</item>
/// <item>au bout du décompte, le système devient une province de la nation, et sa propre région si la nation n'en
/// avait pas dans la constellation (n° 1797).</item>
/// <item>une colonie suspendue 20 cycles d'affilée est perdue pour sa nation (n° 1954) : viable, elle devient une
/// mineure indépendante ; sinon elle est abandonnée et le système redevient sauvage.</item>
/// </list>
/// La base coloniale et son chargement sont posés dès la fondation (<see cref="ColonyBase"/>, n° 1942, 1943). Une
/// colonie fondée par une ligue (n° 1801) n'est pas codée.
/// </summary>
public sealed class ColonisationSystem(World world, GenerationRules? generation = null) : ICycleSystem
{
    /// <summary>Cycles d'installation d'une colonie : une phase, pour qu'elle reste contestable (n° 1958, valeur de départ).</summary>
    public const int SettlingCycles = 40;

    /// <summary>Cycles de suspension d'affilée après lesquels une colonie est perdue (n° 1954).</summary>
    public const int SuspensionLimit = 20;

    /// <summary>Interruption propre au domaine : une colonie disputée est abandonnée.</summary>
    public static readonly InterruptKind ColonyLost = new("colony-lost");

    /// <summary>Interruption propre au domaine : une colonie disputée est devenue une mineure indépendante.</summary>
    public static readonly InterruptKind ColonyIndependent = new("colony-independent");

    /// <summary>Interruption propre au domaine : une colonie est devenue une province.</summary>
    public static readonly InterruptKind ProvinceFounded = new("province-founded");

    public string Name => "Colonisation";

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        // Les colonies déjà fondées avancent d'abord : une colonie fondée ce cycle commence son décompte au suivant.
        foreach (var colony in world.Colonies.ToList())
            Settle(colony, cycle, journal, raise);

        // Plusieurs forces peuvent fonder au même endroit au même cycle : le sort désigne celle qui y parvient, comme
        // pour tout objet partagé (n° 1807). Sans tirage, la première nation du fichier gagnerait toujours.
        foreach (var rivals in world.Forces.Where(CanFound).GroupBy(f => f.Location!).OrderBy(g => SystemIndex(g.Key)).ToList())
        {
            var forces = rivals.ToList();
            int pick = 0;
            EventId? drawn = null;
            if (forces.Count > 1)
            {
                int system = SystemIndex(rivals.Key);
                pick = Rng.Below(world.Seed, DrawPurpose.FoundingOrder, Int(cycle), system, 0, forces.Count);
                // Le journal garde le tirage et le nombre de rivales : la fondation l'a pour cause.
                drawn = journal.Add(Int(cycle), Name, "FoundingDrawn", world.Forces.IndexOf(forces[pick]), system, null, forces.Count);
            }
            Found(forces[pick], cycle, journal, drawn);
        }
    }

    private void Settle(Colony colony, long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        int nation = NationIndex(colony.Nation), system = SystemIndex(colony.System);
        bool contested = world.ForcesIn(colony.System).Any(f => f.Nation != colony.Nation);
        if (contested != colony.Suspended)
        {
            colony.Suspended = contested;
            journal.Add(Int(cycle), Name, contested ? "ColonySuspended" : "ColonyResumed", nation, system, null, colony.CyclesLeft);
        }
        var site = world.System(colony.System);
        colony.SuspendedCycles = contested ? colony.SuspendedCycles + 1 : 0;
        if (colony.SuspendedCycles >= SuspensionLimit)
        {
            world.Colonies.Remove(colony);
            if (ColonyBase.IsViable(world, site.Id))
            {
                Free(colony, site);
                journal.Add(Int(cycle), Name, "ColonyIndependent", nation, system, null, colony.SuspendedCycles, world.Nations.Count - 1);
                raise(new Interrupt(ColonyIndependent, cycle, nation, site.Name, site.Id));
                return;
            }
            ColonyBase.Abandon(world, site.Id);
            journal.Add(Int(cycle), Name, "ColonyAbandoned", nation, system, null, colony.SuspendedCycles);
            raise(new Interrupt(ColonyLost, cycle, nation, site.Name, site.Id));
            return;
        }
        if (contested || --colony.CyclesLeft > 0) return;

        site.Owner = colony.Nation;
        world.Colonies.Remove(colony);
        bool newRegion = !world.Regions.Any(r => r.Nation == colony.Nation && r.Constellation == site.Constellation);
        if (newRegion) world.Regions.Add(new Region(colony.Nation, site.Constellation, site.Id));
        journal.Add(Int(cycle), Name, "ProvinceFounded", nation, system, null, newRegion ? 1 : 0);
        raise(new Interrupt(ProvinceFounded, cycle, nation, site.Name, site.Id));
    }

    /// <summary>
    /// La colonie devient une cité franche : une nation mineure d'un seul système, qui garde les valeurs de ses
    /// fondatrices (n° 1954). Ses parts d'échange partent à la moitié, comme celles des autres nations.
    /// </summary>
    private void Free(Colony colony, StarSystem site)
    {
        var founder = world.Nation(colony.Nation);
        world.Nations.Add(new Nation("free-" + site.Id, "Cité franche de " + site.Name, NationKind.Minor, site.Id, founder.Position)
        {
            ExportShare = 50, ImportShare = 50, Temper = founder.Temper is null ? null : NationTemper.Balanced,
        });
        site.Owner = "free-" + site.Id;
        world.Regions.Add(new Region(site.Owner, site.Constellation, site.Id));
    }

    private bool CanFound(Force force) => force.ColonyShips > 0 && force.Location is { } place
        && world.System(place).IsWild && world.Colonies.All(c => c.System != place);

    private void Found(Force force, long cycle, BattleJournal journal, EventId? cause)
    {
        force.ColonyShips--;
        var cargo = force.ColonyCargo ?? ColonyCargo.Standard;
        ColonyBase.Land(world, world.System(force.Location!), cargo, generation);
        world.Colonies.Add(new Colony { System = force.Location!, Nation = force.Nation, CyclesLeft = SettlingCycles });
        journal.Add(Int(cycle), Name, "ColonyFounded", NationIndex(force.Nation), SystemIndex(force.Location!), cause,
            world.Forces.IndexOf(force), SettlingCycles, cargo.Colonists);
    }

    private int NationIndex(string id)
    {
        for (int i = 0; i < world.Nations.Count; i++)
            if (world.Nations[i].Id == id) return i;
        return -1;
    }

    private int SystemIndex(string id)
    {
        for (int i = 0; i < world.Systems.Count; i++)
            if (world.Systems[i].Id == id) return i;
        return -1;
    }

    private static int Int(long cycle) => (int)Math.Min(int.MaxValue, cycle);
}
