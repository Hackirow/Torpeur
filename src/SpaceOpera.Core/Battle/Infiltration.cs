namespace SpaceOpera.Core.Battle;

using SpaceOpera.Core.Definitions;

/// <summary>
/// Posture d'infiltration (n° 752) : la formation dégrade (Reduced) ou coupe (Silent) ses propulseurs, son générateur
/// et ses déflecteurs pour abaisser sa signature. Elle voit sans être vue, au prix de sa vitesse, de son énergie et de
/// ses défenses. Ses senseurs passent en tête de la priorité énergétique, pour voir sans être vue. Valeurs Retenu CODE, à équilibrer par duels.
/// <list type="bullet">
/// <item>Reduced : générateur à 50 %, poussée à 50 %, régénération des déflecteurs à 50 %, énergie au repos 2.</item>
/// <item>Silent : générateur à 25 %, propulseurs et déflecteurs coupés (la formation dérive sur sa lancée, ses
/// déflecteurs gardent leur charge sans se régénérer), énergie au repos 1.</item>
/// </list>
/// Tirer ou lancer reste possible dans la limite du générateur, et l'énergie dépensée compte dans la signature.
/// </summary>
public static class Infiltration
{
    public static int GeneratorPercent(Emission emission) => emission switch
    {
        Emission.Reduced => 50,
        Emission.Silent => 25,
        _ => 100,
    };

    public static int ThrustPercent(Emission emission) => emission switch
    {
        Emission.Reduced => 50,
        Emission.Silent => 0,
        _ => 100,
    };

    public static int ShieldRegenPercent(Emission emission) => emission switch
    {
        Emission.Reduced => 50,
        Emission.Silent => 0,
        _ => 100,
    };

    /// <summary>En infiltration, les senseurs sont servis avant tout le reste ; les autres usages gardent l'ordre de la doctrine.</summary>
    public static int Priority(ComponentState module, int doctrineRank) =>
        doctrineRank != int.MaxValue && module.Def.EffectsOf<Sensor>().Any() ? -1 : doctrineRank;

    /// <summary>Énergie minimale vue sur la cible : 40 au repos (<see cref="Detection.RestingEnergy"/>), 20 réduite, 10 silencieuse (base 100).</summary>
    public static int RestingEnergy(Emission emission) => emission switch
    {
        Emission.Reduced => 20,
        Emission.Silent => 10,
        _ => Detection.RestingEnergy,
    };
}
