namespace SpaceOpera.Bench;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>
/// Témoin des batailles d'une partie (n° 2057) : il s'intercale devant le moteur naval, lui passe la demande telle
/// quelle et note deux faits. Il ne change ni la bataille ni l'état de partie.
/// <list type="bullet">
/// <item>Un camp attaque alors que son avantage perçu, face aux forces vraiment présentes, est sous celui qu'il veut :
/// la situation a changé entre le départ et l'arrivée.</item>
/// <item>Une nation perd plus de la moitié de sa valeur militaire dans cette seule bataille.</item>
/// </list>
/// </summary>
public sealed class BattleWatch(INavalEngine engine, Catalog catalog, World world) : INavalEngine
{
    private readonly StrategicMind _mind = new(catalog);

    /// <summary>Attaques engagées sous l'avantage voulu, par rang de nation.</summary>
    public Dictionary<int, int> Overtaken { get; } = [];
    /// <summary>Nations, par rang, qui ont perdu plus de la moitié de leur valeur en une bataille.</summary>
    public HashSet<int> HalfLost { get; } = [];

    public BattleResult Fight(BattleRequest request)
    {
        foreach (int side in request.Sides.Where(s => IsAttacker(request, s)))
        {
            if (world.Nations[side].Judgement is not { } temper) continue;
            var own = request.Forces.Where(f => f.Side == side).SelectMany(f => f.Ships);
            var foreign = request.Forces.Where(f => request.PostureOf(side, f.Side) != SidePosture.Ally).SelectMany(f => f.Ships);
            if (_mind.PerceivedAdvantage(temper, own, foreign) < TemperSettings.Of(temper).WantedAdvantage)
                Overtaken[side] = Overtaken.GetValueOrDefault(side) + 1;
        }

        var result = engine.Fight(request);
        foreach (int side in request.Sides)
        {
            // L'état de partie n'est pas encore touché : il donne la valeur de toute la nation avant la bataille.
            int before = ValueOf(catalog, world, world.Nations[side].Id);
            int lost = request.Forces.Where(f => f.Side == side).SelectMany(f => f.Ships)
                .Sum(s => ValueOf(catalog, s) - ValueOf(catalog, After(s, result)));
            if (2 * lost > before) HalfLost.Add(side);
        }
        return result;
    }

    /// <summary>
    /// Un camp attaque s'il est en feu libre. Exception : il attendait sur place, et un autre camp en feu libre vient
    /// d'arriver. C'est alors l'arrivant qui attaque.
    /// </summary>
    public static bool IsAttacker(BattleRequest request, int side)
    {
        bool Arrives(int s) => request.Forces.Any(f => f.Side == s && f.Arrived);
        return request.RuleOf(side) == EngagementRule.Free
            && (Arrives(side) || !request.Sides.Any(s => s != side && Arrives(s) && request.RuleOf(s) == EngagementRule.Free
                && request.PostureOf(side, s) != SidePosture.Ally));
    }

    /// <summary>Valeur militaire d'une nation : celle de ses vaisseaux en service.</summary>
    public static int ValueOf(Catalog catalog, World world, string nation) =>
        world.Forces.Where(f => f.Nation == nation).SelectMany(world.ShipsOf).Sum(s => ValueOf(catalog, s));

    /// <summary>Valeur militaire d'un vaisseau : ses points, pesés par sa défense ; rien s'il n'est plus en service.</summary>
    private static int ValueOf(Catalog catalog, Ship ship)
    {
        if (ship.Fate != ShipFate.InService) return 0;
        var state = ShipBuilder.FromFleet(catalog, ship, 0, 0, 0, Vec2.Zero, 0);
        return state.Points * ReadinessRules.Of(state, []).Defense / 100;
    }

    /// <summary>Copie du vaisseau tel qu'il sort de la bataille.</summary>
    private static Ship After(Ship ship, BattleResult result)
    {
        var copy = ship.Copy();
        if (result.Ships.FirstOrDefault(s => s.ShipId == ship.Id) is not { } after) return copy;
        (copy.CellsLost, copy.Stocks) = ([.. after.CellsLost], [.. after.Stocks]);
        if (after.Report.Status is ShipStatus.Destroyed or ShipStatus.Wreck) copy.Fate = ShipFate.Destroyed;
        return copy;
    }
}
