namespace SpaceOpera.Core.State;

/// <summary>
/// Chargement d'un vaisseau colonial (n° 1943) : la base coloniale prend 20 de ses 40 Soutes ; le reste se partage
/// entre colons, réserves et petits édifices adaptés. La préparation d'une colonisation (cadres, budget, matériel,
/// n° 1852) n'est pas codée : la situation donne le chargement, ou la force emporte le chargement type.
/// </summary>
public sealed class ColonyCargo
{
    public const int Holds = 40, BaseHolds = 20, FreeHolds = Holds - BaseHolds;
    public const int ColonistsPerHold = 100, ReservesPerHold = 1000, HoldsPerBuilding = 5;

    public int Colonists { get; init; }
    public SortedDictionary<string, long> Reserves { get; init; } = new(StringComparer.Ordinal);
    /// <summary>Petits édifices adaptés, par sorte (data/buildings.json).</summary>
    public List<string> Buildings { get; init; } = [];

    /// <summary>Soutes prises en plus de la base ; une Soute entamée compte entière.</summary>
    public long HoldsUsed => Up(Colonists, ColonistsPerHold) + Up(Reserves.Values.Sum(), ReservesPerHold) + Buildings.Count * HoldsPerBuilding;

    /// <summary>
    /// Chargement type, qui remplit les 20 Soutes libres (valeur de départ) : 500 colons, six shifts de repas et
    /// quatre de biens, une ferme et une cantina pour ne pas dépendre des réserves.
    /// </summary>
    public static ColonyCargo Standard => new()
    {
        Colonists = 500,
        Reserves = { ["meal"] = 3000, ["goods"] = 2000 },
        Buildings = { "farm", "cantina.meal" },
    };

    private static long Up(long quantity, long perHold) => (quantity + perHold - 1) / perHold;
}
