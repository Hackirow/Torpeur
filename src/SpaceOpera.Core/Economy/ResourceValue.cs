namespace SpaceOpera.Core.Economy;

/// <summary>
/// Valeur d'une ressource : le travail que contient sa recette (n° 640, 1839). Une équipe compte 100 personnes ;
/// la valeur d'une unité est le travail de l'équipe pendant un shift, plus la valeur des matières consommées,
/// divisé par les unités produites. Elle est tenue en millionièmes de shift de travail, pour rester en entiers.
/// </summary>
public static class ResourceValue
{
    public const int WorkersPerTeam = 100;
    public const long Scale = 1_000_000;

    /// <summary>
    /// Valeur de chaque ressource produite par une fiche. Si deux fiches produisent la même ressource, la première
    /// par identifiant fait foi. L'énergie n'a pas de valeur : elle ne se stocke ni ne s'échange.
    /// </summary>
    public static SortedDictionary<string, long> Of(IReadOnlyDictionary<string, BuildingDef> defs)
    {
        var recipes = new SortedDictionary<string, BuildingDef>(StringComparer.Ordinal);
        foreach (var def in defs.Values.OrderBy(d => d.Id, StringComparer.Ordinal))
            foreach (var resource in def.Outputs.Keys.Where(r => r != ProductionSystem.Energy))
                recipes.TryAdd(resource, def);

        var values = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var resource in recipes.Keys)
            Value(resource, recipes, values, []);
        return values;
    }

    private static long Value(string resource, SortedDictionary<string, BuildingDef> recipes,
        SortedDictionary<string, long> values, HashSet<string> open)
    {
        if (values.TryGetValue(resource, out long known)) return known;
        // Une matière sans recette, ou une recette qui se mord la queue, ne vaut rien.
        if (!recipes.TryGetValue(resource, out var def) || !open.Add(resource)) return 0;

        long work = WorkersPerTeam * Scale;
        foreach (var (input, quantity) in def.Inputs)
            work += quantity * Value(input, recipes, values, open);
        long units = def.Outputs.Where(o => o.Key != ProductionSystem.Energy).Sum(o => (long)o.Value);
        open.Remove(resource);
        return values[resource] = work / units;
    }
}
