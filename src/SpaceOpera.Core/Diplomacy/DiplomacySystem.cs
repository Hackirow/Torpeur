namespace SpaceOpera.Core.Diplomacy;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Diplomatie, cinquième des sept systèmes de cycle (n° 1818). Au dernier cycle de chaque phase, la mémoire des actes
/// s'efface d'un point par acte (n° 1744) ; un acte tombé à zéro est oublié. Le changement de score va au journal.
/// Un traité signé reste en vigueur même si le score repasse sous son seuil : aucune règle ne le dénonce seule.
/// Au dernier cycle de chaque shift, chaque membre d'une ligue verse 10 % de son revenu du shift à la caisse commune
/// (n° 1801, 1868). Le marché passe avant la diplomatie dans la boucle : le revenu du shift est donc connu.
/// </summary>
public sealed class DiplomacySystem(World world) : ICycleSystem
{
    public const int CyclesPerPhase = (int)TurnStep.Phase;
    public const int CyclesPerShift = (int)TurnStep.Shift;
    /// <summary>Part du revenu, sur 100, qu'un membre verse à la caisse de sa ligue (n° 1801).</summary>
    public const int LeagueShare = 10;

    public string Name => DiplomacyRules.Phase;

    public void RunCycle(long cycle, BattleJournal journal, Action<Interrupt> raise)
    {
        if ((cycle + 1) % CyclesPerShift == 0) FillLeagueTreasuries(cycle, journal);
        if ((cycle + 1) % CyclesPerPhase != 0) return;

        foreach (var relation in world.Relations)
        {
            if (relation.Memory.Count == 0) continue;
            int before = DiplomacyRules.Score(world, relation.A, relation.B);
            foreach (var act in relation.Memory)
                act.Value -= Math.Sign(act.Value);
            relation.Memory.RemoveAll(act => act.Value == 0);
            int after = DiplomacyRules.Score(world, relation.A, relation.B);
            if (after == before) continue;

            journal.Add((int)Math.Min(int.MaxValue, cycle), Name, "MemoryFaded",
                DiplomacyRules.Index(world, relation.A), DiplomacyRules.Index(world, relation.B), null, before, after);
        }
    }

    private void FillLeagueTreasuries(long cycle, BattleJournal journal)
    {
        foreach (var league in world.Leagues)
        {
            foreach (string member in league.Members)
            {
                var nation = world.Nation(member);
                long share = nation.Revenue * LeagueShare / 100;
                if (share <= 0) continue;

                nation.Money -= share;
                league.Treasury += share;
                journal.Add((int)Math.Min(int.MaxValue, cycle), Name, "LeaguePaid:" + league.Id,
                    DiplomacyRules.Index(world, member), -1, null, nation.Revenue, share, league.Treasury);
            }
        }
    }
}
