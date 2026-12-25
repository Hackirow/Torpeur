namespace SpaceOpera.Tests;

using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;
using SpaceOpera.Data;

/// <summary>Les Synthétiques ne visent et ne poursuivent que les camps qu'ils peuvent viser (n° 1826, 1770).</summary>
public class PostureAwareAiTests
{
    private static readonly SideId Us = new(0), Them = new(1);

    private static BattleState Situation(SidePosture posture, EngagementRule rule)
    {
        var ships = new List<ShipState>
        {
            ShipBuilder.Create(TestData.Catalog, 0, 0, 0, "cruiser.ref1", Vec2.Zero, 0),
            ShipBuilder.Create(TestData.Catalog, 1, 1, 1, "cruiser.ref1", new Vec2(120, 0), Math.PI),
        };
        var sq = new SquadronState { Id = new SquadronId(0), Side = Us, Mission = Mission.Engage, Commander = new Commander(Temperament: Temperament.Bold) };
        var state = new BattleState { Seed = 1, Ships = ships, Squadrons = [sq], ExitPoints = [new Vec2(-500, 0)] };
        state.Relations.Set(Us, Them, posture);
        state.Relations.SetRule(Us, rule);
        new BattleRules().Step(state, [], new BattleJournal());
        return state;
    }

    private static IReadOnlyList<ICommand> Decide(BattleState state) => new SideAi(Us).Decide(SideView.Of(state, Us));

    [Fact]
    public void A_neutral_outside_free_fire_is_neither_targeted_nor_chased()
    {
        var state = Situation(SidePosture.Neutral, EngagementRule.ReturnFire);
        Assert.NotNull(state.ContactsOf(Us).Find(1));
        var view = SideView.Of(state, Us);
        Assert.False(view.MayEngage(1));
        Assert.False(view.MayEngageSide(Them));
        var commands = Decide(state);
        Assert.Empty(commands.OfType<FireAt>());
        Assert.DoesNotContain(commands.OfType<SetManeuver>(), m => m.TrackId == 1);
    }

    [Fact]
    public void A_neutral_under_free_fire_and_an_enemy_are_targeted()
    {
        Assert.Contains(Decide(Situation(SidePosture.Neutral, EngagementRule.Free)).OfType<SetManeuver>(), m => m.TrackId == 1);
        Assert.Contains(Decide(Situation(SidePosture.Enemy, EngagementRule.ReturnFire)).OfType<SetManeuver>(), m => m.TrackId == 1);
    }
}
