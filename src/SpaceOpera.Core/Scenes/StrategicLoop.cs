namespace SpaceOpera.Core.Scenes;

using SpaceOpera.Core.Colonisation;
using SpaceOpera.Core.Diplomacy;
using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Movement;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Boucle stratégique de la tranche 2 : les systèmes de cycle, dans l'ordre du n° 1818. Chaque système lit ce que les
/// précédents viennent de produire. C'est le seul endroit qui connaît tous les domaines : l'application centrale et
/// les tests de boucle passent par ici, pour jouer exactement la même partie.
/// </summary>
public static class StrategicLoop
{
    /// <summary>
    /// Les systèmes de cycle, dans l'ordre : déplacements, production, marché et commerce, colonisation, diplomatie,
    /// entraînement. Le septième, les rapports des ministres, n'est pas encore codé.
    /// </summary>
    public static IReadOnlyList<ICycleSystem> Systems(World world, IReadOnlyDictionary<string, BuildingDef> buildings) =>
    [
        new MovementSystem(world),
        new ProductionSystem(world, buildings),
        new MarketSystem(world, buildings),
        new ColonisationSystem(world),
        new DiplomacySystem(world),
        CrewTraining.For(world),
    ];

    /// <summary>Orchestrateur prêt à jouer la boucle sur un état de partie. La table des scènes est vide pour l'instant.</summary>
    public static Orchestrator Create(World world, IReadOnlyDictionary<string, BuildingDef> buildings, InterruptOptions? options = null) =>
        new(world, Systems(world, buildings), SceneRoutes.Empty, [], options);

    /// <summary>
    /// Ordre de mouvement donné à une force, écrit au journal de la boucle. Rend false si la force est déjà en route
    /// ou déjà sur place (n° 179).
    /// </summary>
    public static bool OrderMove(Orchestrator orchestrator, string force, string destination) =>
        new MovementSystem(orchestrator.World).Order(force, destination, orchestrator.Journal);
}
