namespace SpaceOpera.Ai;

using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;

/// <summary>
/// Portées connues par la fiche de renseignement (n° 769, 1658) : la plus longue portée de chaque modèle, et de chaque
/// catégorie de coque (la plus longue de ses modèles, borne prudente). Un contact identifié donne son modèle, un
/// contact classé sa catégorie ; un contact seulement détecté ne donne rien. Retenu (IA) : la fiche porte sur les
/// modèles engagés dans la bataille, en attendant le renseignement naval complet (n° 743).
/// </summary>
public sealed class IntelSheet
{
    private readonly Dictionary<string, double> _byDesign = new(StringComparer.Ordinal);
    private readonly Dictionary<HullCategory, double> _byHull = [];

    public static IntelSheet From(IEnumerable<ShipState> ships)
    {
        var sheet = new IntelSheet();
        foreach (var ship in ships.OrderBy(s => s.Id.Value))
        {
            if (sheet._byDesign.ContainsKey(ship.Design.Id)) continue;
            double reach = ship.Components.Where(m => m.Weapon is { IsShortRange: false }).Select(m => m.Weapon!.Range).DefaultIfEmpty(0).Max();
            sheet._byDesign[ship.Design.Id] = reach;
            sheet._byHull[ship.Design.Hull] = Math.Max(sheet._byHull.GetValueOrDefault(ship.Design.Hull), reach);
        }
        return sheet;
    }

    /// <summary>Plus longue portée connue d'un contact, selon ce que la fiche en sait ; null si rien n'est connu.</summary>
    public double? ReachOf(Contact contact) =>
        contact.BestLevel >= ContactLevel.Identified && contact.DesignId is { } id && _byDesign.TryGetValue(id, out var d) ? d
        : contact.BestLevel >= ContactLevel.Classified && contact.Hull is { } hull && _byHull.TryGetValue(hull, out var h) ? h
        : null;
}
