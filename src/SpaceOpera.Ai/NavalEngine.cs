namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.State;
using SpaceOpera.Data;

/// <summary>
/// Moteur naval branché sur la scène navale (n° 1791, 1795) : il monte la bataille d'après la demande, la fait jouer
/// par les Synthétiques avec les règles de la tranche 1, et rend l'issue. Aucune règle nouvelle.
/// <para>
/// Montage, Retenu (CODE) d'après le duel de référence : le défenseur et ses alliés tiennent le centre de la carte ;
/// chaque autre force émerge à 300 du centre, proue vers lui, sur un cercle (ouest, est, nord, sud, puis les
/// diagonales). Une force est une escadre : en mission « défendre » pour qui défend, « engager » sinon. Sans défenseur,
/// tout le monde émerge. La bataille dure au plus un cycle (n° 1223).
/// </para>
/// <para>
/// Chaque camp est mené par sa couche nation (<see cref="NationAi"/>) : elle choisit les plans et refuse une attaque
/// suicidaire (n° 746). Sa doctrine suit le jugement de la nation (<see cref="DoctrineOf"/>).
/// </para>
/// </summary>
public sealed class NavalEngine(Catalog catalog) : INavalEngine
{
    public const double Distance = 300, EmergenceRadius = 30, ExitMargin = 50, Spacing = 40;

    /// <summary>Directions d'arrivée, en degrés, dans l'ordre où les forces les prennent.</summary>
    private static readonly int[] Bearings = [180, 0, 90, 270, 135, 45, 225, 315];

    /// <summary>Valeur de combat de chaque classe : la même pour toutes les batailles, donc calculée une fois.</summary>
    private readonly ProfileBook _profiles = ProfileBook.From(catalog);

    /// <summary>
    /// Doctrine d'une nation au combat, Retenu (IA) : la prudente et la téméraire ont la leur ; l'équilibrée, une
    /// mineure et une nation qui n'est pas synthétique suivent la doctrine standard. La chaotique n'arrive jamais ici :
    /// son jugement est l'humeur du moment (n° 2046).
    /// </summary>
    public static string DoctrineOf(NationTemper? judgement) => judgement switch
    {
        NationTemper.Prudent => "prudente",
        NationTemper.Aggressive => "offensive",
        _ => Doctrine.Standard.Id,
    };

    /// <summary>Seule la téméraire met une audacieuse aux commandes ; les autres gardent une cheffe prudente (Retenu IA).</summary>
    private static Temperament CommanderOf(NationTemper? judgement) =>
        judgement == NationTemper.Aggressive ? Temperament.Bold : Temperament.Prudent;

    private NationAi LeaderOf(BattleRequest request, SideId side) =>
        new(side, _profiles, catalog.Plans, OpponentProfile.From(catalog.Doctrine(DoctrineOf(request.JudgementOf(side.Value)))));

    public BattleResult Fight(BattleRequest request) => Record(request).Result;

    /// <summary>Joue la bataille et rend aussi son rejeu (journal par impulse), pour un banc d'essai.</summary>
    public (BattleResult Result, BattleReplay Replay) Record(BattleRequest request)
    {
        var state = Setup(request, out var durable);
        var before = state.Ships.Select(s => s.Clone()).ToList();
        var replay = BattleRunner.Play(state, keepSnapshots: false, aiFor: side => LeaderOf(request, side));

        var ships = new List<ShipAfter>();
        for (int i = 0; i < state.Ships.Count; i++)
        {
            var after = state.Ships[i];
            var report = ShipBattleReport.From(before[i], after, replay.Journal) with { ShipId = durable[i] };
            ships.Add(new ShipAfter(durable[i], [.. after.Components.Select(c => c.CellsLost)], [.. after.Components.Select(c => c.Stock)], report));
        }
        var result = new BattleResult(request.Call, [.. ships.Select(s => "ship:" + s.ShipId), "system:" + request.Call.Place])
        {
            PlaceIndex = request.PlaceIndex,
            Fought = true,
            Reason = replay.Outcome.Reason,
            Impulses = state.Impulse,
            Sides = replay.Outcome.Sides,
            Ships = ships,
            Losses = [.. state.Losses.Select(kv => new PairLosses(kv.Key.Victim, kv.Key.By, kv.Value))],
            Incidents = [.. replay.Journal.Events.Where(e => e.Type == "Incident").Select(e => new BattleIncident(e.Source, e.Target))],
        };
        return (result, replay);
    }

