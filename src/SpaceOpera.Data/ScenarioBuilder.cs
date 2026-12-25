namespace SpaceOpera.Data;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;

/// <summary>
/// Construit l'état de départ d'une bataille à partir d'un scénario. Les vaisseaux sont numérotés dans l'ordre
/// du fichier (escadres puis vaisseaux), pour que deux variantes d'un même scénario gardent les mêmes tirages.
/// </summary>
public static class ScenarioBuilder
{
    /// <summary>
    /// <paramref name="doctrineBySide"/> remplace la doctrine du fichier pour toutes les escadres d'un camp
    /// (balayages de doctrines dans les lots de duels).
    /// </summary>
    public static BattleState Build(Catalog catalog, ScenarioDef scenario, ulong seed,
        IReadOnlyDictionary<int, string>? doctrineBySide = null)
    {
        var ships = new List<ShipState>();
        var squadrons = new List<SquadronState>();
        var plans = new Dictionary<SquadronId, Core.Plans.PlanProgress>();
        int next = 0;
        foreach (var sq in scenario.Squadrons)
        {
            // Une escadre est un pion (n° 1362, 1385) : ses vaisseaux partent dans l'hexagone et au cap du premier.
            // Retenu (CODE) : les stations, fixes et hors stack, gardent chacune leur position.
            var lead = sq.Ships[0];
            foreach (var ship in sq.Ships)
            {
                bool station = catalog.Designs[ship.Design].IsStation;
                var at = station ? ship : lead;
                var built = ShipBuilder.Create(catalog, next++, sq.Side, sq.Id, ship.Design, at.Position,
                    at.HeadingDegrees * Math.PI / 180);
                built.Experience = sq.Experience; // le scénario donne l'expérience par escadre (Retenu CODE)
                ships.Add(built);
            }
            var state = new SquadronState
            {
                Id = new SquadronId(sq.Id), Side = new SideId(sq.Side), Mission = sq.Mission, Waypoints = [.. sq.Waypoints],
                Commander = sq.Commander ?? new Commander(), Echelon = sq.Echelon, Emission = sq.Emission, CrewExperience = sq.Experience,
            };
            string doctrine = doctrineBySide is not null && doctrineBySide.TryGetValue(sq.Side, out var d) ? d : sq.Doctrine;
            state.ApplyDoctrine(catalog.Doctrine(doctrine));
            if (sq.Maneuver is { } maneuver) { state.Maneuver = maneuver; state.Figure = maneuver; }
            state.EngagementRange = sq.EngagementRange;
            squadrons.Add(state);
            // Plan donné par le scénario (n° 737) : il commence au premier impulse.
            if (sq.Plan is { } planId) plans[state.Id] = new Core.Plans.PlanProgress { Plan = catalog.Plan(planId) };
        }
        var emergences = (scenario.Emergence is { } first ? [first] : Array.Empty<ScenarioEmergence>()).Concat(scenario.MoreEmergences)
            .Select(e => new EmergenceZone(e.Center, e.Radius, new SideId(e.Side), ships.Where(s => s.Side.Value == e.Side).Sum(s => s.Mass)))
            .ToList();
        var relations = new SideRelations();
        foreach (var p in scenario.Postures) relations.Set(new SideId(p.SideA), new SideId(p.SideB), p.Posture);
        foreach (var r in scenario.Engagements) relations.SetRule(new SideId(r.Side), r.Rule);
        return new BattleState
        {
            Seed = seed,
            MaxImpulses = scenario.MaxImpulses,
            Ships = ships,
            Squadrons = squadrons,
            Plans = plans,
            Defender = scenario.Defender is { } def ? new SideId(def) : null,
            ExitPoints = [.. scenario.ExitPoints],
            ExitRadius = scenario.ExitRadius,
            ClutterPercent = scenario.ClutterPercent,
            Emergences = emergences,
            Relations = relations,
        };
    }

