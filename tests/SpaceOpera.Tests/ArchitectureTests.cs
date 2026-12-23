namespace SpaceOpera.Tests;

using System.Text.RegularExpressions;

/// <summary>
/// Frontières du code (n° 1793) : aucun moteur ne référence un autre moteur. Les moteurs naval (Battle), terrestre
/// (Ground) et stratégique (Strategy) ne se connaissent pas entre eux ; l'état de partie (State) ne connaît aucun
/// moteur ; seul l'orchestrateur (Scenes) les relie. Le test lit les sources, namespace par namespace.
/// L'état de partie porte les vaisseaux durables (Fleet, n° 1815) : il a donc le droit de référencer Fleet.
/// </summary>
public class ArchitectureTests
{
    private static readonly string[] Engines = ["Battle", "Ground", "Strategy"];

    public static TheoryData<string, string> Forbidden()
    {
        var data = new TheoryData<string, string>();
        foreach (var engine in Engines)
            foreach (var other in Engines.Where(e => e != engine).Append("State").Append("Scenes").Append("Fleet"))
                data.Add(engine, other);
        foreach (var other in Engines.Append("Scenes"))
            data.Add("State", other);
        return data;
    }

    [Theory]
    [MemberData(nameof(Forbidden))]
    public void A_namespace_does_not_reference_a_forbidden_one(string from, string to)
    {
        string folder = Path.Combine(RepositoryRoot(), "src", "SpaceOpera.Core", from);
        var reference = new Regex($@"\bCore\.{to}\b");
        var offenders = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => reference.IsMatch(File.ReadAllText(file)))
            .Select(Path.GetFileName)
            .ToList();
        Assert.True(offenders.Count == 0, $"{from} référence {to} dans : {string.Join(", ", offenders)}");
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Torpeur.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Torpeur.slnx introuvable");
    }
}
