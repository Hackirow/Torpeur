namespace SpaceOpera.Core.Scenes;

using SpaceOpera.Core.Strategy;

/// <summary>Une ligne de la table des scènes : tel type d'interruption appelle telle scène.</summary>
public sealed record SceneRoute(string Interrupt, string Scene);

/// <summary>
/// Table des scènes (n° 1798) : quelle scène traite quel type d'interruption. Elle vient de data/scenes.json. Un type
/// absent de la table n'appelle aucune scène : seule la joueuse ou le Synthétique y répond.
/// </summary>
public sealed class SceneRoutes(IReadOnlyList<SceneRoute> routes)
{
    public static SceneRoutes Empty { get; } = new([]);

    public IReadOnlyList<SceneRoute> Routes { get; } = routes;

    public string? SceneFor(InterruptKind kind) => Routes.FirstOrDefault(r => r.Interrupt == kind.Id)?.Scene;
}
