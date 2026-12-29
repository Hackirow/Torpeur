namespace SpaceOpera.Core.Scenes;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.State;

/// <summary>
/// Force qui entre dans une bataille : son rang et son identifiant dans l'état de partie, son camp (le rang de sa
/// nation), si elle vient d'arriver ce cycle, une copie de ses vaisseaux en service, la règle d'engagement qui
/// vaut pour elle dans ce système (n° 1930), et le jugement de sa nation (n° 1926, 2046), null si elle n'est pas
/// synthétique.
/// </summary>
public sealed record BattleForce(int Index, string Id, int Side, bool Arrived, IReadOnlyList<Ship> Ships,
    EngagementRule Rule = EngagementRule.ReturnFire, NationTemper? Judgement = null);

/// <summary>Posture entre deux camps, fixée au début de la bataille (n° 1826). Une paire absente est neutre.</summary>
public sealed record BattlePosture(int SideA, int SideB, SidePosture Posture);

/// <summary>
/// Demande de bataille (n° 1791) : l'entrée de la scène navale. Elle porte tout ce que le moteur naval a besoin de
/// savoir, et rien de l'état de partie : le lieu, la graine, le camp défenseur (n° 1828), les forces et les postures.
/// </summary>
public sealed record BattleRequest(SceneCall Call, int PlaceIndex, ulong Seed, int? Defender,
    IReadOnlyList<BattleForce> Forces, IReadOnlyList<BattlePosture> Postures) : SceneInput(Call)
{
    public SidePosture PostureOf(int a, int b) =>
        a == b ? SidePosture.Ally
        : Postures.FirstOrDefault(p => (p.SideA == a && p.SideB == b) || (p.SideA == b && p.SideB == a))?.Posture ?? SidePosture.Neutral;

    /// <summary>Camps présents, par rang de nation croissant.</summary>
    public IReadOnlyList<int> Sides => [.. Forces.Select(f => f.Side).Distinct().Order()];

    /// <summary>
    /// Règle d'engagement d'un camp : la plus libre de celles de ses forces. Le moteur naval la tient par camp.
    /// </summary>
    public EngagementRule RuleOf(int side)
    {
        var rules = Forces.Where(f => f.Side == side).Select(f => f.Rule).ToList();
        return rules.Contains(EngagementRule.Free) ? EngagementRule.Free
            : rules.Contains(EngagementRule.ReturnFire) ? EngagementRule.ReturnFire
            : EngagementRule.Never;
    }

    /// <summary>Jugement de la nation d'un camp : le même pour toutes ses forces.</summary>
    public NationTemper? JudgementOf(int side) => Forces.FirstOrDefault(f => f.Side == side)?.Judgement;

    /// <summary>
    /// Il y a bataille dès qu'une paire de camps présents est ennemie (n° 1833), ou qu'un camp en feu libre a un
    /// neutre devant lui (n° 1930).
    /// </summary>
    public bool Fights => Sides.Any(a => Sides.Any(b => a != b
        && (PostureOf(a, b) == SidePosture.Enemy
            || (PostureOf(a, b) == SidePosture.Neutral && RuleOf(a) == EngagementRule.Free))));
}

/// <summary>État d'un vaisseau à la sortie de la bataille : cases perdues et stocks par composant, et son bilan (n° 1815).</summary>
public sealed record ShipAfter(int ShipId, IReadOnlyList<int> CellsLost, IReadOnlyList<int> Stocks, ShipBattleReport Report);

/// <summary>Valeur, en points, des pertes qu'un camp a infligées à un autre : elle nourrira leur front (n° 1832).</summary>
public sealed record PairLosses(int Victim, int By, int Points);

/// <summary>Tir d'un camp sur un neutre, qui en a fait son ennemi pour la bataille (n° 1826).</summary>
public sealed record BattleIncident(int Shooter, int Target);

/// <summary>
/// Issue de bataille (n° 1791) : la sortie de la scène navale. Sans bataille (aucune paire ennemie), tout est vide.
/// </summary>
public sealed record BattleResult(SceneCall Call, IReadOnlyList<string> Touches) : SceneOutput(Call, Touches)
{
    public int PlaceIndex { get; init; }
    public bool Fought { get; init; }
    /// <summary>Raison de fin donnée par le moteur naval, et nombre d'impulses joués.</summary>
    public string Reason { get; init; } = "";
    public int Impulses { get; init; }
    /// <summary>Issue jugée par chaque camp, sur le plan tactique (n° 1832).</summary>
    public IReadOnlyList<SideResult> Sides { get; init; } = [];
    public IReadOnlyList<ShipAfter> Ships { get; init; } = [];
    public IReadOnlyList<PairLosses> Losses { get; init; } = [];
    public IReadOnlyList<BattleIncident> Incidents { get; init; } = [];
}

/// <summary>
/// Le moteur naval vu par la scène : une demande entre, une issue sort. L'implémentation réelle (SpaceOpera.Ai) monte
/// la bataille avec le catalogue et la fait jouer par les Synthétiques ; un test peut en donner une fausse.
/// </summary>
public interface INavalEngine
{
    BattleResult Fight(BattleRequest request);
}
