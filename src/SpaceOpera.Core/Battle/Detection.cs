namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Journal;

/// <summary>
/// Phase 4 : détection (n° 297, 304, 370). Pour chaque chercheur et chaque cible :
/// signal = somme des senseurs servis × rendement × max(4, énergie dépensée par la cible) ;
/// bruit = (1 + somme des brouilleurs servis × rendement) × distance ÷ 100.
/// Rapport ≥ 1 : détecté, ≥ 2 : classé, ≥ 4 : identifié. Le camp garde le meilleur niveau du round.
/// </summary>
public static class Detection
{
    /// <summary>Énergie minimale vue sur une cible : son réacteur au repos.</summary>
    public const int RestingEnergy = 4;

    public static double SensorStrength(ShipState ship) =>
        ship.Modules.Where(m => m.Powered).Sum(m => m.Def.EffectsOf<Sensor>().Sum(s => s.Strength) * m.EfficiencyPercent / 100.0);

    public static double JammerCount(ShipState ship) =>
        ship.Modules.Where(m => m.Powered && m.Def.EffectsOf<Jammer>().Any()).Sum(m => m.EfficiencyPercent / 100.0);

    public static double Ratio(ShipState searcher, ShipState target)
    {
        double distance = (target.Position - searcher.Position).Length;
        double signal = SensorStrength(searcher) * Math.Max(RestingEnergy, target.EnergySpent);
        if (signal <= 0) return 0;
        double noise = (1 + JammerCount(target)) * distance / 100.0;
        return noise <= 0 ? double.PositiveInfinity : signal / noise;
    }

    public static ContactLevel LevelOf(double ratio) =>
        ratio >= 4 ? ContactLevel.Identified
        : ratio >= 2 ? ContactLevel.Classified
        : ratio >= 1 ? ContactLevel.Detected
        : ContactLevel.None;

    public static void Apply(BattleState state, IReadOnlyList<ShipState> ships, BattleJournal journal)
    {
        foreach (var side in ships.Select(s => s.Side).Distinct().OrderBy(s => s.Value))
        {
            var table = state.ContactsOf(side);
            var searchers = ships.Where(s => s.Side == side).ToList();
            foreach (var target in ships.Where(s => s.Side != side))
            {
                var best = ContactLevel.None;
                ShipState? by = null;
                foreach (var searcher in searchers)
                {
                    var level = LevelOf(Ratio(searcher, target));
                    if (level > best) { best = level; by = searcher; }
                }

                var contact = table.Find(target.Id.Value);
                if (best == ContactLevel.None)
                {
                    if (contact is { Level: > ContactLevel.None })
                    {
                        contact.Level = ContactLevel.None;
                        journal.Add(state.Round, "Detection", "ContactLost", side.Value, target.Id.Value, null);
                    }
                    continue;
                }

                contact ??= table.GetOrAdd(target.Id.Value);
                var previous = contact.Level;
                contact.Level = best;
                contact.LastPosition = target.Position;
                contact.LastVelocity = target.Velocity;
                contact.LastSeenRound = state.Round;
                if (best >= ContactLevel.Classified) { contact.Hull = target.Design.Hull; contact.EstimatedMass = target.Mass; }
                if (best >= ContactLevel.Identified) contact.DesignId = target.Design.Id;
                if (best > contact.BestLevel) contact.BestLevel = best;
                if (best != previous)
                    journal.Add(state.Round, "Detection", "ContactLevel", side.Value, target.Id.Value, null, (int)best, by!.Id.Value);
            }
        }
    }
}
