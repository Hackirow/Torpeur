namespace SpaceOpera.Core.Scenes;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Diplomacy;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Journal;
using SpaceOpera.Core.Random;
using SpaceOpera.Core.State;

/// <summary>
/// Scène navale (n° 1795) : quand des forces de plusieurs nations sont dans un même système, le moteur naval tranche,
/// sans règle nouvelle. Les trois temps :
/// <list type="number">
/// <item><see cref="Prepare"/> : les forces du système, la posture de chaque paire de nations (n° 1826) et le
/// défenseur (n° 1828) ;</item>
/// <item><see cref="Play"/> : sans paire ennemie ni force en feu libre face à un neutre (n° 1930), rien ne se passe ; sinon une seule bataille pour toutes les forces
/// (n° 1807), jouée par le moteur naval ;</item>
/// <item><see cref="Apply"/> : chaque vaisseau garde ses avaries et ses stocks, gagne son expérience (n° 1700) ; un
/// vaisseau perdu quitte sa force, une force sans vaisseau disparaît.</item>
/// </list>
/// Retenu (CODE), tant que la règle manque : toutes les forces d'un système sont sur la même case du plateau, donc
/// leurs zones de bataille se touchent (n° 1833) ; la bataille se joue dans le cycle ; une force qui rompt le combat
/// reste dans le système.
/// </summary>
public sealed class NavalScene(INavalEngine engine) : IScene
{
    public const string SceneName = "naval";
    public const string Phase = "Naval";
    /// <summary>Poids d'un incident dans la mémoire de deux nations (n° 1744, 1826). Valeur de départ.</summary>
    public const int IncidentValue = -10;

    public string Name => SceneName;

    public SceneInput Prepare(World snapshot, SceneCall call)
    {
        var forces = new List<BattleForce>();
        for (int i = 0; i < snapshot.Forces.Count; i++)
        {
            var force = snapshot.Forces[i];
            if (force.Location != call.Place) continue;
            var ships = snapshot.ShipsOf(force).Where(s => s.Fate == ShipFate.InService).Select(s => s.Copy()).ToList();
            if (ships.Count == 0) continue;
            forces.Add(new BattleForce(i, force.Id, NationIndex(snapshot, force.Nation), force.ArrivedAt == call.Cycle, ships,
                RuleOf(snapshot, force, call.Place), snapshot.Nation(force.Nation).Judgement));
        }

        var sides = forces.Select(f => f.Side).Distinct().Order().ToList();
        var postures = new List<BattlePosture>();
        foreach (int a in sides)
            foreach (int b in sides.Where(b => b > a))
                postures.Add(new BattlePosture(a, b, PostureOf(snapshot, snapshot.Nations[a].Id, snapshot.Nations[b].Id)));

        int place = SystemIndex(snapshot, call.Place);
        ulong seed = Rng.Draw(snapshot.Seed, DrawPurpose.BattleSeed, (int)Math.Min(int.MaxValue, call.Cycle), place, 0);
        return new BattleRequest(call, place, seed, DefenderOf(snapshot, call.Place, forces), forces, postures);
    }

    public SceneOutput Play(SceneInput input, BattleJournal journal)
    {
        var request = (BattleRequest)input;
        int cycle = (int)Math.Min(int.MaxValue, request.Call.Cycle);
        if (!request.Fights)
        {
            journal.Add(cycle, Phase, "NoBattle", request.PlaceIndex, -1, null, request.Sides.Count);
            return new BattleResult(request.Call, []) { PlaceIndex = request.PlaceIndex };
        }
        var result = engine.Fight(request);
        var fought = journal.Add(cycle, Phase, "BattleFought:" + result.Reason, request.PlaceIndex, request.Defender ?? -1, null,
            result.Impulses, request.Sides.Count, request.Forces.Sum(f => f.Ships.Count));
        foreach (var side in result.Sides)
            journal.Add(cycle, Phase, "SideResult:" + side.Tactical, side.Side.Value, request.PlaceIndex, fought,
                side.Inflicted, side.Suffered, (int)side.Role);
        foreach (var loss in result.Losses)
            journal.Add(cycle, Phase, "PairLosses", loss.Victim, loss.By, fought, loss.Points);
        return result;
    }

