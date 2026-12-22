namespace SpaceOpera.Core.Scenes;

using SpaceOpera.Core.Journal;
using SpaceOpera.Core.State;
using SpaceOpera.Core.Strategy;

/// <summary>
/// Appel d'une scène : la scène à jouer, l'interruption qui la cause, le cycle, le lieu (identifiant de système, s'il
/// y en a un) et les objets concernés. Plusieurs interruptions d'un même lieu au même cycle font un seul appel
/// (n° 1807) : leurs objets sont réunis dans <see cref="Subjects"/>.
/// </summary>
public sealed record SceneCall(string Scene, InterruptKind Cause, long Cycle, string? Place, IReadOnlyList<int> Subjects);

/// <summary>
/// Entrée d'une scène : des données copiées depuis l'état de partie, jamais un lien vers lui. C'est ce qui fait de la
/// scène une boîte noire (n° 1789).
/// </summary>
public abstract record SceneInput(SceneCall Call);

/// <summary>
/// Sortie d'une scène : ses résultats, et la liste des objets de l'état de partie qu'elle va modifier (par exemple
/// « ship:12 » ou « system:c6 »). Deux sorties qui touchent un même objet s'appliquent dans un ordre tiré (n° 1807).
/// </summary>
public abstract record SceneOutput(SceneCall Call, IReadOnlyList<string> Touches);

/// <summary>
/// Une scène (n° 1789, 1791) : un moteur chargé avec un contexte. Elle se joue en trois temps, que l'orchestrateur
/// enchaîne :
/// <list type="number">
/// <item><see cref="Prepare"/> lit l'état de partie et en copie ce dont la scène a besoin ;</item>
/// <item><see cref="Play"/> fait les calculs, sans accès à l'état de partie : c'est la boîte noire ;</item>
/// <item><see cref="Apply"/> écrit les résultats dans l'état de partie.</item>
/// </list>
/// Un banc d'essai peut appeler <see cref="Play"/> seul, sur une entrée écrite à la main.
/// </summary>
public interface IScene
{
    /// <summary>Nom de la scène, celui de la table des scènes (data/scenes.json).</summary>
    string Name { get; }

    SceneInput Prepare(World snapshot, SceneCall call);

    SceneOutput Play(SceneInput input, BattleJournal journal);

    void Apply(World world, SceneOutput output, BattleJournal journal);
}
