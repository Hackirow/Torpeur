namespace SpaceOpera.Core.Scenes;

using SpaceOpera.Core.Colonisation;
using SpaceOpera.Core.Diplomacy;
using SpaceOpera.Core.Economy;
using SpaceOpera.Core.Fleet;
using SpaceOpera.Core.Generation;
using SpaceOpera.Core.Movement;
using SpaceOpera.Core.Reports;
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
    /// entraînement, rapports des ministres. Les rapports passent en dernier : ils lisent ce que les autres ont écrit.
    /// </summary>
    public static IReadOnlyList<ICycleSystem> Systems(World world, IReadOnlyDictionary<string, BuildingDef> buildings, MarketRules market,
        GenerationRules? generation = null) =>
    [
        new MovementSystem(world),
        new ProductionSystem(world, buildings, generation),
        new MarketSystem(world, buildings, market),
        new ColonisationSystem(world, generation),
        new DiplomacySystem(world),
        new CrewTraining(world, buildings),
        new ReportSystem(world),
    ];

    /// <summary>Orchestrateur prêt à jouer la boucle sur un état de partie.</summary>
    /// <param name="market">Réserves que le marché vise (data/market.json).</param>
    /// <param name="generation">Règles de génération : avec elles, les centrales suivent le soleil et le vent de leur lieu (n° 1914).</param>
    /// <param name="routes">Table des scènes (data/scenes.json) ; sans elle, aucune interruption n'appelle de scène.</param>
    /// <param name="scenes">Scènes que la table peut appeler.</param>
    public static Orchestrator Create(World world, IReadOnlyDictionary<string, BuildingDef> buildings, MarketRules market, InterruptOptions? options = null,
        GenerationRules? generation = null, SceneRoutes? routes = null, IReadOnlyList<IScene>? scenes = null) =>
        new(world, Systems(world, buildings, market, generation), routes ?? SceneRoutes.Empty, scenes ?? [], options);

    /// <summary>
    /// Ordre de mouvement donné à une force, écrit au journal de la boucle. Rend false si la force est déjà en route
    /// ou déjà sur place (n° 179).
    /// </summary>
    /// <param name="departAt">Cycle du départ, pour faire arriver plusieurs forces ensemble (n° 1928) ; sinon tout de suite.</param>
    public static bool OrderMove(Orchestrator orchestrator, string force, string destination, long? departAt = null) =>
        new MovementSystem(orchestrator.World).Order(force, destination, orchestrator.Journal, departAt);

    /// <summary>Parts d'export et d'import d'une nation, de 0 à 100 (n° 1838), écrites au journal si elles changent.</summary>
    public static bool OrderShares(Orchestrator orchestrator, string nation, int export, int import)
    {
        var world = orchestrator.World;
        var target = world.Nation(nation);
        (export, import) = (Math.Clamp(export, 0, 100), Math.Clamp(import, 0, 100));
        if (target.ExportShare == export && target.ImportShare == import) return false;
        (target.ExportShare, target.ImportShare) = (export, import);
        int rank = Enumerable.Range(0, world.Nations.Count).First(i => world.Nations[i].Id == nation);
        orchestrator.Journal.Add((int)Math.Min(int.MaxValue, world.Cycle), "Orders", "SharesSet", rank, -1, null, export, import);
        return true;
    }

    /// <summary>Exercices : la nation paie en condensat un meilleur entraînement à quai, ou y renonce (n° 1936, 1938).</summary>
    public static bool OrderExercises(Orchestrator orchestrator, string nation, bool on)
    {
        var world = orchestrator.World;
        var target = world.Nation(nation);
        if (target.Exercises == on) return false;
        target.Exercises = on;
        int rank = Enumerable.Range(0, world.Nations.Count).First(i => world.Nations[i].Id == nation);
        orchestrator.Journal.Add((int)Math.Min(int.MaxValue, world.Cycle), "Orders", "ExercisesSet", rank, -1, null, on ? 1 : 0);
        return true;
    }

    /// <summary>Annule un départ prévu : la force reste où elle est. Sans effet sur une force déjà en route (n° 179).</summary>
    public static void CancelMove(Orchestrator orchestrator, string force)
    {
        var world = orchestrator.World;
        var target = world.Force(force);
        if (target.Planned is null) return;
        target.Planned = null;
        orchestrator.Journal.Add((int)Math.Min(int.MaxValue, world.Cycle), "Orders", "DepartureCancelled", world.Forces.IndexOf(target), -1, null);
    }

    /// <summary>
    /// Règle d'engagement donnée à une force (n° 1930), écrite au journal de la boucle. Rend false si l'ordre ne change
    /// rien. Le feu libre donné face à une force déjà présente lève le contact au cycle suivant ; le redonner après
    /// une bataille la reprend.
    /// </summary>
    public static bool OrderEngagement(Orchestrator orchestrator, string force, Engagement rule)
    {
        var world = orchestrator.World;
        var target = world.Force(force);
        bool faces = target.Location is { } place && world.ForcesIn(place).Any(f => f.Nation != target.Nation);
        if (target.Engagement == rule && (rule != Engagement.Free || target.SeeksContact || !faces)) return false;
        target.Engagement = rule;
        target.SeeksContact = rule == Engagement.Free;
        orchestrator.Journal.Add((int)Math.Min(int.MaxValue, world.Cycle), "Orders", "EngagementSet:" + rule,
            world.Forces.IndexOf(target), -1, null);
        return true;
    }
}
