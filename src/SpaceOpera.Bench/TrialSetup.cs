namespace SpaceOpera.Bench;

using System.Text.Json.Nodes;

/// <summary>Situations d'essai du tournoi (n° 2007, 2021, 2049) : chacune doit profiter à un tempérament.</summary>
public enum Trial
{
    /// <summary>Moyens égaux : aucun tempérament ne doit dominer.</summary>
    Equal,
    /// <summary>Moyens réduits de moitié pour les deux camps : la situation de la prudente.</summary>
    Half,
    /// <summary>Une force de plus au départ pour un camp : la situation de la téméraire.</summary>
    Extra,
    /// <summary>Neuf systèmes sauvages au lieu de cinq, trop pour tout garder : la situation de la chaotique.</summary>
    Nine,
}

/// <summary>
/// Prépare une situation d'essai à partir de la situation de base et de <c>data/trials.json</c>. Le travail se fait sur
/// le texte JSON, avant le chargement : le chargeur contrôle donc la situation obtenue comme n'importe quelle autre.
/// </summary>
public sealed class TrialSetup(string situation, string trials)
{
    private readonly JsonNode _trials = JsonNode.Parse(trials)!;

    /// <summary>Nombre de places de départ écrites d'avance.</summary>
    public int Places => _trials["places"]!.AsArray().Count;

    /// <summary>Situation d'une partie, en JSON.</summary>
    /// <param name="place">Rang de la place des deux systèmes sauvages mobiles.</param>
    /// <param name="favoured">Rang (0 ou 1) de la grande nation qui reçoit une force de plus ; lu par <see cref="Trial.Extra"/> seulement.</param>
    public string Build(Trial trial, int place, int favoured, int seed)
    {
        var root = JsonNode.Parse(situation)!;
        root["seed"] = seed;
        var systems = root["systems"]!.AsArray();
        foreach (var id in _trials["placed"]!.AsArray())
            systems.Single(s => Text(s, "id") == id!.GetValue<string>())!["hex"] = _trials["places"]![place]!.DeepClone();

        switch (trial)
        {
            case Trial.Half: Halve(root); break;
            case Trial.Extra: Reinforce(root, favoured); break;
            case Trial.Nine:
                foreach (var wild in _trials["addedWild"]!.AsArray()) systems.Add(wild!.DeepClone());
                break;
        }
        return root.ToJsonString();
    }

    /// <summary>
    /// Moitié des moyens (Retenu CODE) : chaque force ne garde que son vaisseau de tête, un croiseur, qui vaut la
    /// moitié d'elle ; chaque grande nation perd un vaisseau colonial sur deux et la moitié de son trésor. Le nombre
    /// de forces ne change pas : c'est leur poids qui manque, pas leurs mouvements.
    /// </summary>
    private static void Halve(JsonNode root)
    {
        var kept = new HashSet<int>();
        foreach (var force in root["forces"]!.AsArray())
        {
            int lead = force!["ships"]![0]!.GetValue<int>();
            force["ships"] = new JsonArray(lead);
            kept.Add(lead);
        }
        root["ships"]!.AsArray().RemoveAll(s => !kept.Contains(s!["id"]!.GetValue<int>()));
        foreach (string nation in Majors(root))
        {
            var carriers = root["forces"]!.AsArray().Where(f => Text(f, "nation") == nation && f!["colonyShips"] is not null).ToList();
            foreach (var carrier in carriers.Skip((carriers.Count + 1) / 2)) carrier!.AsObject().Remove("colonyShips");
            var state = root["nations"]!.AsArray().Single(n => Text(n, "id") == nation)!;
            state["money"] = state["money"]!.GetValue<long>() / 2;
        }
    }

    /// <summary>Une force de plus : la copie de la première force du camp, au même port, sans vaisseau colonial.</summary>
    private static void Reinforce(JsonNode root, int favoured)
    {
        string nation = Majors(root)[favoured];
        var forces = root["forces"]!.AsArray();
        var ships = root["ships"]!.AsArray();
        var model = forces.First(f => Text(f, "nation") == nation)!;
        var added = model.DeepClone().AsObject();
        string id = Text(model, "id") + "-extra";
        added["id"] = id;
        added["name"] = Text(model, "name") + " (renfort)";
        added.Remove("colonyShips");

        int next = ships.Max(s => s!["id"]!.GetValue<int>()) + 1;
        var numbers = new JsonArray();
        foreach (var number in model["ships"]!.AsArray())
        {
            var ship = ships.Single(s => s!["id"]!.GetValue<int>() == number!.GetValue<int>())!.DeepClone();
            (ship["id"], ship["assignment"]) = (next, id);
            ships.Add(ship);
            numbers.Add(next++);
        }
        added["ships"] = numbers;
        forces.Add(added);
    }

    /// <summary>Grandes nations, dans l'ordre de la situation.</summary>
    private static List<string> Majors(JsonNode root) =>
        [.. root["nations"]!.AsArray().Where(n => Text(n, "kind") == "major").Select(n => Text(n, "id"))];

    private static string Text(JsonNode? node, string key) => node![key]!.GetValue<string>();
}
