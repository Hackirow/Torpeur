namespace SpaceOpera.Core.Journal;

using SpaceOpera.Core.Battle;

/// <summary>
/// Ce que chaque camp sait du journal (n° 852). Le journal du résolveur est la vérité complète ; hors mode MJ, le
/// joueur n'en voit que les événements qui touchent son camp : un de ses vaisseaux, une de ses escadres, un de ses
/// essaims, ou son camp lui-même (ses contacts). Les destructions, les épaves et la fin de bataille se voient de
/// tous (Retenu CODE). Le reste, dont les dégâts infligés à l'ennemi et les ordres adverses, ne se voit qu'en mode
/// MJ. Un type d'événement absent de la table reste caché hors mode MJ : toute règle nouvelle doit y être classée.
/// </summary>
public sealed class Disclosure
{
    /// <summary>Ce que désigne la source ou la cible d'un événement.</summary>
    public enum Ref { None, Ship, Squadron, Side, Swarm, ShipOrSwarm }

    /// <summary>Type → (source, cible, connu de tous les camps).</summary>
    private static readonly Dictionary<string, (Ref Source, Ref Target, bool Everyone)> Table = Build();

    private readonly Dictionary<int, SideId> _ships = [], _squadrons = [], _swarms = [];
    private SideRelations _relations = new();

    /// <summary>Le type d'événement est-il classé ? Sinon il reste caché hors mode MJ.</summary>
    public static bool IsClassified(string type) => Table.ContainsKey(type);

    /// <summary>Note les camps des vaisseaux, escadres et essaims présents. À appeler sur chaque état de la bataille.</summary>
    public void Observe(BattleState state)
    {
        foreach (var s in state.Ships) _ships[s.Id.Value] = s.Side;
        foreach (var q in state.Squadrons) _squadrons[q.Id.Value] = q.Side;
        foreach (var w in state.Swarms) _swarms[w.Id.Value] = w.Side;
        _relations = state.Relations;
    }

    public static Disclosure Of(IEnumerable<BattleState> states)
    {
        var d = new Disclosure();
        foreach (var s in states) d.Observe(s);
        return d;
    }

    /// <summary>Le camp connaît-il cet événement hors mode MJ ?</summary>
    public bool KnownTo(BattleEvent e, SideId side)
    {
        if (!Table.TryGetValue(e.Type, out var rule)) return false;
        return rule.Everyone || Owns(rule.Source, e.Source, side) || Owns(rule.Target, e.Target, side);
    }

    /// <summary>Le journal tel que le camp le voit (mode joueur), ou tout le journal (mode MJ).</summary>
    public IEnumerable<BattleEvent> Visible(IEnumerable<BattleEvent> events, SideId side, bool gameMaster) =>
        gameMaster ? events : events.Where(e => KnownTo(e, side));

    private bool Owns(Ref kind, int id, SideId side) => kind switch
    {
        Ref.Ship => Is(_ships, id, side),
        Ref.Squadron => Is(_squadrons, id, side),
        // Une coalition partage sa table de contacts (n° 1827) : ce que voit son chef de file, chaque allié le voit.
        Ref.Side => id >= 0 && _relations.SameCoalition(new SideId(id), side),
        Ref.Swarm => Is(_swarms, id, side),
        // Interception : un vaisseau (identifiant ≥ 0) ou un essaim d'escorte (−1 − identifiant).
        Ref.ShipOrSwarm => id >= 0 ? Is(_ships, id, side) : Is(_swarms, -1 - id, side),
        _ => false,
    };

    private static bool Is(Dictionary<int, SideId> owners, int id, SideId side) =>
        owners.TryGetValue(id, out var owner) && owner == side;

