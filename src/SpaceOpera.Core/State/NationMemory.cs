namespace SpaceOpera.Core.State;

/// <summary>
/// Tempérament d'une nation synthétique (n° 1926, 2045) : un biais de jugement, qui règle ses choix sur la carte.
/// La neutre des pages de conception est <see cref="Balanced"/>, la téméraire <see cref="Aggressive"/>.
/// </summary>
public enum NationTemper
{
    Prudent,
    Balanced,
    Aggressive,
    /// <summary>Change d'humeur : à chaque phase, elle juge comme l'une des trois autres (n° 2046).</summary>
    Chaotic,
}

/// <summary>Sorte d'objectif d'une nation sur la carte (n° 1926).</summary>
public enum ObjectiveKind
{
    /// <summary>Fonder une colonie dans un système sauvage.</summary>
    Colonise,
    /// <summary>Tenir une province menacée ou une colonie à soi.</summary>
    Defend,
    /// <summary>Disputer une colonie étrangère en cours.</summary>
    Contest,
    /// <summary>Reconnaître un système sauvage mal connu.</summary>
    Scout,
}

/// <summary>Objectif retenu par une nation : sa sorte, son lieu et sa note sur 100 (n° 1927).</summary>
public sealed record Objective(ObjectiveKind Kind, string System, double Score);

/// <summary>Force étrangère vue : où, quand, et les modèles de ses vaisseaux.</summary>
public sealed record Sighting(string Force, string Nation, string System, long Cycle, IReadOnlyList<string> Designs);

/// <summary>Colonie étrangère vue dans un système, et le cycle où elle l'a été.</summary>
public sealed record KnownColony(string System, string Nation, long Cycle);

/// <summary>
/// Ce qu'une nation synthétique retient d'une décision à l'autre (n° 1926) : le dernier état connu et daté des lieux,
/// et ses objectifs en cours. Elle fait partie de la sauvegarde : une partie reprise décide comme une partie jouée
/// d'une traite.
/// </summary>
public sealed class NationMemory
{
    private readonly SortedDictionary<string, long> _seen = new(StringComparer.Ordinal);

    /// <summary>Dernier cycle où la nation a vu chaque système ; l'ordre reste ordinal, aussi après une relecture.</summary>
    public SortedDictionary<string, long> Seen { get => _seen; init => _seen = new(value, StringComparer.Ordinal); }
    public List<Sighting> Sightings { get; init; } = [];
    public List<KnownColony> Colonies { get; init; } = [];
    public List<Objective> Objectives { get; set; } = [];
    /// <summary>Humeur d'une nation chaotique : le tempérament dont elle a pris toutes les valeurs (n° 2046) ; null pour les autres.</summary>
    public NationTemper? Mood { get; set; }
    /// <summary>Phase de 40 cycles, comptée depuis 0, où cette humeur a été tirée.</summary>
    public long MoodPhase { get; set; } = -1;
}
