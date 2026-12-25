namespace SpaceOpera.Tests;

using System.Text.RegularExpressions;

/// <summary>
/// La documentation technique (docs/technical) suit le code (n° 1950) : chaque lien vers un fichier du dépôt aboutit, et chaque
/// type, membre ou identifiant qu'elle cite existe encore dans les sources. Le test ne juge pas le sens des phrases :
/// une page peut rester fausse en citant des noms justes.
/// </summary>
public class DocumentationTests
{
    private static readonly string Root = RepositoryRoot();

    /// <summary>Tous les mots des sources, et les seuls noms de types déclarés.</summary>
    private static readonly Lazy<(HashSet<string> Words, HashSet<string> Types)> Code = new(ReadCode);

    public static TheoryData<string> Pages()
    {
        var pages = new TheoryData<string> { "README.md" };
        foreach (string file in Directory.GetFiles(Path.Combine(Root, "docs", "technical"), "*.md").Order(StringComparer.Ordinal))
            pages.Add(Path.GetRelativePath(Root, file).Replace('\\', '/'));
        return pages;
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void Every_link_to_the_repository_leads_somewhere(string page)
    {
        string path = Path.Combine(Root, page);
        var broken = Regex.Matches(File.ReadAllText(path), @"\]\(([^)#\s]+)")
            .Select(m => m.Groups[1].Value)
            .Where(link => !link.Contains("://", StringComparison.Ordinal))
            .Where(link => !Path.Exists(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, link))))
            .ToList();
        Assert.True(broken.Count == 0, $"{page} : liens morts : {string.Join(", ", broken)}");
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void Every_name_in_the_text_exists_in_the_code(string page)
    {
        // Hors des blocs de code, un nom entre accents graves qui commence par une majuscule désigne du code.
        string text = Regex.Replace(File.ReadAllText(Path.Combine(Root, page)), "```.*?```", "", RegexOptions.Singleline);
        var unknown = Regex.Matches(text, @"`([A-Z]\w+(?:\.\w+)*)`")
            .Select(m => m.Groups[1].Value).Distinct()
            .Where(name => !name.Split('.').All(Code.Value.Words.Contains))
            .ToList();
        Assert.True(unknown.Count == 0, $"{page} : noms absents du code : {string.Join(", ", unknown)}");
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public void Every_class_diagram_matches_the_code(string page)
    {
        var unknown = new List<string>();
        foreach (Match diagram in Regex.Matches(File.ReadAllText(Path.Combine(Root, page)), "```mermaid\\s+classDiagram(.*?)```", RegexOptions.Singleline))
            foreach (Match type in Regex.Matches(diagram.Groups[1].Value, @"^\s*class (\w+)(?:\s*\{(.*?)^\s*\})?", RegexOptions.Singleline | RegexOptions.Multiline))
            {
                string name = type.Groups[1].Value;
                if (!Code.Value.Types.Contains(name)) unknown.Add(name);
                // Un membre s'écrit « +Type Nom » ou « +Nom(…) Type » : le nom est le dernier mot avant la parenthèse ou la fin.
                foreach (Match member in Regex.Matches(type.Groups[2].Value, @"\+(?:[\w~?\[\]]+ )?(\w+)"))
                    if (!Code.Value.Words.Contains(member.Groups[1].Value)) unknown.Add($"{name}.{member.Groups[1].Value}");
            }
        Assert.True(unknown.Count == 0, $"{page} : diagrammes à corriger : {string.Join(", ", unknown)}");
    }

    private static (HashSet<string>, HashSet<string>) ReadCode()
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        var types = new HashSet<string>(StringComparer.Ordinal);
        var separator = Path.DirectorySeparatorChar;
        var files = new[] { "src", "tests" }
            .SelectMany(folder => Directory.GetFiles(Path.Combine(Root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{separator}obj{separator}", StringComparison.Ordinal));
        foreach (string file in files)
        {
            string code = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(code, @"\w+")) words.Add(m.Value);
            foreach (Match m in Regex.Matches(code, @"\b(?:record struct|record class|class|struct|record|interface|enum) (\w+)")) types.Add(m.Groups[1].Value);
        }
        return (words, types);
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Torpeur.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Torpeur.slnx introuvable");
    }
}
