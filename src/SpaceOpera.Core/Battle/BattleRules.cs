namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;

public sealed record BattleOutcome(SideId? Winner, string Reason);

/// <summary>
/// Déroulement d'un round en dix phases, dans un ordre fixe (onglet Spécification tranche 1).
/// En place : commandes, énergie, mouvement newtonien (n° 45), détection (n° 297, 370),
/// tirs directs (n° 289, 291) et dégâts (n° 292).
/// Les autres phases sont à remplir dans cet ordre.
/// À l'intérieur d'une phase, les vaisseaux sont traités par identifiant croissant.
/// </summary>
public sealed class BattleRules
{
    /// <summary>Rotation maximale par round : 90° (proposé, Retenu CODE).</summary>
    public const double MaxTurnPerRound = Math.PI / 2;

    public BattleOutcome? Step(BattleState state, IReadOnlyList<ICommand> commands, BattleJournal journal)
    {
        state.Round++;
        var ships = state.Ships.Where(s => s.Status == ShipStatus.Active).OrderBy(s => s.Id.Value).ToList();
        var orders = ApplyCommands(state, ships, commands, journal);  // 1. Commandes
        Energy.Apply(state, ships, orders, journal);                  // 2. Énergie
        Move(state, ships, orders, journal);                          // 3. Mouvement
        Detection.Apply(state, ships, journal);                       // 4. Détection
        var hits = Fire.Apply(state, ships, journal);                  // 5. Tirs directs
        // 6. Lancements, 7. Vecteurs : à venir.
        Damage.Apply(state, hits, journal);                           // 8. Dégâts (tirs simultanés)
        // 9. Entretien : à venir.
        return CheckEnd(state);                                       // 10. Fin
    }

    private static Dictionary<ShipId, SetThrust> ApplyCommands(
        BattleState state, List<ShipState> ships, IReadOnlyList<ICommand> commands, BattleJournal journal)
    {
        var orders = new Dictionary<ShipId, SetThrust>();
        foreach (var ship in ships) ship.FlippedThisRound = false;
        var byId = ships.ToDictionary(s => s.Id);

        foreach (var command in commands)
        {
            if (command.Ship is not { } id || !byId.TryGetValue(id, out var ship))
            {
                journal.Add(state.Round, "Commands", "CommandRejected", command.Ship?.Value ?? -1, -1, null);
                continue;
            }
            switch (command)
            {
                case SetThrust t:
                    orders[id] = t with { Throttle = Math.Clamp(t.Throttle, 0.0, 1.0) };
                    break;
                case FlipFlank when ship.FlippedThisRound:
                    journal.Add(state.Round, "Commands", "CommandRejected", id.Value, -1, null);
                    break;
                case FlipFlank:
                    ship.Rolled = !ship.Rolled;
                    ship.FlippedThisRound = true;
                    journal.Add(state.Round, "Commands", "FlankFlipped", id.Value, -1, null);
                    break;
                case FireAt f:
                    ship.TargetTrack = f.TrackId;
                    break;
                case EngageFlank e when e.Flank is Definitions.Sector.Port or Definitions.Sector.Starboard:
                    ship.EngagedFlank = e.Flank;
                    break;
                default:
                    journal.Add(state.Round, "Commands", "CommandRejected", id.Value, -1, null);
                    break;
            }
        }
        return orders;
    }

    /// <summary>Euler semi-implicite : la vitesse d'abord, puis la position. Pas de mécanique orbitale.</summary>
    private static void Move(BattleState state, List<ShipState> ships, Dictionary<ShipId, SetThrust> orders, BattleJournal journal)
    {
        foreach (var ship in ships)
        {
            if (orders.TryGetValue(ship.Id, out var order))
            {
                double turn = Arcs.NormalizeDegrees((order.Heading - ship.Heading) * 180.0 / Math.PI) * Math.PI / 180.0;
                ship.Heading += Math.Clamp(turn, -MaxTurnPerRound, MaxTurnPerRound);
                double acceleration = ship.Mass > 0 ? ship.Thrust * order.Throttle / ship.Mass : 0;
                ship.Velocity += Vec2.FromHeading(ship.Heading) * acceleration;
            }
            ship.Position += ship.Velocity;
            journal.Add(state.Round, "Movement", "Moved", ship.Id.Value, -1, null,
                ship.Position.X, ship.Position.Y, ship.Velocity.X, ship.Velocity.Y, ship.Heading);
        }
    }

    private static BattleOutcome? CheckEnd(BattleState state)
    {
        // Règle complète : l'attaquant gagne quand plus aucune formation armée adverse n'est présente (n° 71).
        return state.Round >= state.MaxRounds ? new BattleOutcome(null, "RoundLimit") : null;
    }
}
