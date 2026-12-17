namespace SpaceOpera.Core.Moves;

using SpaceOpera.Core.Random;

/// <summary>Issue d'un jet de personnage, à la manière des jeux PbtA.</summary>
public enum MoveOutcome
{
    /// <summary>Non, et : échec avec conséquence.</summary>
    Failure,
    /// <summary>Oui, mais : réussite avec un prix.</summary>
    Compromise,
    /// <summary>Oui, et : réussite franche.</summary>
    Success,
}

/// <summary>Modificateur de contexte nommé : il alimente le SWOT qui explique le jet.</summary>
public sealed record MoveModifier(string Source, int Value);

/// <summary>
/// Entrées d'un jet (n° 484, 485, 487). Caractéristique et compétence sur 0-100,
/// difficulté sur 0-150 (niveau attendu pour 50 %), contexte borné à −50/+50.
/// </summary>
public sealed record MoveCheck(
    string MoveId,
    int Characteristic,
    int Skill,
    int Difficulty,
    IReadOnlyList<MoveModifier> Context)
{
    public const int ContextLimit = 50;

    /// <summary>Somme des modificateurs de contexte, bornée à ±50.</summary>
    public int ContextTotal => Math.Clamp(Context.Sum(m => m.Value), -ContextLimit, ContextLimit);

    /// <summary>Seuil du D100 : 50 + caractéristique + compétence − difficulté + contexte (n° 487).</summary>
    public int Target => 50 + Characteristic + Skill - Difficulty + ContextTotal;
}

/// <summary>Résultat complet d'un move.</summary>
public sealed record MoveResult(
    MoveCheck Check,
    int Roll,
    MoveOutcome Outcome,
    bool Critical)
{
    /// <summary>Marge positive quand le jet passe sous le seuil.</summary>
    public int Margin => Check.Target - Roll;
}

/// <summary>
/// Découpage des issues autour du seuil. Avec une demi-largeur de 25, un jet à 50 %
/// donne 25 % de réussites, 50 % de compromis et 25 % d'échecs (n° 474, à tester).
/// Les critiques 01-05 et 96-100 (n° 475) priment sur le seuil.
/// </summary>
public sealed record MoveBands(int HalfWidth = 25, int CriticalSuccessMax = 5, int CriticalFailureMin = 96)
{
    public (MoveOutcome Outcome, bool Critical) Classify(int roll, int target)
    {
        if (roll <= CriticalSuccessMax) return (MoveOutcome.Success, true);
        if (roll >= CriticalFailureMin) return (MoveOutcome.Failure, true);
        if (roll <= target - HalfWidth) return (MoveOutcome.Success, false);
        if (roll <= target + HalfWidth) return (MoveOutcome.Compromise, false);
        return (MoveOutcome.Failure, false);
    }
}

/// <summary>Tout jet issu d'un personnage passe par ce point d'entrée : D100 sous le seuil.</summary>
public static class Moves
{
    public static MoveResult Roll(MoveCheck check, ulong seed, int impulse, int actor, MoveBands? bands = null)
    {
        bands ??= new MoveBands();
        int roll = Rng.Below(seed, DrawPurpose.Move, impulse, actor, StableHash(check.MoveId), 100) + 1; // 1 à 100
        var (outcome, critical) = bands.Classify(roll, check.Target);
        return new MoveResult(check, roll, outcome, critical);
    }

    /// <summary>Hachage FNV-1a stable d'une chaîne (string.GetHashCode varie d'un processus à l'autre).</summary>
    public static int StableHash(string s)
    {
        uint h = 2166136261;
        foreach (char c in s) { h ^= c; h *= 16777619; }
        return (int)(h & 0x7FFFFFFF);
    }
}
