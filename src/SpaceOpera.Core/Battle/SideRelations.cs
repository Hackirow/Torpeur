namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Journal;

/// <summary>SidePosture d'un camp envers un autre, fixée au début du cycle (n° 1826).</summary>
public enum SidePosture { Enemy, Ally, Neutral }

/// <summary>Règle d'engagement d'une force hors guerre (n° 1770) : jamais, riposte, feu libre.</summary>
public enum EngagementRule { Never, ReturnFire, Free }

/// <summary>
/// Relations entre les camps d'une bataille (n° 1826, 1827). Une paire non déclarée est ennemie : une bataille à deux
/// camps se joue donc comme avant. L'ennemi est sous feu libre, l'allié jamais ; le neutre ne se vise que si la règle
/// d'engagement du tireur est le feu libre. Un tir reçu par un neutre le fait passer ennemi du tireur jusqu'à la fin
/// de la bataille, avec un incident au journal. « Jamais » et « riposte » ne diffèrent donc pas en bataille : la
/// riposte suit le passage à l'état d'ennemi (Retenu CODE).
/// Coalition (n° 1827) : les camps reliés par des alliances, de proche en proche (Retenu CODE), partagent une table de
/// contacts ; chacun garde son commandement, son IA, ses jauges et sa retraite.
/// Les clés sont triées : l'ordre de parcours ne dépend jamais d'un dictionnaire non trié.
/// </summary>
public sealed class SideRelations
{
    private readonly SortedDictionary<(int, int), SidePosture> _pairs = [];
    private readonly SortedDictionary<int, EngagementRule> _rules = [];

    public static (int, int) Key(SideId a, SideId b) => a.Value < b.Value ? (a.Value, b.Value) : (b.Value, a.Value);

    /// <summary>Aucune paire ni règle déclarée : la bataille se joue chacun contre tous.</summary>
    public bool IsDefault => _pairs.Count == 0 && _rules.Count == 0;

    public SidePosture PostureOf(SideId a, SideId b) =>
        a == b ? SidePosture.Ally : _pairs.TryGetValue(Key(a, b), out var p) ? p : SidePosture.Enemy;

    public void Set(SideId a, SideId b, SidePosture posture)
    {
        if (a == b) return;
        if (posture == SidePosture.Enemy) _pairs.Remove(Key(a, b));
        else _pairs[Key(a, b)] = posture;
    }

    /// <summary>Règle d'engagement du camp ; riposte par défaut (Retenu CODE).</summary>
    public EngagementRule RuleOf(SideId side) => _rules.TryGetValue(side.Value, out var r) ? r : EngagementRule.ReturnFire;

    public void SetRule(SideId side, EngagementRule rule) => _rules[side.Value] = rule;

    public bool IsEnemy(SideId a, SideId b) => PostureOf(a, b) == SidePosture.Enemy;

    /// <summary>Le tireur peut-il ouvrir le feu sur ce camp ? L'ennemi toujours, le neutre en feu libre, l'allié jamais.</summary>
    public bool MayFire(SideId shooter, SideId target) => PostureOf(shooter, target) switch
    {
        SidePosture.Enemy => true,
        SidePosture.Neutral => RuleOf(shooter) == EngagementRule.Free,
        _ => false,
    };

    /// <summary>Chef de file de la coalition du camp : le plus petit numéro de camp relié par des alliances.</summary>
    public SideId CoalitionOf(SideId side)
    {
        var seen = new SortedSet<int> { side.Value };
        var queue = new Queue<int>([side.Value]);
        while (queue.Count > 0)
        {
            int current = queue.Dequeue();
            foreach (var ((a, b), posture) in _pairs)
            {
                if (posture != SidePosture.Ally) continue;
                int other = a == current ? b : b == current ? a : int.MinValue;
                if (other != int.MinValue && seen.Add(other)) queue.Enqueue(other);
            }
        }
        return new SideId(seen.Min);
    }

    public bool SameCoalition(SideId a, SideId b) => CoalitionOf(a) == CoalitionOf(b);

    /// <summary>
    /// Un tir part du camp <paramref name="shooter"/> vers le camp <paramref name="target"/>. S'ils étaient neutres,
    /// la paire passe ennemie et l'incident va au journal avec sa cause (n° 1826) : le front et la mémoire des
    /// relations le liront dans le rapport.
    /// </summary>
    public void FireReceived(int impulse, SideId shooter, SideId target, EventId? cause, BattleJournal journal)
    {
        if (PostureOf(shooter, target) != SidePosture.Neutral) return;
        Set(shooter, target, SidePosture.Enemy);
        journal.Add(impulse, "Fire", "Incident", shooter.Value, target.Value, cause);
    }

    public SideRelations Clone()
    {
        var copy = new SideRelations();
        foreach (var kv in _pairs) copy._pairs[kv.Key] = kv.Value;
        foreach (var kv in _rules) copy._rules[kv.Key] = kv.Value;
        return copy;
    }
}
