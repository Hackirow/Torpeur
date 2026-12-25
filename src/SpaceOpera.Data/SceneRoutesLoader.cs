namespace SpaceOpera.Data;

using System.Text.Json;
using SpaceOpera.Core.Scenes;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Lecture de la table des scènes (data/scenes.json, n° 1798) : quelle scène traite quel type d'interruption.
/// Un type d'interruption inconnu, une scène sans nom ou un type écrit deux fois arrête le chargement.
/// </summary>
public static class SceneRoutesLoader
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private sealed record File(List<SceneRoute>? Routes);

    public static SceneRoutes Load(string path) => Parse(System.IO.File.ReadAllText(path));

    public static SceneRoutes Parse(string json)
    {
        var routes = JsonSerializer.Deserialize<File>(json, Options)?.Routes ?? [];
        var errors = new List<string>();
        var known = InterruptKind.Decided.Select(k => k.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var route in routes)
        {
            if (!known.Contains(route.Interrupt ?? "")) errors.Add($"scenes.json : type d'interruption inconnu « {route.Interrupt} »");
            if (string.IsNullOrWhiteSpace(route.Scene)) errors.Add($"scenes.json : l'interruption « {route.Interrupt} » n'a pas de scène");
        }
        foreach (var twice in routes.GroupBy(r => r.Interrupt).Where(g => g.Count() > 1))
            errors.Add($"scenes.json : l'interruption « {twice.Key} » est écrite deux fois");
        if (errors.Count > 0) throw new CatalogException(errors);
        return new SceneRoutes(routes);
    }
}
