namespace SpaceOpera.Ui;

using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;

/// <summary>
/// Schéma d'un vaisseau en cinq secteurs, proue en haut (n° 549) : proue, bâbord, cœur, tribord, poupe,
/// colorés selon l'état lu sur les cases (n° 551) : vert, orange, rouge, noir.
/// </summary>
public sealed class SectorDiagram : Control
{
    public ShipState? Ship { get; set; }
    /// <summary>Formation du vaisseau : son écu dans le coin haut droit, et l'insigne du commandant à bord du pavillon.</summary>
    public SquadronState? Squadron { get; set; }
    private static readonly SectorConditionRule Rule = new();
    private static readonly Typeface Face = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);

    public SectorDiagram()
    {
        Width = 180;
        Height = 180;
    }

    public static SectorCondition ConditionOf(ShipState ship, Sector sector)
    {
        int total = ship.Design.Sectors.TryGetValue(sector, out var layout) ? layout.Cells : 0;
        int destroyed = Math.Min(total, ship.DestroyedCells.GetValueOrDefault(sector));
        return Rule.Of(destroyed, total);
    }

    public override void Render(DrawingContext context)
    {
        if (Ship is null) return;
        // Formes rectangulaires (JB, 8/12), hauteur × largeur en cases : proue et poupe 1 × 1, bâbord et tribord 2 × 1,
        // cœur 2 × 2 ; tout est centré sur le cœur. Les coins restent libres pour l'écu et l'insigne.
        double c = 45; // côté d'une case du schéma
        var cells = new (Sector Sector, Rect Rect, string Label)[]
        {
            (Sector.Bow, new Rect(1.5 * c, 0, c, c), "PROUE"),
            (Sector.Port, new Rect(0, c, c, 2 * c), "BÂB."),
            (Sector.Core, new Rect(c, c, 2 * c, 2 * c), "CŒUR"),
            (Sector.Starboard, new Rect(3 * c, c, c, 2 * c), "TRIB."),
            (Sector.Stern, new Rect(1.5 * c, 3 * c, c, c), "POUPE"),
        };
        var border = new Pen(Palette.Brush(Palette.FauxBlanc), 1);
        foreach (var (sector, rect, label) in cells)
        {
            var color = Palette.Of(ConditionOf(Ship, sector));
            context.DrawRectangle(Palette.Brush(color), border, rect.Deflate(2));
            var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 10, Palette.Brush(Palette.FauxBlanc));
            context.DrawText(text, new Point(rect.Center.X - text.Width / 2, rect.Center.Y - text.Height / 2));
        }
        if (Squadron is { } sq)
        {
            var color = Palette.OfSide(sq.Side);
            if (Symbols.HasShield(sq.Echelon))
                Symbols.DrawNavalFormation(context, new Point(3.5 * c, 0.5 * c), color, Palette.FauxNoir,
                    (sq.Id.Value + 1).ToString(CultureInfo.InvariantCulture), sq.Echelon, mobile: true, scale: 1.0);
            // Coin haut gauche : le commandant de la formation sur le pavillon, sinon le commandant du vaisseau (n° 699).
            var rank = sq.Flagship == Ship.Id ? sq.CommanderRank : Ranks.CaptainOf(Ship.Design.Hull);
            if (rank is { } r)
                Symbols.DrawInsignia(context, new Point(0.65 * c, 0.5 * c), r, MilitaryBranch.Navy, color, 0.8);
        }
    }
}

/// <summary>Texte de la fiche : vérité pour ses propres vaisseaux, contact seulement pour l'ennemi.</summary>
public static class ShipSheetText
{
    private static readonly Dictionary<Sector, string> Names = new()
    {
        [Sector.Bow] = "Proue", [Sector.Port] = "Bâbord", [Sector.Core] = "Cœur",
        [Sector.Starboard] = "Tribord", [Sector.Stern] = "Poupe",
    };

