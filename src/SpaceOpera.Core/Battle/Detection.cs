namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;

/// <summary>
/// Phase 4 : détection (n° 297, 304, 370). Pour chaque chercheur et chaque cible :
/// signal = somme des senseurs servis × rendement × max(énergie au repos, énergie dépensée par la cible) ;
/// l'énergie au repos vaut 4, moins en infiltration (n° 752, <see cref="Infiltration"/>) ; le bruit des tirs et
/// lancements de l'impulse précédent s'y ajoute (<see cref="FireNoise(WeaponFamily)"/>) ;
/// bruit = (1 + somme des brouilleurs servis × rendement) × distance en hexagones ÷ 100.
/// Dans le même hexagone (contact, n° 1368), le bruit est nul : la cible est vue dès qu'elle émet.
/// Rapport ≥ 1 : détecté, ≥ 2 : classé, ≥ 4 : identifié. Le camp garde le meilleur niveau de l'impulse.
/// Les parasites à senseurs en vol (reconnaissance, n° 655) cherchent aussi : force = senseurs × nombre d'unités ;
/// le chercheur noté dans le journal est alors −1 − numéro de l'essaim.
/// </summary>
public static class Detection
{
    /// <summary>Énergie minimale vue sur une cible : son réacteur au repos (base 100, n° 1436).</summary>
    public const int RestingEnergy = 40;

    /// <summary>
    /// Bruit d'une arme qui tire ou lance (n° 755) : le lanceur est le plus bruyant (propulseur de l'ordonnance),
    /// puis le rayon (flux d'énergie), puis le canon (accélération magnétique ou charge de la munition).
    /// Par module et par impulse de tir, en équivalent d'énergie dépensée (base 100) ; valeurs Retenu CODE, à équilibrer.
    /// </summary>
    public static int FireNoise(WeaponFamily family) => family switch
    {
        WeaponFamily.Launcher or WeaponFamily.Torpedo => 120,
        WeaponFamily.Ray => 80,
        _ => 40,
    };

    public static double SensorStrength(ShipState ship) =>
        ship.Components.Where(m => m.Powered).Sum(m => m.Def.EffectsOf<Sensor>().Sum(s => s.Strength) * m.EfficiencyPercent / 100.0);

    public static double JammerCount(ShipState ship) =>
        ship.Components.Where(m => m.Powered && m.Def.EffectsOf<Jammer>().Any()).Sum(m => m.EfficiencyPercent / 100.0);

    /// <summary>
    /// Force des senseurs tournés vers <paramref name="target"/> (n° 1406) : l'arc d'un senseur limite la détection
    /// elle-même ; un senseur ne compte que si sa face couvre la cible.
    /// </summary>
    public static double SensorStrength(ShipState ship, Geometry.Hex target) =>
        ship.Components.Where(m => m.Powered).Sum(m => m.Def.EffectsOf<Sensor>()
            .Where(s => Geometry.HexArcs.Covers(ship.Hex, Geometry.HexArcs.CoveredFaces(ship.Facing, m.Sector, null, ship.Design.IsStation, s.Arc ?? ArcSizes.Sensor), target))
            .Sum(s => s.Strength) * m.EfficiencyPercent / 100.0);

    public static double Ratio(ShipState searcher, ShipState target, int clutterPercent = 0) =>
        Ratio(searcher.Hex, SensorStrength(searcher, target.Hex), target, clutterPercent);

    public static double Ratio(Geometry.Hex from, double sensors, ShipState target, int clutterPercent = 0)
    {
        int distance = from.DistanceTo(target.Hex);
        double signal = sensors * (Math.Max(Infiltration.RestingEnergy(target.Emission), target.EnergySpent) + target.FireNoise);
        if (signal <= 0) return 0;
        // Senseurs et énergie sont tous deux en base 100 (n° 1436) : le signal est cent fois plus fort, le bruit aussi,
        // pour garder les mêmes seuils de contact.
        // Brouillage ambiant de la carte (n° 1655) : il s'ajoute au bruit, en proportion.
        double noise = (1 + JammerCount(target)) * distance / 100.0 * BaseScale.Factor * BaseScale.Factor * (1 + clutterPercent / 100.0);
        return noise <= 0 ? double.PositiveInfinity : signal / noise;
    }

    public static ContactLevel LevelOf(double ratio) =>
        ratio >= 4 ? ContactLevel.Identified
        : ratio >= 2 ? ContactLevel.Classified
        : ratio >= 1 ? ContactLevel.Detected
        : ContactLevel.None;

    public static void Apply(BattleState state, IReadOnlyList<ShipState> ships, BattleJournal journal)
    {
        // Une coalition détecte ensemble et partage sa table (n° 1827) ; un camp seul est sa propre coalition.
        var relations = state.Relations;
        foreach (var side in ships.Select(s => relations.CoalitionOf(s.Side)).Distinct().OrderBy(s => s.Value))
        {
            var table = state.ContactsOf(side);
            // Parasites de reconnaissance : senseurs sans arc. Vaisseaux : force selon la cible (n° 1406), plus bas.
            var own = ships.Where(s => relations.CoalitionOf(s.Side) == side).ToList();
            var searchers = Enumerable.Empty<(int Id, Geometry.Hex Hex, double Sensors)>()
                .Concat(state.Swarms.Where(w => relations.CoalitionOf(w.Side) == side && w.Count > 0 && w.Parasite is { Sensors: > 0 })
                    .OrderBy(w => w.Id.Value).Select(w => (Id: -1 - w.Id.Value, w.Hex, Sensors: w.Parasite!.Sensors * w.Count)))
                .ToList();
            foreach (var target in ships.Where(s => relations.CoalitionOf(s.Side) != side))
            {
                var best = ContactLevel.None;
                int by = -1;
                foreach (var ship in own)
                {
                    var level = LevelOf(Ratio(ship, target, state.ClutterPercent));
                    if (level > best) { best = level; by = ship.Id.Value; }
                }
                foreach (var searcher in searchers)
                {
                    var level = LevelOf(Ratio(searcher.Hex, searcher.Sensors, target, state.ClutterPercent));
                    if (level > best) { best = level; by = searcher.Id; }
                }

                var contact = table.Find(target.Id.Value);
                if (best == ContactLevel.None)
                {
                    if (contact is { Level: > ContactLevel.None })
                    {
                        contact.Level = ContactLevel.None;
                        journal.Add(state.Impulse, "Detection", "ContactLost", side.Value, target.Id.Value, null);
                    }
                    continue;
                }

                contact ??= table.GetOrAdd(target.Id.Value);
                var previous = contact.Level;
                contact.Level = best;
                contact.LastHex = target.Hex;
                contact.LastSpeed = target.Speed;
                contact.LastSeenImpulse = state.Impulse;
                if (best >= ContactLevel.Classified) { contact.Hull = target.Design.Hull; contact.EstimatedMass = target.Mass; }
                if (best >= ContactLevel.Identified) contact.DesignId = target.Design.Id;
                if (best > contact.BestLevel) contact.BestLevel = best;
                if (best != previous)
                    journal.Add(state.Impulse, "Detection", "ContactLevel", side.Value, target.Id.Value, null, (int)best, by);
            }
        }
    }
}