    /// <summary>
    /// État de départ de la bataille. Les vaisseaux de bataille sont numérotés de 0 dans l'ordre des forces ;
    /// <paramref name="durable"/> rend, pour chacun, l'identifiant du vaisseau durable.
    /// </summary>
    public BattleState Setup(BattleRequest request, out List<int> durable)
    {
        var relations = new SideRelations();
        foreach (int a in request.Sides)
            foreach (int b in request.Sides.Where(b => b > a))
                relations.Set(new SideId(a), new SideId(b), request.PostureOf(a, b));

        foreach (int side in request.Sides) relations.SetRule(new SideId(side), request.RuleOf(side));

        bool Defends(int side) =>
            request.Defender is { } d && (d == side || request.PostureOf(d, side) == SidePosture.Ally);

        var ships = new List<ShipState>();
        var squadrons = new List<SquadronState>();
        var emergences = new List<EmergenceZone>();
        var exits = new List<Vec2>();
        durable = [];
        var centre = new Vec2(Distance, 0);
        int held = 0, arriving = 0;
        foreach (var force in request.Forces)
        {
            bool defends = Defends(force.Side);
            Vec2 at;
            double heading;
            if (defends)
            {
                at = new Vec2(centre.X, centre.Y + Spacing * held++);
                heading = Math.PI;
            }
            else
            {
                double bearing = Bearings[arriving++ % Bearings.Length] * Math.PI / 180;
                var away = new Vec2(Math.Cos(bearing), Math.Sin(bearing));
                at = new Vec2(centre.X + Distance * away.X, centre.Y + Distance * away.Y);
                heading = bearing + Math.PI;
                exits.Add(new Vec2(at.X + ExitMargin * away.X, at.Y + ExitMargin * away.Y));
            }

            var built = new List<ShipState>();
            foreach (var ship in force.Ships)
            {
                // Une escadre est un pion (n° 1362) : ses vaisseaux partent dans le même hexagone.
                built.Add(ShipBuilder.FromFleet(catalog, ship, ships.Count + built.Count, force.Side, force.Index, at, heading));
                durable.Add(ship.Id);
            }
            ships.AddRange(built);
            if (!defends) emergences.Add(new EmergenceZone(at, EmergenceRadius, new SideId(force.Side), built.Sum(s => s.Mass)));

            var squadron = new SquadronState
            {
                Id = new SquadronId(force.Index), Side = new SideId(force.Side),
                Mission = defends ? Mission.Defend : Mission.Engage,
                Waypoints = defends ? [at] : [],
                CrewExperience = (int)Math.Round(force.Ships.Average(s => s.Crew.Experience)),
                Commander = new Commander(Temperament: CommanderOf(force.Judgement)),
            };
            squadron.ApplyDoctrine(catalog.Doctrine(DoctrineOf(force.Judgement)));
            squadrons.Add(squadron);
        }
        // Le défenseur aussi peut rompre : il sort par le côté opposé au premier arrivant.
        if (exits.Count == 1) exits.Add(new Vec2(2 * centre.X - exits[0].X, 2 * centre.Y - exits[0].Y));

        // Une zone d'émersion par camp arrivant (n° 1828) : celle de sa première force, avec la masse de tout le camp.
        var zones = emergences.GroupBy(z => z.Side).OrderBy(g => g.Key.Value)
            .Select(g => g.First() with { Mass = g.Sum(z => z.Mass) }).ToList();

        return new BattleState
        {
            Seed = request.Seed,
            MaxImpulses = UniversalClock.ImpulsesPerCycle,
            Ships = ships,
            Squadrons = squadrons,
            Defender = request.Defender is { } def ? new SideId(def) : null,
            ExitPoints = exits,
            Emergences = zones,
            Relations = relations,
        };
    }
}