    private static Dictionary<string, (Ref, Ref, bool)> Build()
    {
        var t = new Dictionary<string, (Ref, Ref, bool)>(StringComparer.Ordinal);
        void Add(Ref source, Ref target, params string[] types) { foreach (var x in types) t[x] = (source, target, false); }
        void Everyone(params string[] types) { foreach (var x in types) t[x] = (Ref.None, Ref.None, true); }

        // Tirs, lancements et munitions : le tireur et sa cible le savent.
        Add(Ref.Ship, Ref.Ship, "Hit", "Miss", "ShieldHit", "ArmorStopped", "MissileLaunched", "OutOfAmmo", "OutOfOrdnance", "StackDiverted",
            "ParasitesLaunched");
        // Vie du vaisseau : connue de son seul camp.
        Add(Ref.Ship, Ref.None, "Moved", "EnergyBalance", "EnergyShortfall", "GeneratorDry", "LaunchBlocked", "CellRepaired", "ComponentRestored", "RepairStalled",
            "RotationStarted", "RotationCompleted", "StackAligned", "RotationStopped", "ShipEscaped", "FireSolution", "LaunchUnderFire", "ThreatPriority");
        // Dégâts subis : le vaisseau touché les connaît, pas le tireur (rapports partiels).
        Add(Ref.None, Ref.Ship, "CellDestroyed", "CorePenetration", "ComponentDamaged", "ComponentDestroyed", "Explosion", "ParasitesDestroyed");
        // Commandement, plans et cohésion de l'escadre : connus de son camp.
        Add(Ref.Squadron, Ref.None, "CommandMove", "OrderDelayed", "Emerged", "CrewExperience", "EmissionSet", "EngagementRangeSet",
            "PlanAssigned", "StepStarted", "StepPassed", "StepAbandoned", "PlanCompleted", "PlanAbandoned",
            "SquadronBroken", "SquadronRouted", "AttackDeclined", "StrikeDeclined");
        Add(Ref.Ship, Ref.Squadron, "CommandRejected", "ShipDetached");
        Add(Ref.Squadron, Ref.Ship, "PursuitContest");
        // Table de contacts et vecteurs : le camp qui détecte, lance ou perd ; le vaisseau visé.
        Add(Ref.Side, Ref.None, "ContactLevel", "ContactLost", "ParasitesDocked", "ParasitesLost", "ParasitesReturning", "ParasitesRecalled", "SalvoLost");
        Add(Ref.Side, Ref.Ship, "MissileHit", "MissileMiss", "ParasiteHit", "ParasiteMiss");
        Add(Ref.ShipOrSwarm, Ref.Swarm, "Intercepted");
        // Plusieurs camps (n° 1826, 1829, 1832) : l'incident est connu du tireur et du camp visé ; fin d'engagement et
        // issue du camp, de lui seul.
        Add(Ref.Side, Ref.Side, "Incident");
        Add(Ref.Side, Ref.None, "EngagementEnded", "SideOutcome");
        Everyone("ShipDestroyed", "ShipWrecked", "BattleEnded");
        return t;
    }
}

/// <summary>
/// Paramètre de l'application qui active le mode MJ (n° 852, Retenu CODE pour la forme) : option de ligne de commande
/// <c>--mj</c> (alias <c>--debug</c>, <c>--triche</c>) ou variable d'environnement <c>TORPEUR_MJ=1</c>.
/// </summary>
public static class GameMasterMode
{
    public const string EnvironmentVariable = "TORPEUR_MJ";
    public static readonly IReadOnlyList<string> Flags = ["--mj", "--debug", "--triche"];

    /// <summary>Le mode est-il demandé ? Renvoie aussi les arguments sans ses options.</summary>
    public static (bool On, string[] Others) Parse(IEnumerable<string> args, string? environment)
    {
        var list = args.ToList();
        bool flag = list.RemoveAll(a => Flags.Contains(a, StringComparer.OrdinalIgnoreCase)) > 0;
        bool env = environment is not null && (environment == "1" || environment.Equals("true", StringComparison.OrdinalIgnoreCase)
                                               || environment.Equals("oui", StringComparison.OrdinalIgnoreCase));
        return (flag || env, [.. list]);
    }
}