    /// <summary>Points engagés par camp, pour le budget et l'export.</summary>
    public static IReadOnlyDictionary<int, int> PointsBySide(Catalog catalog, ScenarioDef scenario) =>
        scenario.Squadrons.GroupBy(q => q.Side).OrderBy(g => g.Key).ToDictionary(g => g.Key,
            g => g.SelectMany(q => q.Ships).Sum(s => (int)Math.Round(DesignStats.Compute(catalog.Designs[s.Design], catalog).Points)));

    public static IEnumerable<string> Validate(ScenarioDef scenario, Catalog catalog)
    {
        string id = scenario.Id;
        if (scenario.DurationCycles is < ScenarioDef.MinDurationCycles or > ScenarioDef.MaxDurationCycles)
            yield return $"{id} : durationCycles doit être entre {ScenarioDef.MinDurationCycles} et {ScenarioDef.MaxDurationCycles} cycles (n° 1223)";
        if (scenario.MaxImpulses <= 0) yield return $"{id} : la limite d'impulses doit être positive";
        if (scenario.Seeds <= 0) yield return $"{id} : seeds doit être positif";
        if (scenario.Squadrons.Count == 0) yield return $"{id} : aucune escadre";
        foreach (var dup in scenario.Squadrons.GroupBy(q => q.Id).Where(g => g.Count() > 1))
            yield return $"{id} : escadre {dup.Key} en double";
        var sides = scenario.Squadrons.Select(q => q.Side).ToHashSet();
        if (scenario.Defender is { } def && !sides.Contains(def)) yield return $"{id} : défenseur {def} sans escadre";
        if (scenario.Emergence is { } e && !sides.Contains(e.Side)) yield return $"{id} : camp émergent {e.Side} sans escadre";
        foreach (var m in scenario.MoreEmergences.Where(m => !sides.Contains(m.Side)))
            yield return $"{id} : camp émergent {m.Side} sans escadre";
        foreach (var p in scenario.Postures.Where(p => p.SideA == p.SideB || !sides.Contains(p.SideA) || !sides.Contains(p.SideB)))
            yield return $"{id} : posture entre {p.SideA} et {p.SideB} invalide";
        foreach (var r in scenario.Engagements.Where(r => !sides.Contains(r.Side)))
            yield return $"{id} : règle d'engagement du camp {r.Side} sans escadre";
        foreach (var sq in scenario.Squadrons)
        {
            if (sq.Ships.Count == 0) yield return $"{id} : escadre {sq.Id} sans vaisseau";
            if (sq.Commander is { Rank: { } rank } && rank is < MilitaryRank.Rank1 or > MilitaryRank.Rank9)
                yield return $"{id} : escadre {sq.Id}, grade {(int)rank} hors de 1 à 9";
            if (sq.Commander is { } c && new[] { c.Charisma, c.Squadron, c.Perception, c.Astrogation }.Any(v => v is < 0 or > 100))
                yield return $"{id} : commandant de l'escadre {sq.Id} hors de 0 à 100";
            if (sq.Experience is < 0 or > CrewExperience.Max)
                yield return $"{id} : expérience de l'escadre {sq.Id} hors de 0 à 100";
            if (sq.Plan is { } plan && !catalog.Plans.ContainsKey(plan))
                yield return $"{id} : escadre {sq.Id}, plan inconnu {plan}";
            if (!catalog.Doctrines.ContainsKey(sq.Doctrine) && sq.Doctrine != Doctrine.Standard.Id)
                yield return $"{id} : doctrine inconnue {sq.Doctrine}";
            foreach (var ship in sq.Ships.Where(s => !catalog.Designs.ContainsKey(s.Design)))
                yield return $"{id} : modèle inconnu {ship.Design}";
        }
        if (scenario.Budget is { } budget && scenario.Squadrons.SelectMany(q => q.Ships).All(s => catalog.Designs.ContainsKey(s.Design)))
            foreach (var (side, points) in PointsBySide(catalog, scenario).Where(kv => kv.Value > budget))
                yield return $"{id} : camp {side} engage {points} points pour un budget de {budget}";
    }
}
