namespace SpaceOpera.Ui;

using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;

/// <summary>
/// Synoptique d'un vaisseau : la maquette de sa coque, d'un seul contour, cap à droite, découpée en proue, poupe,
/// bâbord en haut, tribord en bas et cœur (n° 1422, remplace la rosette) ; d'une station en trois flancs autour du
/// cœur (n° 1402). Chaque secteur est coloré selon l'état lu sur les cases (n° 551) : vert, orange, rouge, noir.
/// </summary>
public sealed class SectorDiagram : Control
{
    private ShipState? _ship;
    public ShipState? Ship
    {
        get => _ship;
        set
        {
            _ship = value;
            // Station : 7 × 8 unités ; vaisseau : 8 × 6, la coque sous la bande des coins.
            bool station = value?.Design.IsStation == true;
            Width = (station ? 7 : 8) * Unit;
            Height = (station ? 8 : 6) * Unit;
        }
    }
    /// <summary>Formation du vaisseau : son écu dans le coin haut droit, et l'insigne du commandant à bord du pavillon.</summary>
    public SquadronState? Squadron { get; set; }
    private static readonly SectorConditionRule Rule = new();
    /// <summary>Unité du schéma en pixels.</summary>
    private const double Unit = 26;
    private static readonly Typeface Face = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);

    public SectorDiagram()
    {
        Width = 8 * Unit;
        Height = 6 * Unit;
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
        if (Ship.Design.IsStation)
            DrawStation(context, Ship);
        else
            DrawHull(context, Ship, new Rect(0.3 * Unit, 1.9 * Unit, 7.4 * Unit, 3.9 * Unit));
        DrawCorners(context);
    }

    private static int CellsOf(ShipState ship, Sector sector) =>
        ship.Design.Sectors.TryGetValue(sector, out var layout) ? layout.Cells : 0;

    /// <summary>
    /// Maquette de coque (planche 21, style anguleux du militaire) : l'aire de chaque secteur suit son budget de cases ;
    /// le cœur et les flancs forment un corps de longueur K × √total, la proue en pointe, la poupe en trapèze.
    /// Mêmes proportions que la planche ART (U = 60, K = 9), mises à l'échelle de la boîte.
    /// </summary>
    private static IReadOnlyList<(Sector Sector, StreamGeometry Shape, Point Label)> HullShapes(ShipState ship, Rect box)
    {
        const double U = 60, K = 9;
        double p = CellsOf(ship, Sector.Bow), a = CellsOf(ship, Sector.Stern), b = CellsOf(ship, Sector.Port),
            t = CellsOf(ship, Sector.Starboard), c = CellsOf(ship, Sector.Core);
        double total = Math.Max(1, p + a + b + t + c);
        double length = K * Math.Sqrt(total);
        double wc = Math.Max(1, c) * U / length, wb = Math.Max(1, b) * U / length, wt = Math.Max(1, t) * U / length;
        double width = wc + wb + wt;
        double lp = 2 * Math.Max(1, p) * U / width, la = Math.Max(1, a) * U / (0.9 * width);
        double x0 = -length / 2, x1 = length / 2, yT = -width / 2, yB = width / 2, yb = yT + wb, yc = yb + wc;
        double ch = Math.Min(wb, wt) * 0.7;
        double k = Math.Min(box.Width / (length + lp + la), box.Height / width);
        double ox = box.Center.X - k * (lp - la) / 2, oy = box.Center.Y;
        Point P(double x, double y) => new(ox + k * x, oy + k * y);
        StreamGeometry Shape(params (double X, double Y)[] points)
        {
            var g = new StreamGeometry();
            using var ctx = g.Open();
            ctx.BeginFigure(P(points[0].X, points[0].Y), true);
            foreach (var (x, y) in points.Skip(1)) ctx.LineTo(P(x, y));
            ctx.EndFigure(true);
            return g;
        }
        return
        [
            (Sector.Port, Shape((x0 + ch, yT), (x1 - ch * 0.4, yT), (x1, yT + ch * 0.4), (x1, yb), (x0, yb), (x0, yT + ch)), P(0, (yT + yb) / 2)),
            (Sector.Core, Shape((x0, yb), (x1, yb), (x1, yc), (x0, yc)), P(0, (yb + yc) / 2)),
            (Sector.Starboard, Shape((x0, yc), (x1, yc), (x1, yB - ch * 0.4), (x1 - ch * 0.4, yB), (x0 + ch, yB), (x0, yB - ch)), P(0, (yc + yB) / 2)),
            (Sector.Bow, Shape((x1, yT + ch * 0.4), (x1 + lp, 0), (x1, yB - ch * 0.4)), P(x1 + lp * 0.3, 0)),
            (Sector.Stern, Shape((x0, yT + width * 0.12), (x0 - la, yT + width * 0.2), (x0 - la, yB - width * 0.2), (x0, yB - width * 0.12)), P(x0 - la * 0.52, 0)),
        ];
    }

    private static void DrawHull(DrawingContext context, ShipState ship, Rect box)
    {
        // Contour faux-blanc sur la fiche sombre : un secteur noir (détruit) reste lisible.
        var border = new Pen(Palette.Brush(Palette.FauxBlanc), 1.5) { LineJoin = PenLineJoin.Round };
        string[] labels = ["Proue", "Bâbord", "Cœur", "Tribord", "Poupe"];
        foreach (var (sector, shape, label) in HullShapes(ship, box))
        {
            var condition = ConditionOf(ship, sector);
            context.DrawGeometry(Palette.Brush(Palette.Of(condition)), border, shape);
            string name = sector switch
            {
                Sector.Bow => labels[0], Sector.Port => labels[1], Sector.Core => labels[2],
                Sector.Starboard => labels[3], _ => labels[4],
            };
            var ink = condition == SectorCondition.Damaged ? Palette.FauxNoir : Palette.FauxBlanc;
            var text = new FormattedText(name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 9, Palette.Brush(ink));
            context.DrawText(text, new Point(label.X - text.Width / 2, label.Y - text.Height / 2));
        }
    }

    /// <summary>
    /// Synoptique de station (n° 1402, 1408) : un hexagone à sommet en haut découpé en trois flancs de deux faces autour
    /// d'un cœur hexagonal ; flanc A en haut (faces nord-ouest et nord-est), puis B et C dans le sens horaire.
    /// </summary>
    private static void DrawStation(DrawingContext context, ShipState ship)
    {
        double u = Unit;
        var c = new Point(3.5 * u, 4.4 * u);
        double r = 3.1 * u;
        Point V(double degrees, double radius) => new(c.X + radius * Math.Cos(degrees * Math.PI / 180), c.Y + radius * Math.Sin(degrees * Math.PI / 180));
        var border = new Pen(Palette.Brush(Palette.FauxBlanc), 2);
        // Sommets à l'écran (y vers le bas) : −90 en haut, puis −30, 30, 90, 150, 210 dans le sens horaire.
        (Sector Sector, double From, string Label)[] flanks = [(Sector.Bow, 210, "A"), (Sector.Starboard, -30, "B"), (Sector.Port, 90, "C")];
        foreach (var (sector, from, label) in flanks)
        {
            var g = new StreamGeometry();
            using (var x = g.Open())
            {
                x.BeginFigure(c, true);
                x.LineTo(V(from, r));
                x.LineTo(V(from + 60, r));
                x.LineTo(V(from + 120, r));
                x.EndFigure(true);
            }
            context.DrawGeometry(Palette.Brush(Palette.Of(ConditionOf(ship, sector))), border, g);
            var mid = V(from + 60, r * 0.62);
            var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 14, Palette.Brush(Palette.FauxBlanc));
            context.DrawText(text, new Point(mid.X - text.Width / 2, mid.Y - text.Height / 2));
        }
        var core = new StreamGeometry();
        using (var x = core.Open())
        {
            for (int i = 0; i < 6; i++)
            {
                var p = V(-90 + 60 * i, r * 0.32);
                if (i == 0) x.BeginFigure(p, true); else x.LineTo(p);
            }
            x.EndFigure(true);
        }
        context.DrawGeometry(Palette.Brush(Palette.Of(ConditionOf(ship, Sector.Core))), border, core);
        var coreText = new FormattedText("Cœur", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 9, Palette.Brush(Palette.FauxBlanc));
        context.DrawText(coreText, new Point(c.X - coreText.Width / 2, c.Y - coreText.Height / 2));
    }

    /// <summary>Coins : écu de la formation en haut à droite, insigne du commandant en haut à gauche.</summary>
    private void DrawCorners(DrawingContext context)
    {
        double u = Unit;
        if (Squadron is { } sq && Ship is not null)
        {
            var color = Palette.OfSide(sq.Side);
            if (Symbols.HasShield(sq.Echelon))
                Symbols.DrawNavalFormation(context, new Point(Width - 1.1 * u, 1.1 * u), color, Palette.FauxNoir,
                    (sq.Id.Value + 1).ToString(CultureInfo.InvariantCulture), sq.Echelon, mobile: !Ship.Design.IsStation, scale: 1.0);
            // Coin haut gauche : le commandant de la formation sur le pavillon, sinon le commandant du vaisseau (n° 699).
            var rank = sq.Flagship == Ship.Id ? sq.CommanderRank : Ranks.CaptainOf(Ship.Design);
            if (rank is { } r)
                Symbols.DrawInsignia(context, new Point(1.1 * u, 1 * u), r, MilitaryBranch.Navy, color, 0.8);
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

    /// <summary>Nom d'un secteur : flanc A, B, C ou cœur pour une station (n° 1367), de vaisseau sinon.</summary>
    public static string SectorName(ShipState ship, Sector sector) =>
        ship.Design.IsStation ? Stations.FlankName(sector) : Names[sector];

    public static string Of(ShipState ship, SquadronState? squadron = null)
    {
        var sb = new StringBuilder();
        string kind = ship.Design.Station is { } sc ? $"{sc}, {Stations.Bastions(sc)} bastions" : HullLetters.Of(ship.Design.Hull);
        sb.AppendLine(CultureInfo.InvariantCulture, $"{ship.Design.Id}  ({kind}, camp {ship.Side.Value}, formation {ship.Squadron.Value + 1})");
        if (squadron is not null)
        {
            string echelon = MilitaryTerms.Common.Echelon(squadron.Echelon);
            string number = (squadron.Id.Value + 1).ToString(CultureInfo.InvariantCulture);
            sb.AppendLine(squadron.Flagship == ship.Id
                ? $"Pavillon de la {echelon} {number} : {MilitaryTerms.Common.Rank(squadron.CommanderRank, MilitaryBranch.Navy)}"
                : char.ToUpperInvariant(echelon[0]) + echelon[1..] + " " + number);
            if (squadron.Flagship != ship.Id && Ranks.CaptainOf(ship.Design) is { } captain)
                sb.AppendLine("Commandant : " + MilitaryTerms.Common.Rank(captain, MilitaryBranch.Navy));
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"Coût de commandement : {FormationCommand.ShipLoad(ship)} (base {Ranks.CommandCost(ship.Design)}) ; malus de dépassement de la formation {squadron.OverflowPercent} %");
        }
        sb.AppendLine(CultureInfo.InvariantCulture, $"État : {Status(ship.Status)}");
        var sides = ship.Design.IsStation ? ShipState.ShieldSides : [Sector.Port, Sector.Starboard];
        sb.AppendLine("Boucliers : " + string.Join(", ", sides.Select(side =>
            string.Create(CultureInfo.InvariantCulture, $"{SectorName(ship, side).ToLowerInvariant()} {ship.ShieldOf(side)}/{ship.ShieldCapacity(side)}"))));
        string served = ship.Design.IsStation ? "tous les flancs servis" : "flanc engagé " + Names[ship.EngagedFlank].ToLowerInvariant();
        sb.AppendLine(CultureInfo.InvariantCulture, $"Énergie : {ship.EnergySpent} dépensée / {ship.EnergyProduced} produite ; {served}");
        sb.AppendLine(CultureInfo.InvariantCulture, $"Équipage : {CommandPenalty.CrewAboard(ship)} pour {CommandPenalty.CrewCapacity(ship)} au pont ; malus de commandement {CommandPenalty.PercentOf(ship)} %");
        foreach (var group in ship.Components.GroupBy(m => m.Sector).OrderBy(g => g.Key))
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"{SectorName(ship, group.Key)} — {Condition(SectorDiagram.ConditionOf(ship, group.Key))}");
            foreach (var m in group.GroupBy(m => m.Def.Id).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                int alive = m.Count(x => x.Functional);
                int cells = m.Sum(x => x.CellsAlive), volume = m.Sum(x => x.Def.Volume);
                string stock = m.Any(x => x.Def.EffectsOf<Storage>().Any()) ? $", stock {m.Sum(x => x.Stock)}" : "";
                sb.AppendLine(CultureInfo.InvariantCulture, $"  {m.Key} ×{m.Count()} : {alive} en état, cases {cells}/{volume}{stock}");
            }
        }
        foreach (var h in ship.Hangar)
            sb.AppendLine(CultureInfo.InvariantCulture, $"Hangar {h.Def.Id} : {h.Ready} prêts, {h.Rearming.Count} au réarmement");
        return sb.ToString();
    }

    public static string Of(Contact contact, int impulse) =>
        $"Piste {contact.TrackId}\n" +
        $"Niveau : {Level(contact.Level)} (meilleur : {Level(contact.BestLevel)})\n" +
        $"Coque : {(contact.Hull is { } h ? HullLetters.Of(h) : "inconnue")}\n" +
        $"Modèle : {contact.DesignId ?? "inconnu"}\n" +
        $"Masse estimée : {(contact.EstimatedMass is { } m ? m.ToString("0", CultureInfo.InvariantCulture) : "inconnue")}\n" +
        $"Vu à l'impulse {contact.LastSeenImpulse}{(contact.IsGhost(impulse) ? " (fantôme)" : "")}";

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
