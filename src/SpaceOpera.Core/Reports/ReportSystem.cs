namespace SpaceOpera.Core.Reports;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Rapports des ministres, septième et dernier système de cycle (n° 1818, 1869). Il passe après les six autres : à
/// chaque cycle, il lit dans le journal les événements du cycle et les range dans le rapport en cours de la nation et
/// du domaine concernés. Au dernier cycle du shift, chaque nation reçoit ses quatre rapports, même vides.
/// Il ne lit que le journal : il ne calcule rien que les autres systèmes n'aient déjà écrit.
/// </summary>
public sealed class ReportSystem(World world) : ICycleSystem
{
    public string Name => "Reports";

    /// <summary>Nombre d'événements du journal déjà rangés.</summary>
    private int _read;

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        if (world.ReportDrafts.Count == 0) OpenDrafts(cycle);

        // Tout ce qui est nouveau au journal depuis le dernier passage : les événements du cycle, et ceux des scènes
        // jouées à la fin du cycle précédent (une bataille est donc rapportée au cycle suivant).
        var events = journal.Events;
        if (_read > events.Count) _read = 0;
        for (; _read < events.Count; _read++) File(events[_read]);

        if ((cycle + 1) % UniversalClock.CyclesPerShift == 0) Deliver(cycle, journal);
    }

    /// <summary>Source d'un rapport en tranche 2 : le ministère du domaine.</summary>
    public static string SourceOf(ReportDomain domain) => "ministry:" + domain.ToString().ToLowerInvariant();

    private void OpenDrafts(long cycle)
    {
        foreach (var nation in world.Nations)
            foreach (var domain in Enum.GetValues<ReportDomain>())
                world.ReportDrafts.Add(new Report { Nation = nation.Id, Domain = domain, Source = SourceOf(domain), Facts = cycle });
    }

    private void Deliver(long cycle, BattleJournal journal)
    {
        world.Reports.Clear();
        foreach (var report in world.ReportDrafts)
        {
            report.Written = cycle;
            report.Received = cycle;
            world.Reports.Add(report);
            journal.Add((int)Math.Min(int.MaxValue, cycle), Name, "ReportDelivered:" + report.Domain,
                NationIndex(report.Nation), -1, null, report.Facts, report.Lines.Count);
        }
        world.ReportDrafts.Clear();
    }

    /// <summary>Range un événement du journal dans le rapport qu'il concerne. Un événement sans ligne ici n'est pas rapporté.</summary>
    private void File(BattleEvent e)
    {
        int colon = e.Type.IndexOf(':');
        string kind = colon < 0 ? e.Type : e.Type[..colon];
        string detail = colon < 0 ? "" : e.Type[(colon + 1)..];

        switch (e.Phase, kind)
        {
            // Économie : la nation est celle qui tient le système de la planète.
            case ("Production", "Produced"):
                Add(OwnerOfPlanet(e.Source), ReportDomain.Economy, "produced:" + detail, (long)e.Values[3]);
                break;
            case ("Production", "Interrupt"):
                Add(OwnerOfPlanet(e.Source), ReportDomain.Economy, detail == "depletion" ? "depletions" : "shortages", 1);
                break;
            case ("Market", "Consumed"):
                Add(OwnerOfPlanet(e.Source), ReportDomain.Economy, "consumed:" + detail, (long)e.Values[1]);
                Add(OwnerOfPlanet(e.Source), ReportDomain.Economy, "missing:" + detail, (long)(e.Values[0] - e.Values[1]));
                break;
            case ("Market", "TradeShipped"):
                Add(OwnerOfPlanet(e.Source), ReportDomain.Economy, "sold:" + detail, (long)e.Values[0]);
                Add(OwnerOfPlanet(e.Source), ReportDomain.Economy, "income", (long)e.Values[3]);
                Add(OwnerOfPlanet(e.Target), ReportDomain.Economy, "bought:" + detail, (long)e.Values[0]);
                Add(OwnerOfPlanet(e.Target), ReportDomain.Economy, "spent", (long)e.Values[3]);
                break;
            case ("Market", "TradeArrived"):
                Add(OwnerOfPlanet(e.Target), ReportDomain.Economy, "received:" + detail, (long)e.Values[0]);
                break;

            // Diplomatie : la source et la cible sont des rangs de nation ; un traité concerne les deux.
            case ("Diplomacy", "TreatySigned"):
            case ("Diplomacy", "TreatyRefused"):
            case ("Diplomacy", "TreatyBroken"):
            case ("Diplomacy", "ActRemembered"):
            case ("Diplomacy", "MemoryFaded"):
                string key = Kebab(kind) + (detail.Length > 0 ? ":" + detail : "");
                Add(NationAt(e.Source), ReportDomain.Diplomacy, key, 1);
                Add(NationAt(e.Target), ReportDomain.Diplomacy, key, 1);
                break;
            case ("Diplomacy", "LeaguePaid"):
                Add(NationAt(e.Source), ReportDomain.Diplomacy, "league-paid", (long)e.Values[1]);
                break;

            // Colonies : la source est le rang de la nation.
            case ("Colonisation", "ColonyFounded"):
            case ("Colonisation", "ColonySuspended"):
            case ("Colonisation", "ColonyResumed"):
            case ("Colonisation", "ProvinceFounded"):
            case ("Colonisation", "ColonyAbandoned"):
            case ("Colonisation", "ColonyIndependent"):
                Add(NationAt(e.Source), ReportDomain.Colonies, Kebab(kind), 1);
                break;

            // Flotte : la source est le rang d'une force, ou l'identifiant d'un vaisseau.
            case ("Movement", "ForceDeparted"):
            case ("Movement", "ForceArrived"):
                Add(NationOfForce(e.Source), ReportDomain.Fleet, Kebab(kind), 1);
                break;
            case ("Movement", "Interrupt") when detail == "contact":
                Add(NationOfForce(e.Source), ReportDomain.Fleet, "contacts", 1);
                break;
            case ("Training", "CrewTrained"):
                Add(NationOfShip(e.Source), ReportDomain.Fleet, "training-points", (long)e.Values[0]);
                break;
            case ("Training", "CrewReplenished"):
                Add(NationOfShip(e.Source), ReportDomain.Fleet, "recruits", (long)e.Values[0]);
                break;
            case ("Training", "ExerciseFuelBurnt"):
                Add(NationOfShip(e.Source), ReportDomain.Fleet, "exercise-fuel", (long)e.Values[0]);
                break;
            // Batailles : la source est le rang de la nation.
            case ("Naval", "SideResult"):
                Add(NationAt(e.Source), ReportDomain.Fleet, "battles", 1);
                Add(NationAt(e.Source), ReportDomain.Fleet, "losses-inflicted", (long)e.Values[0]);
                Add(NationAt(e.Source), ReportDomain.Fleet, "losses-suffered", (long)e.Values[1]);
                break;
            case ("Naval", "ShipLost"):
                Add(NationAt(e.Target), ReportDomain.Fleet, "ships-lost", 1);
                break;
            case ("Fleet", "ExperienceGained"):
                Add(NationOfShip(e.Source), ReportDomain.Fleet, "experience-gained", (long)e.Values[0]);
                break;
        }
    }

    private void Add(string? nation, ReportDomain domain, string key, long value)
    {
        if (nation is null || value == 0) return;
        world.ReportDrafts.FirstOrDefault(r => r.Nation == nation && r.Domain == domain)?.Add(key, value);
    }

    private string? OwnerOfPlanet(int index) =>
        index >= 0 && index < world.Planets.Count ? world.System(world.Planets[index].System).Owner : null;

    private string? NationAt(int index) => index >= 0 && index < world.Nations.Count ? world.Nations[index].Id : null;

    private string? NationOfForce(int index) => index >= 0 && index < world.Forces.Count ? world.Forces[index].Nation : null;

    private string? NationOfShip(int id) => world.Ships.FirstOrDefault(s => s.Id == id) is { } ship ? NationAt(ship.Nation) : null;

    private int NationIndex(string id)
    {
        for (int i = 0; i < world.Nations.Count; i++)
            if (world.Nations[i].Id == id) return i;
        return -1;
    }

    /// <summary>« TreatySigned » devient « treaty-signed » : les clés d'un rapport s'écrivent en minuscules.</summary>
    private static string Kebab(string name) =>
        string.Concat(name.Select((c, i) => char.IsUpper(c) ? (i > 0 ? "-" : "") + char.ToLowerInvariant(c) : c.ToString()));
}