    public static string Of(ShipState ship, SquadronState? squadron = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"{ship.Design.Id}  ({HullLetters.Of(ship.Design.Hull)}, camp {ship.Side.Value}, formation {ship.Squadron.Value + 1})");
        if (squadron is not null)
        {
            string echelon = MilitaryTerms.Common.Echelon(squadron.Echelon);
            string number = (squadron.Id.Value + 1).ToString(CultureInfo.InvariantCulture);
            sb.AppendLine(squadron.Flagship == ship.Id
                ? $"Pavillon de la {echelon} {number} : {MilitaryTerms.Common.Rank(squadron.CommanderRank, MilitaryBranch.Navy)}"
                : char.ToUpperInvariant(echelon[0]) + echelon[1..] + " " + number);
            if (squadron.Flagship != ship.Id && Ranks.CaptainOf(ship.Design.Hull) is { } captain)
                sb.AppendLine("Commandant : " + MilitaryTerms.Common.Rank(captain, MilitaryBranch.Navy));
        }
        sb.AppendLine(CultureInfo.InvariantCulture, $"État : {Status(ship.Status)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Boucliers : bâbord {ship.ShieldPort}/{ship.ShieldCapacity(Sector.Port)}, tribord {ship.ShieldStarboard}/{ship.ShieldCapacity(Sector.Starboard)}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Énergie : {ship.EnergySpent} dépensée / {ship.EnergyProduced} produite ; flanc engagé {Names[ship.EngagedFlank].ToLowerInvariant()}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Équipage : {CommandPenalty.CrewAboard(ship)} pour {CommandPenalty.CrewCapacity(ship)} au pont ; malus de commandement {CommandPenalty.PercentOf(ship)} %");
        foreach (var group in ship.Modules.GroupBy(m => m.Sector).OrderBy(g => g.Key))
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"{Names[group.Key]} — {Condition(SectorDiagram.ConditionOf(ship, group.Key))}");
            foreach (var m in group.GroupBy(m => m.Def.Id).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                int alive = m.Count(x => x.Alive);
                int cells = m.Sum(x => x.CellsAlive), volume = m.Sum(x => x.Def.Volume);
                string stock = m.Any(x => x.Def.EffectsOf<Storage>().Any()) ? $", stock {m.Sum(x => x.Stock)}" : "";
                sb.AppendLine(CultureInfo.InvariantCulture, $"  {m.Key} ×{m.Count()} : {alive} en état, cases {cells}/{volume}{stock}");
            }
        }
        foreach (var h in ship.Hangar)
            sb.AppendLine(CultureInfo.InvariantCulture, $"Hangar {h.Def.Id} : {h.Ready} prêts, {h.Rearming.Count} au réarmement");
        return sb.ToString();
    }

    public static string Of(Contact contact, int round) =>
        $"Piste {contact.TrackId}\n" +
        $"Niveau : {Level(contact.Level)} (meilleur : {Level(contact.BestLevel)})\n" +
        $"Coque : {(contact.Hull is { } h ? HullLetters.Of(h) : "inconnue")}\n" +
        $"Modèle : {contact.DesignId ?? "inconnu"}\n" +
        $"Masse estimée : {(contact.EstimatedMass is { } m ? m.ToString("0", CultureInfo.InvariantCulture) : "inconnue")}\n" +
        $"Vu au round {contact.LastSeenRound}{(contact.IsGhost(round) ? " (fantôme)" : "")}";

    private static string Status(ShipStatus s) => s switch
    {
        ShipStatus.Active => "en ligne",
        ShipStatus.Wreck => "épave",
        ShipStatus.Destroyed => "détruit",
        _ => "sorti du combat",
    };

    private static string Condition(SectorCondition c) => c switch
    {
        SectorCondition.Intact => "intact",
        SectorCondition.Damaged => "endommagé",
        SectorCondition.Critical => "critique",
        _ => "détruit",
    };

    private static string Level(ContactLevel l) => l switch
    {
        ContactLevel.Detected => "détecté",
        ContactLevel.Classified => "classé",
        ContactLevel.Identified => "identifié",
        _ => "aucun",
    };
}
