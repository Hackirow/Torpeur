namespace SpaceOpera.Core.Ground;

using SpaceOpera.Core.Moves;

/// <summary>Arme de base d'une unité, qui fixe sa compétence (n° 524, 540).</summary>
public enum Arm { Artillery, Cavalry, Infantry }

/// <summary>Position d'une compagnie dans l'unité (n° 528) : le front encaisse en priorité.</summary>
public enum CompanyPosition { Front, Rear }

/// <summary>Conduite de l'unité selon sa Cohésion (n° 534, seuils 50 / 25 / 5 fixés par JB le 6/12).</summary>
public enum CohesionState
{
    /// <summary>Tient sa position.</summary>
    Steady,
    /// <summary>Sous le premier seuil : ébranlée. Ne prend plus l'offensive d'elle-même, jets à −10 (n° 572).</summary>
    Shaken,
    /// <summary>Sous le seuil de repli : se replie.</summary>
    Withdrawing,
    /// <summary>Sous le seuil de rupture : se débande ou se rend.</summary>
    Broken,
}

/// <summary>Compagnie : emplacement d'une unité, une dotation servie par sa troupe (n° 531).</summary>
public sealed record Company(string DotationId, CompanyPosition Position);

/// <summary>
/// Paramètres des indicateurs terrestres. Seuils communs à tout le jeu (JB, 6/12) : ébranlée sous 50,
/// repli sous 25, rupture sous 5 (remplacent 25 / 10 du n° 534) ;
/// dégâts pour un tiers (33 %) sur la Force et le reste sur la Cohésion (n° 537, à équilibrer).
/// Tout est en entiers sur 100 (n° 590).
/// </summary>
public sealed record GroundRules(int ShakenBelow = 50, int WithdrawBelow = 25, int BreakBelow = 5, int ForceSharePercent = 33)
{
    public static GroundRules Default { get; } = new();

    /// <summary>Contexte appliqué aux jets d'une unité ébranlée ou plus bas (n° 572).</summary>
    public const int ShakenContext = -10;

    /// <summary>
    /// Vrai si l'unité peut attaquer sans ordre : une unité ébranlée exige un move de l'officier (n° 572),
    /// une unité en repli ou en déroute n'attaque pas.
    /// </summary>
    public bool AttacksOnItsOwn(int cohesion) => StateOf(cohesion) == CohesionState.Steady;

    /// <summary>Modificateur de contexte des jets de l'unité selon sa Cohésion (n° 572).</summary>
    public MoveModifier? CohesionModifier(int cohesion) =>
        StateOf(cohesion) == CohesionState.Steady ? null : new MoveModifier("Cohésion", ShakenContext);

    public CohesionState StateOf(int cohesion) =>
        cohesion < BreakBelow ? CohesionState.Broken
        : cohesion < WithdrawBelow ? CohesionState.Withdrawing
        : cohesion < ShakenBelow ? CohesionState.Shaken
        : CohesionState.Steady;
}

/// <summary>
/// Indicateurs d'une unité terrestre sur 100 (n° 530). La Force est le plus faible des états du matériel
/// et de la troupe ; la Cohésion ne dépasse jamais la Force.
/// </summary>
public sealed class GroundUnitState
{
    public const int Full = 100;

    public int Materiel { get; private set; } = Full;
    public int Troop { get; private set; } = Full;
    public int Cohesion { get; private set; } = Full;

    public int Force => Math.Min(Materiel, Troop);

    public GroundUnitState(int materiel = Full, int troop = Full, int cohesion = Full)
    {
        Materiel = Clamp(materiel);
        Troop = Clamp(troop);
        Cohesion = Math.Min(Clamp(cohesion), Force);
    }

    /// <summary>
    /// Applique des dégâts (n° 537) : la part Force frappe hommes et matériel à parts égales,
    /// le reste frappe la Cohésion, puis la Cohésion est ramenée sous la Force.
    /// </summary>
    public void TakeDamage(int amount, GroundRules? rules = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(amount);
        rules ??= GroundRules.Default;
        int forceLoss = (amount * rules.ForceSharePercent + 50) / 100; // arrondi au plus proche
        Materiel = Clamp(Materiel - forceLoss);
        Troop = Clamp(Troop - forceLoss);
        Cohesion = Math.Min(Clamp(Cohesion - (amount - forceLoss)), Force);
    }

    /// <summary>Variation de Cohésion hors dégâts (repos, victoire, encerclement…), bornée par la Force.</summary>
    public void ChangeCohesion(int delta) => Cohesion = Math.Min(Clamp(Cohesion + delta), Force);

    public CohesionState State(GroundRules? rules = null) => (rules ?? GroundRules.Default).StateOf(Cohesion);

    private static int Clamp(int v) => Math.Clamp(v, 0, Full);
}
