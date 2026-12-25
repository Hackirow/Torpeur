namespace SpaceOpera.Core.Fleet;

using SpaceOpera.Core.Battle;

/// <summary>Sort d'un vaisseau durable (n° 1815).</summary>
public enum ShipFate { InService, Wreck, Destroyed }

/// <summary>Équipage d'un vaisseau durable (n° 1815) : effectif, expérience de 0 à 100 (n° 1621), cohésion sur 100.</summary>
public sealed class Crew
{
    public int Size { get; set; }
    public int Experience { get; set; } = CrewExperience.Default;
    public int Cohesion { get; set; } = 100;
    /// <summary>
    /// Plafond de l'entraînement de cet équipage, de 10 à 30 selon la qualité de la formation (n° 1819) ; ce qui fixe
    /// la qualité reste à concevoir, d'où 30 par défaut, donné en entrée.
    /// </summary>
    public int TrainingCap { get; set; } = Fleet.CrewTraining.DefaultCap;
}

/// <summary>Ligne de carrière d'un vaisseau : le cycle, ce qui s'est passé, et sa valeur (points gagnés, etc.).</summary>
public sealed record CareerEntry(long Cycle, string Event, int Value);

/// <summary>
/// Vaisseau durable de l'état de partie (n° 1815) : il survit aux batailles. La demande de bataille en fabrique un
/// <see cref="ShipState"/> ; l'issue lui rend un <see cref="ShipBattleReport"/>, dont on tire le gain d'expérience
/// (n° 1700) et une ligne de carrière. Cases détruites et stocks sont rangés dans l'ordre des composants du modèle.
/// </summary>
public sealed class Ship
{
    public required int Id { get; init; }
    /// <summary>Modèle au catalogue (designs.json) et marque (Mk I = 1, n° 1623).</summary>
    public required string Design { get; init; }
    public int Mark { get; set; } = 1;
    public required int Nation { get; init; }
    /// <summary>Formation d'affectation et lieu (système), tels que l'état de partie les nomme.</summary>
    public string? Assignment { get; set; }
    public string? Location { get; set; }
    /// <summary>Cases perdues par composant, dans l'ordre du modèle ; vide = intact.</summary>
    public int[] CellsLost { get; set; } = [];
    /// <summary>Stock de chaque composant, dans l'ordre du modèle ; vide = pleins du modèle.</summary>
    public int[] Stocks { get; set; } = [];
    public Crew Crew { get; init; } = new();
    public Commander? Commander { get; set; }
    public ShipFate Fate { get; set; } = ShipFate.InService;
    public List<CareerEntry> Career { get; init; } = [];

    /// <summary>Copie détachée de l'état de partie : c'est elle qui entre dans une scène (n° 1789).</summary>
    public Ship Copy() => new()
    {
        Id = Id, Design = Design, Mark = Mark, Nation = Nation, Assignment = Assignment, Location = Location,
        CellsLost = [.. CellsLost], Stocks = [.. Stocks],
        Crew = new Crew { Size = Crew.Size, Experience = Crew.Experience, Cohesion = Crew.Cohesion, TrainingCap = Crew.TrainingCap },
        Commander = Commander, Fate = Fate, Career = [.. Career],
    };

    /// <summary>Garde l'état matériel du vaisseau à la sortie d'une bataille : cases perdues et stocks par composant.</summary>
    public void Keep(ShipState after)
    {
        CellsLost = [.. after.Components.Select(c => c.CellsLost)];
        Stocks = [.. after.Components.Select(c => c.Stock)];
    }
}
