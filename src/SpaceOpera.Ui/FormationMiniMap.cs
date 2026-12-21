namespace SpaceOpera.Ui;

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using SpaceOpera.Core.Battle;

/// <summary>
/// Mini-carte de formation (n° 1385, planche 26 d'ART, n° 1425 et 1443) : la rosette de 7 hexagones, 3 de diamètre,
/// tournée au cap commun du stack. Une icône par vaisseau, à la place que lui donne <see cref="Stacks.MiniMap"/> ;
/// plusieurs vaisseaux de même classe dans une case forment une pile bordée ; gris = hors de combat (épave restée sur
/// l'hexagone) ; point blanc sur fond sombre, noir sur fond clair = pavillon d'une formation (n° 545) ; deux formations sur le même hexagone partagent la mini-carte, celle du vaisseau choisi soulignée (n° 1444). Les cases du front portent un trait plein sur leur bord
/// extérieur, celles des flancs un trait tireté, le dos rien ; la flèche donne le cap. Purement visuelle : aucune portée
/// ne change.
/// </summary>
public sealed class FormationMiniMap : Control
{
    /// <summary>Distance entre centres de deux cases voisines, en pixels.</summary>
    private const double Cell = 46;
    private const double IconUnit = 6.5;
    private static readonly Color OutOfCombat = Color.Parse("#5E6870");
    private static readonly Typeface Face = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);

    private readonly List<(ShipState Ship, int? Cell, bool Wreck)> _places = [];
    private int _facing = 1;
    private Color _color;
    private HashSet<int> _flagships = [];
    private int? _chosenSquadron;

    public FormationMiniMap()
    {
        Width = 4 * Cell;
        Height = 3.3 * Cell;
        IsVisible = false;
    }

    /// <summary>
    /// Affiche le stack du vaisseau choisi ; se masque s'il est seul sur son hexagone, station ou hors de la bataille.
    /// Les épaves de son camp sur le même hexagone suivent les vaisseaux actifs dans l'ordre de remplissage. Retenu (CODE).
    /// </summary>
    public void Show(BattleState? state, ShipState? ship)
    {
        _places.Clear();
        IsVisible = false;
        if (state is null || ship is null || ship.Design.IsStation || ship.Status != ShipStatus.Active) return;
        var stack = state.Ships.Where(s => s.Side == ship.Side && s.Hex == ship.Hex && s.Status == ShipStatus.Active && !s.Design.IsStation).ToList();
        if (stack.Count < 2) return;
        foreach (var (s, c) in Stacks.MiniMap(stack)) _places.Add((s, c, false));
        var wrecks = state.Ships.Where(s => s.Side == ship.Side && s.Hex == ship.Hex && s.Status == ShipStatus.Wreck && !s.Design.IsStation)
            .OrderBy(s => s.Squadron.Value).ThenBy(s => s.Id.Value);
        foreach (var w in wrecks) _places.Add((w, Stacks.CellOf(_places.Count), true));
        _facing = ship.Facing;
        // Deux formations ou plus sur l'hexagone : une seule mini-carte, la formation du vaisseau choisi soulignée (n° 1444).
        _chosenSquadron = stack.Select(s => s.Squadron.Value).Distinct().Count() > 1 ? ship.Squadron.Value : null;
        _color = Palette.OfSide(ship.Side);
        _flagships = [.. state.Squadrons.Where(q => q.Flagship is not null).Select(q => q.Flagship!.Value.Value)];
        IsVisible = true;
    }

    /// <summary>Angle d'écran de la face absolue q (0 NE, 1 E… comme la grille, axe y vers le bas).</summary>
    private static double Angle(int q) => (-60 + 60 * q) * Math.PI / 180;

    public override void Render(DrawingContext context)
    {
        if (_places.Count == 0) return;
        double r = Cell / Math.Sqrt(3);
        var center = new Point(Bounds.Width / 2 - 6, Bounds.Height / 2 + 6);
        var line = Palette.Brush(Color.FromArgb(150, Palette.Ink.R, Palette.Ink.G, Palette.Ink.B));
        var mark = Palette.Brush(Palette.Chartreuse);
        Point Vertex(Point c, int k) => new(c.X + r * Math.Cos((-90 + 60 * k) * Math.PI / 180), c.Y + r * Math.Sin((-90 + 60 * k) * Math.PI / 180));
        Point CellCenter(int? rel) => rel is { } q
            ? new(center.X + Cell * Math.Cos(Angle(_facing + q)), center.Y + Cell * Math.Sin(Angle(_facing + q)))
            : center;

        var title = new FormattedText($"MINI-CARTE · {_places.Count(p => !p.Wreck)} VAISSEAUX", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, Face, 10, Palette.Brush(Palette.Ink));
        context.DrawText(title, new Point(0, 0));

        // Cases : teinte de la nation, plus forte au front qu'aux flancs, presque nulle au dos (planche 26).
        foreach (int? rel in new int?[] { null, 0, 1, 2, 3, 4, 5 })
        {
            var c = CellCenter(rel);
            byte alpha = rel switch { null => 46, 0 or 1 or 5 => 61, 2 or 4 => 33, _ => 13 };
            var hex = new StreamGeometry();
            using (var g = hex.Open())
            {
                g.BeginFigure(Vertex(c, 0), true);
                for (int k = 1; k < 6; k++) g.LineTo(Vertex(c, k));
                g.EndFigure(true);
            }
            context.DrawGeometry(Palette.Brush(Color.FromArgb(alpha, _color.R, _color.G, _color.B)), new Pen(line, 0.7), hex);
            if (rel is not { } q || q == 3) continue;
            // Bord extérieur de la case : l'arête de la face absolue q, entre les sommets q et q + 1 (sommet 0 en haut).
            int face = (_facing + q) % 6;
            bool front = q is 0 or 1 or 5;
            var pen = front ? new Pen(mark, 2.6, lineCap: PenLineCap.Round) : new Pen(mark, 1.4, new DashStyle([3 / 1.4, 2.5 / 1.4], 0), PenLineCap.Round);
            context.DrawLine(pen, Vertex(c, face), Vertex(c, (face + 1) % 6));
        }

        // Flèche du cap, hors de la figure.
        double a = Angle(_facing);
        var tip = new Point(center.X + (1.5 * Cell + 5) * Math.Cos(a), center.Y + (1.5 * Cell + 5) * Math.Sin(a));
        Point Rot(double x, double y) => new(tip.X + x * Math.Cos(a) - y * Math.Sin(a), tip.Y + x * Math.Sin(a) + y * Math.Cos(a));
        var arrow = new StreamGeometry();
        using (var g = arrow.Open())
        {
            g.BeginFigure(Rot(0, -4.5), true);
            g.LineTo(Rot(7, 0));
            g.LineTo(Rot(0, 4.5));
            g.EndFigure(true);
        }
        context.DrawGeometry(mark, null, arrow);

        // Icônes : par case, les vaisseaux de même classe (et même état) en pile, décalés de 4,5 pixels.
        foreach (var cell in _places.GroupBy(p => p.Cell))
        {
            var groups = cell.GroupBy(p => (p.Ship.Design.Id, p.Ship.Squadron.Value)).ToList();
            double gap = Cell * 0.2;
            for (int i = 0; i < groups.Count; i++)
            {
                var c = CellCenter(cell.Key);
                var at = groups.Count == 1 ? c : new Point(c.X + (i - (groups.Count - 1) / 2.0) * 2 * gap, c.Y);
                // Hors de combat derrière la pile (n° 1444), le pavillon devant.
                var pile = groups[i].OrderBy(p => p.Wreck).ThenBy(p => _flagships.Contains(p.Ship.Id.Value) ? 0 : 1).ToList();
                int m = pile.Count - 1;
                for (int j = m; j >= 0; j--)
                {
                    var p = pile[j];
                    var pos = new Point(at.X - j * 4.5 + m * 2.2, at.Y - j * 4.5 + m * 2.2);
                    DrawIcon(context, pos, Angle(_facing), p.Wreck ? OutOfCombat : _color, HullLetters.Of(p.Ship.Design.Hull), j == 0, bordered: m > 0);
                    if (j == 0 && !p.Wreck && _flagships.Contains(p.Ship.Id.Value))
                        context.DrawEllipse(Palette.Brush(Palette.Ink), new Pen(Palette.Brush(Palette.Background), 0.8),
                            new Point(pos.X - 2.4 * IconUnit * Math.Cos(Angle(_facing)), pos.Y - 2.4 * IconUnit * Math.Sin(Angle(_facing))), 2.4, 2.4);
                }
                if (_chosenSquadron == groups[i].Key.Value)
                {
                    double y = at.Y + 2 * IconUnit + m * 1.5;
                    context.DrawLine(new Pen(Palette.Brush(Palette.Chartreuse), 1.6), new Point(at.X - 11, y), new Point(at.X + 11, y));
                }
            }
        }
    }

    /// <summary>
    /// Icône de coque de la carte tactique (n° 332), pointe au cap de la formation ; la lettre reste droite. Dans une pile,
    /// chaque icône est bordée de la couleur du fond pour se détacher des autres (n° 1443, planche 26 v173).
    /// </summary>
    private static void DrawIcon(DrawingContext context, Point c, double heading, Color color, string letter, bool withLetter, bool bordered)
    {
        double cos = Math.Cos(heading), sin = Math.Sin(heading);
        Point P(double x, double y) => new(c.X + (x * cos - y * sin) * IconUnit, c.Y + (x * sin + y * cos) * IconUnit);
        var g = new StreamGeometry();
        using (var o = g.Open())
        {
            o.BeginFigure(P(-2, -1), true);
            o.LineTo(P(0, -1));
            o.LineTo(P(2, 0));
            o.LineTo(P(0, 1));
            o.LineTo(P(-2, 1));
            o.EndFigure(true);
        }
        context.DrawGeometry(Palette.Brush(color), bordered ? new Pen(Palette.Brush(Palette.Background), 1.1, lineJoin: PenLineJoin.Round) : null, g);
        if (!withLetter) return;
        var text = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 9, Palette.Brush(Palette.InkOn(color)));
        context.DrawText(text, new Point(c.X - text.Width / 2 - 2 * cos, c.Y - text.Height / 2 - 2 * sin));
    }
}
