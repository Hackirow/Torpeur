namespace SpaceOpera.Core.State;

using SpaceOpera.Core.Fleet;

/// <summary>
/// État de partie unique (n° 1790) : tout ce qu'une partie en cours contient. Une situation et une sauvegarde ont le
/// même format (n° 1789) : ce que <see cref="World"/> porte est exactement ce que le fichier porte. Les listes gardent
/// l'ordre du fichier, qui sert d'ordre de parcours dans les règles (déterminisme).
/// </summary>
public sealed class World
{
    public required string Id { get; init; }
    /// <summary>Graine de la partie : tout tirage passe par Rng.Draw avec elle.</summary>
    public required ulong Seed { get; init; }
    /// <summary>Prochain cycle à jouer.</summary>
    public long Cycle { get; set; }

    public required IReadOnlyList<Constellation> Constellations { get; init; }
    public required IReadOnlyList<StarSystem> Systems { get; init; }
    public required IReadOnlyList<Tunnel> Tunnels { get; init; }
    /// <summary>Nations. La liste grandit quand une colonie contestée devient indépendante (n° 1954).</summary>
    public required List<Nation> Nations { get; init; }
    /// <summary>Régions. La liste grandit quand une colonie devient la première province d'une nation dans une constellation.</summary>
    public required List<Region> Regions { get; init; }
    public IReadOnlyList<League> Leagues { get; init; } = [];
    /// <summary>Relations entre nations (n° 1744). Deux nations sans ligne n'ont ni mémoire ni traité.</summary>
    public List<Relation> Relations { get; init; } = [];
    public List<Force> Forces { get; init; } = [];
    /// <summary>Colonies en cours d'installation (n° 1851), dans l'ordre de leur fondation.</summary>
    public List<Colony> Colonies { get; init; } = [];
    /// <summary>Planètes habitées. La liste grandit quand une colonie est fondée ; elle ne perd jamais une planète.</summary>
    public List<Planet> Planets { get; init; } = [];
    /// <summary>Cargaisons en route (n° 1838), dans l'ordre de leur départ.</summary>
    public List<Shipment> Shipments { get; init; } = [];
    /// <summary>Derniers rapports remis (n° 1869) : un par nation et par domaine, ceux du dernier shift terminé.</summary>
    public List<Report> Reports { get; init; } = [];
    /// <summary>Rapports du shift en cours, en cours d'écriture. Ils font partie de la sauvegarde : une partie reprise en plein shift ne perd aucun fait.</summary>
    public List<Report> ReportDrafts { get; init; } = [];
    /// <summary>
    /// Vaisseaux durables (n° 1815). Leur nation est le rang de la nation dans <see cref="Nations"/>, leur affectation
    /// l'identifiant de leur force, leur lieu le système où est cette force (null en route).
    /// </summary>
    public List<Ship> Ships { get; init; } = [];

    public StarSystem System(string id) => Systems.First(s => s.Id == id);

    public Nation Nation(string id) => Nations.First(n => n.Id == id);

    /// <summary>Relation entre deux nations, ou null si rien ne les lie encore.</summary>
    public Relation? RelationOf(string a, string b) => Relations.FirstOrDefault(r => r.Links(a, b));

    public Force Force(string id) => Forces.First(f => f.Id == id);

    public Ship Ship(int id) => Ships.First(s => s.Id == id);

    /// <summary>Vaisseaux d'une force, dans l'ordre de sa liste.</summary>
    public IEnumerable<Ship> ShipsOf(Force force) => force.Ships.Select(Ship);

    public Planet Planet(string id) => Planets.First(p => p.Id == id);

    public Tunnel Tunnel(string id) => Tunnels.First(t => t.Id == id);

    /// <summary>Forces présentes dans un système, dans l'ordre du fichier.</summary>
    public IEnumerable<Force> ForcesIn(string system) => Forces.Where(f => f.Location == system);

    /// <summary>Systèmes d'une constellation, dans l'ordre du fichier.</summary>
    public IEnumerable<StarSystem> SystemsIn(string constellation) => Systems.Where(s => s.Constellation == constellation);

    /// <summary>Provinces d'une nation : les systèmes qu'elle tient.</summary>
    public IEnumerable<StarSystem> ProvincesOf(string nation) => Systems.Where(s => s.Owner == nation);

    /// <summary>Tunnels qui débouchent dans une constellation.</summary>
    public IEnumerable<Tunnel> TunnelsFrom(string constellation) => Tunnels.Where(t => t.OtherEnd(constellation) is not null);
}