    public void Apply(World world, SceneOutput output, BattleJournal journal)
    {
        var result = (BattleResult)output;
        if (!result.Fought) return;
        long cycle = result.Call.Cycle;
        int stamp = (int)Math.Min(int.MaxValue, cycle);

        foreach (var after in result.Ships)
        {
            var ship = world.Ships.FirstOrDefault(s => s.Id == after.ShipId);
            if (ship is null) continue;
            ship.CellsLost = [.. after.CellsLost];
            ship.Stocks = [.. after.Stocks];
            ExperienceGain.Apply(ship, after.Report, cycle, journal);
            if (ship.Fate == ShipFate.InService) continue;

            // Un vaisseau détruit ou réduit à l'état d'épave quitte sa force.
            journal.Add(stamp, Phase, "ShipLost:" + ship.Fate, ship.Id, ship.Nation, null);
            foreach (var force in world.Forces) force.Ships.Remove(ship.Id);
            ship.Assignment = null;
        }

        // Une force qui n'a plus de vaisseau disparaît de la carte, avec ce qu'elle portait.
        for (int i = world.Forces.Count - 1; i >= 0; i--)
        {
            var force = world.Forces[i];
            if (force.Ships.Count > 0 || force.Location != result.Call.Place) continue;
            journal.Add(stamp, Phase, "ForceLost", NationIndex(world, force.Nation), result.PlaceIndex, null, force.ColonyShips);
            world.Forces.RemoveAt(i);
        }

        // Un tir sur un neutre reste dans la mémoire des deux nations (n° 1826).
        foreach (var incident in result.Incidents)
            DiplomacyRules.Remember(world, world.Nations[incident.Shooter].Id, world.Nations[incident.Target].Id, "incident",
                IncidentValue, journal);
    }

    /// <summary>
    /// Posture entre deux nations (n° 1826) : ennemie si elles sont en guerre ; alliée si elles ont une alliance, une
    /// alliance défensive, ou sont membres d'une même ligue ; neutre sinon. Retenu (CODE) : l'alliance défensive vaut
    /// alliance sans regarder qui attaque.
    /// </summary>
    public static SidePosture PostureOf(World world, string a, string b)
    {
        var relation = world.RelationOf(a, b);
        if (relation is { War: true }) return SidePosture.Enemy;
        bool allied = relation is not null
            && (relation.Treaties.Contains(TreatyKind.Alliance) || relation.Treaties.Contains(TreatyKind.DefensiveAlliance));
        bool leagued = world.Leagues.Any(l => l.Members.Contains(a) && l.Members.Contains(b));
        return allied || leagued ? SidePosture.Ally : SidePosture.Neutral;
    }

    /// <summary>
    /// Règle d'engagement qui vaut pour une force dans ce système (n° 1929, 1930). Le feu libre retombe en riposte
    /// dans un système qui a un propriétaire (on ne se bat pas pour une province), et tant que sa nation a un traité
    /// de non-agression avec une nation présente : il faut d'abord le rompre.
    /// </summary>
    public static EngagementRule RuleOf(World world, Force force, string? place)
    {
        if (force.Engagement == Engagement.Never) return EngagementRule.Never;
        if (force.Engagement == Engagement.ReturnFire) return EngagementRule.ReturnFire;
        if (place is null || world.System(place).Owner is not null) return EngagementRule.ReturnFire;
        bool bound = world.ForcesIn(place).Select(f => f.Nation).Distinct()
            .Any(other => other != force.Nation
                && world.RelationOf(force.Nation, other) is { } relation && relation.Treaties.Contains(TreatyKind.NonAggression));
        return bound ? EngagementRule.ReturnFire : EngagementRule.Free;
    }

    /// <summary>
    /// Défenseur (n° 1828) : la nation qui tient le système, si une de ses forces est là ; sinon la nation de la
    /// première force qui était là avant le cycle ; sinon personne.
    /// </summary>
    private static int? DefenderOf(World world, string? place, IReadOnlyList<BattleForce> forces)
    {
        string? owner = place is null ? null : world.System(place).Owner;
        if (owner is not null)
        {
            int side = NationIndex(world, owner);
            if (forces.Any(f => f.Side == side)) return side;
        }
        return forces.FirstOrDefault(f => !f.Arrived)?.Side;
    }

    private static int NationIndex(World world, string id)
    {
        for (int i = 0; i < world.Nations.Count; i++)
            if (world.Nations[i].Id == id) return i;
        return -1;
    }

    private static int SystemIndex(World world, string? id)
    {
        for (int i = 0; i < world.Systems.Count; i++)
            if (world.Systems[i].Id == id) return i;
        return -1;
    }
}
