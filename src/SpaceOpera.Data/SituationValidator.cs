namespace SpaceOpera.Data;

using SpaceOpera.Core.State;

/// <summary>
/// Contrôles d'une situation : identifiants uniques, renvois connus, un objet par hexagone stellaire (n° 1271),
/// aucune constellation isolée et galaxie connexe par les tunnels (n° 1280), capitales tenues par leur nation
/// (n° 1797), ligue faite de nations mineures (n° 1808). Rend la liste des fautes, vide si tout va bien.
/// </summary>
public static class SituationValidator
{
    public static IReadOnlyList<string> Validate(World world)
    {
        var errors = new List<string>();
        Unique(errors, "constellation", world.Constellations.Select(c => c.Id));
        Unique(errors, "système", world.Systems.Select(s => s.Id));
        Unique(errors, "tunnel", world.Tunnels.Select(t => t.Id));
        Unique(errors, "nation", world.Nations.Select(n => n.Id));
        Unique(errors, "ligue", world.Leagues.Select(l => l.Id));

        var constellations = world.Constellations.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var nations = world.Nations.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var systems = world.Systems.ToDictionary(s => s.Id, StringComparer.Ordinal);

        foreach (var s in world.Systems)
        {
            if (!constellations.Contains(s.Constellation)) errors.Add($"{s.Id} : constellation inconnue {s.Constellation}");
            if (s.Owner is not null && !nations.ContainsKey(s.Owner)) errors.Add($"{s.Id} : nation inconnue {s.Owner}");
        }

        foreach (var t in world.Tunnels)
        {
            foreach (var mouth in new[] { t.A, t.B })
                if (!constellations.Contains(mouth.Constellation)) errors.Add($"{t.Id} : constellation inconnue {mouth.Constellation}");
            if (t.A.Constellation == t.B.Constellation)
                errors.Add($"{t.Id} : un tunnel relie deux constellations différentes (n° 1830)");
        }

        // Un seul objet par hexagone stellaire : système ou embouchure (n° 1271).
        var places = world.Systems.Select(s => (s.Constellation, s.Hex, Name: s.Id))
            .Concat(world.Tunnels.SelectMany(t => new[] { (t.A.Constellation, t.A.Hex, Name: t.Id), (t.B.Constellation, t.B.Hex, Name: t.Id) }));
        foreach (var crowded in places.GroupBy(p => (p.Constellation, p.Hex)).Where(g => g.Count() > 1))
            errors.Add($"{crowded.Key.Constellation} {crowded.Key.Hex} : plusieurs objets sur le même hexagone ({string.Join(", ", crowded.Select(p => p.Name))})");

        foreach (var c in world.Constellations.Where(c => !world.TunnelsFrom(c.Id).Any()))
            if (world.Constellations.Count > 1) errors.Add($"{c.Id} : constellation isolée, sans tunnel");
        if (errors.Count == 0 && !Connected(world))
            errors.Add("la galaxie n'est pas connexe : une constellation n'a aucun chemin vers les autres (n° 1280)");

        foreach (var n in world.Nations)
        {
            if (!systems.TryGetValue(n.Capital, out var capital)) errors.Add($"{n.Id} : capitale inconnue {n.Capital}");
            else if (capital.Owner != n.Id) errors.Add($"{n.Id} : sa capitale {n.Capital} ne lui appartient pas");
        }

        Unique(errors, "région", world.Regions.Select(r => r.Nation + "/" + r.Constellation));
        foreach (var r in world.Regions)
        {
            if (!systems.TryGetValue(r.Capital, out var capital)) errors.Add($"région {r.Nation}/{r.Constellation} : capitale inconnue {r.Capital}");
            else if (capital.Owner != r.Nation || capital.Constellation != r.Constellation)
                errors.Add($"région {r.Nation}/{r.Constellation} : sa capitale {r.Capital} n'est pas une de ses provinces");
        }
        // Toute nation présente dans une constellation y a sa région (n° 1797).
        foreach (var held in world.Systems.Where(s => s.Owner is not null).Select(s => (Nation: s.Owner!, s.Constellation)).Distinct())
            if (!world.Regions.Any(r => r.Nation == held.Nation && r.Constellation == held.Constellation))
                errors.Add($"{held.Nation} tient des systèmes dans {held.Constellation} sans y avoir de région");

        foreach (var l in world.Leagues)
            foreach (var m in l.Members)
                if (!nations.TryGetValue(m, out var member)) errors.Add($"{l.Id} : membre inconnu {m}");
                else if (member.Kind != NationKind.Minor) errors.Add($"{l.Id} : {m} n'est pas une nation mineure (n° 1808)");

        foreach (var n in world.Nations.Where(n => n.Position is not null))
            if (n.Position!.Count != Nation.Axes || n.Position.Any(v => v is < -2 or > 2))
                errors.Add($"{n.Id} : une position compte six axes, de -2 à 2 (n° 1577, 1579)");

        foreach (var f in world.Forces.Where(f => f.ColonyShips < 0))
            errors.Add($"{f.Id} : nombre de vaisseaux coloniaux négatif");
        foreach (var f in world.Forces.Where(f => f.ColonyCargo is { } cargo && (cargo.Colonists <= 0 || cargo.HoldsUsed > ColonyCargo.FreeHolds)))
            errors.Add($"{f.Id} : un vaisseau colonial emporte des colons et n'a que {ColonyCargo.FreeHolds} Soutes libres (n° 1943)");
        Unique(errors, "colonie", world.Colonies.Select(c => c.System));
        foreach (var c in world.Colonies)
        {
            if (!nations.ContainsKey(c.Nation)) errors.Add($"colonie de {c.System} : nation inconnue {c.Nation}");
            if (!systems.TryGetValue(c.System, out var site)) errors.Add($"colonie : système inconnu {c.System}");
            else if (!site.IsWild) errors.Add($"colonie de {c.System} : le système n'est pas sauvage (n° 1851)");
            if (c.CyclesLeft <= 0) errors.Add($"colonie de {c.System} : décompte nul ou négatif");
        }

        foreach (var n in world.Nations)
            if (n.ExportShare is < 0 or > 100 || n.ImportShare is < 0 or > 100)
                errors.Add($"{n.Id} : une part d'export ou d'import va de 0 à 100 (n° 1838)");
        foreach (var p in world.Planets.Where(p => p.Inhabitants < 0))
            errors.Add($"{p.Id} : nombre d'habitants négatif");
        foreach (var s in world.Shipments)
        {
            foreach (var id in new[] { s.From, s.To }.Where(id => world.Planets.All(p => p.Id != id)))
                errors.Add($"cargaison de {s.Resource} : planète inconnue {id}");
            if (s.Quantity <= 0) errors.Add($"cargaison de {s.Resource} : quantité nulle ou négative");
        }

        Unique(errors, "relation", world.Relations.Select(r => string.CompareOrdinal(r.A, r.B) < 0 ? r.A + "/" + r.B : r.B + "/" + r.A));
        foreach (var r in world.Relations)
        {
            if (r.A == r.B) errors.Add($"relation {r.A}/{r.B} : une relation lie deux nations différentes");
            foreach (var id in new[] { r.A, r.B }.Where(id => !nations.ContainsKey(id)))
                errors.Add($"relation {r.A}/{r.B} : nation inconnue {id}");
            if (r.Treaties.Distinct().Count() != r.Treaties.Count) errors.Add($"relation {r.A}/{r.B} : traité en double");
            foreach (var act in r.Memory.Where(act => act.Value == 0 || Math.Abs(act.Value) > 20))
                errors.Add($"relation {r.A}/{r.B} : l'acte {act.Kind} pèse {act.Value}, hors de ±1 à ±20 (n° 1744)");
        }

        Unique(errors, "force", world.Forces.Select(f => f.Id));
        foreach (var f in world.Forces)
        {
            if (!nations.ContainsKey(f.Nation)) errors.Add($"{f.Id} : nation inconnue {f.Nation}");
            if (f.Location is not null && !systems.ContainsKey(f.Location)) errors.Add($"{f.Id} : système inconnu {f.Location}");
            if (f.Planned is { } planned && !systems.ContainsKey(planned.Destination)) errors.Add($"{f.Id} : départ prévu vers un système inconnu {planned.Destination}");
            if (f.Location is null == (f.Route.Count == 0)) errors.Add($"{f.Id} : une force est dans un système ou en route, pas les deux");
            if (f.DiveSpeed < 1) errors.Add($"{f.Id} : vitesse de plongée nulle");
        }
        Unique(errors, "vaisseau", world.Ships.Select(s => s.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        foreach (var ship in world.Ships)
        {
            if (ship.Nation < 0 || ship.Nation >= world.Nations.Count) errors.Add($"vaisseau {ship.Id} : nation inconnue {ship.Nation}");
            var owner = world.Forces.Where(f => f.Ships.Contains(ship.Id)).ToList();
            if (owner.Count > 1) errors.Add($"vaisseau {ship.Id} : affecté à plusieurs forces");
            if (owner.Count == 1 && (owner[0].Id != ship.Assignment || owner[0].Location != ship.Location))
                errors.Add($"vaisseau {ship.Id} : affectation ou lieu différent de sa force {owner[0].Id}");
            if (owner.Count == 1 && ship.Nation < world.Nations.Count && ship.Nation >= 0 && world.Nations[ship.Nation].Id != owner[0].Nation)
                errors.Add($"vaisseau {ship.Id} : nation différente de celle de sa force {owner[0].Id}");
        }
        foreach (var f in world.Forces)
            foreach (int id in f.Ships.Where(id => world.Ships.All(s => s.Id != id)))
                errors.Add($"{f.Id} : vaisseau inconnu {id}");

        Unique(errors, "planète", world.Planets.Select(p => p.Id));
        Unique(errors, "édifice", world.Planets.SelectMany(p => p.Buildings).Select(b => b.Id));
        // Une planète qui nomme son élément occupe un corps solide de son système (n° 1845) ; tant que le système
        // n'est ni écrit ni tiré, le renvoi ne peut pas être contrôlé.
        Unique(errors, "élément", world.Systems.SelectMany(sys => sys.Bodies).Select(b => b.Id));
        foreach (var p in world.Planets.Where(p => p.Body is not null))
            if (systems.TryGetValue(p.System, out var home) && home.Star is not null)
            {
                var body = home.Bodies.FirstOrDefault(b => b.Id == p.Body);
                if (body is null) errors.Add($"{p.Id} : élément inconnu {p.Body} dans {p.System}");
                else if (body.Kind == BodyKind.GasGiant) errors.Add($"{p.Id} : une géante gazeuse n'a aucun district (n° 1847)");
            }
        foreach (var p in world.Planets)
        {
            if (!systems.ContainsKey(p.System)) errors.Add($"{p.Id} : système inconnu {p.System}");
            foreach (var stock in p.Stocks.Where(s => s.Value < 0)) errors.Add($"{p.Id} : stock négatif de {stock.Key}");
            foreach (var b in p.Buildings.Where(b => b.Teams < 0)) errors.Add($"{b.Id} : nombre d'équipes négatif");
        }
        foreach (var t in world.Tunnels.Where(t => t.Line < 1)) errors.Add($"{t.Id} : ligne de tunnel sans longueur");

        return errors;
    }

    private static void Unique(List<string> errors, string what, IEnumerable<string> ids)
    {
        foreach (var dup in ids.GroupBy(id => id, StringComparer.Ordinal).Where(g => g.Count() > 1))
            errors.Add($"{what} en double : {dup.Key}");
    }

    /// <summary>Parcours en largeur des constellations par les tunnels, dans l'ordre du fichier.</summary>
    private static bool Connected(World world)
    {
        if (world.Constellations.Count == 0) return true;
        var seen = new HashSet<string>(StringComparer.Ordinal) { world.Constellations[0].Id };
        var queue = new Queue<string>(seen);
        while (queue.Count > 0)
        {
            string current = queue.Dequeue();
            foreach (var t in world.TunnelsFrom(current))
                if (seen.Add(t.OtherEnd(current)!.Value.Constellation)) queue.Enqueue(t.OtherEnd(current)!.Value.Constellation);
        }
        return seen.Count == world.Constellations.Count;
    }
}
