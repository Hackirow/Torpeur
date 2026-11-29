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

public sealed record MoveModifier(string Source, int Value);

/// <summary>Résultat complet d'un move : il alimente le récit et le SWOT qui explique le jet.</summary>
public sealed record MoveResult(
    string MoveId,
    int Roll,
    int Total,
    MoveOutcome Outcome,
    IReadOnlyList<MoveModifier> Modifiers);

/// <summary>Bandes d'issue sur un D100 (valeurs par défaut, réglables par GAMEPLAY).</summary>
public sealed record MoveBands(int CompromiseFrom = 40, int SuccessFrom = 70)
{
    public MoveOutcome Classify(int total) =>
        total >= SuccessFrom ? MoveOutcome.Success
        : total >= CompromiseFrom ? MoveOutcome.Compromise
        : MoveOutcome.Failure;
}

/// <summary>Tout jet issu d'un personnage passe par ce point d'entrée (règle de JB, D100).</summary>
public static class Moves
{
    public static MoveResult Roll(
        string moveId, ulong seed, int round, int actor, IReadOnlyList<MoveModifier> modifiers, MoveBands? bands = null)
    {
        bands ??= new MoveBands();
        int roll = Rng.Below(seed, DrawPurpose.Move, round, actor, StableHash(moveId), 100) + 1; // 1 à 100
        int total = roll + modifiers.Sum(m => m.Value);
        return new MoveResult(moveId, roll, total, bands.Classify(total), modifiers);
    }

    /// <summary>Hachage FNV-1a stable d'une chaîne (string.GetHashCode varie d'un processus à l'autre).</summary>
    public static int StableHash(string s)
    {
        uint h = 2166136261;
        foreach (char c in s) { h ^= c; h *= 16777619; }
        return (int)(h & 0x7FFFFFFF);
    }
}
