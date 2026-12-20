namespace SpaceOpera.Ui;

using System.Globalization;
using Avalonia;
using Avalonia.Media;
using SpaceOpera.Core.Definitions;

/// <summary>
/// Symboles d'ART, repris de la planche (window.insG, window.pav), en unités de la planche multipliées par une échelle.
/// <list type="bullet">
/// <item>Insignes de grade (n° 692, planche v83) : armée barre, losange, étoile (formes carrées) ; marine demi-lune,
/// planète, galaxie à trois bras (formes arrondies) ; groupe = ⌈grade ÷ 3⌉, nombre = (grade − 1) mod 3 + 1.</item>
/// <item>Formation navale (n° 683, 688, 691, 702) : écu pointe en haut sur demi-cercle, numéro arabe ; chevron dans
/// l'axe de la pointe = mobile, trait à l'opposé = fixe, doublés pour flotte et armada ; à partir de l'escadre,
/// 1 à 4 points sous l'écu (escadre, division, flotte, armada), en miroir des X au-dessus de la pièce terrestre.
/// Aile, escadrille et flottille n'ont pas d'écu : elles se montrent par leurs parasites ou leur vaisseau.</item>
/// </list>
/// </summary>
public static class Symbols
{
    private static readonly Typeface Mono = new(new FontFamily("monospace"), FontStyle.Normal, FontWeight.Bold);

    public enum InsigniaKind { Bar, Lozenge, Star, Crescent, Planet, Galaxy }

    /// <summary>Forme et nombre d'exemplaires de l'insigne d'un grade.</summary>
    public static (InsigniaKind Kind, int Count) InsigniaOf(MilitaryRank rank, MilitaryBranch branch)
    {
        int grade = (int)rank, group = (grade + 2) / 3, count = (grade - 1) % 3 + 1;
        InsigniaKind[] kinds = branch == MilitaryBranch.Army
            ? [InsigniaKind.Bar, InsigniaKind.Lozenge, InsigniaKind.Star]
            : [InsigniaKind.Crescent, InsigniaKind.Planet, InsigniaKind.Galaxy];
        return (kinds[group - 1], count);
    }

    /// <summary>Nombre de points sous l'écu : escadre 1, division 2, flotte 3, armada 4 ; 0 en dessous (pas d'écu).</summary>
    public static int PointsOf(NavalEchelon echelon) => echelon switch
    {
        NavalEchelon.Escadre => 1,
        NavalEchelon.Division => 2,
        NavalEchelon.Flotte => 3,
        NavalEchelon.Armada => 4,
        _ => 0,
    };

    /// <summary>L'écu ne sert qu'à partir de l'escadre (n° 702).</summary>
    public static bool HasShield(NavalEchelon echelon) => echelon >= NavalEchelon.Escadre;

    /// <summary>Signe doublé pour l'échelon haut (flotte, armada).</summary>
    public static bool IsHighEchelon(NavalEchelon echelon) => echelon >= NavalEchelon.Flotte;

    public static void DrawInsignia(DrawingContext context, Point center, MilitaryRank rank, MilitaryBranch branch, Color color, double scale)
    {
        var (kind, count) = InsigniaOf(rank, branch);
        var brush = Palette.Brush(color);
        Point P(double x, double y) => new(center.X + x * scale, center.Y + y * scale);
        double step = kind is InsigniaKind.Planet or InsigniaKind.Galaxy ? 15.5 : 11;
        for (int q = 0; q < count; q++)
        {
            double cx = (q - (count - 1) / 2.0) * step;
            var g = new StreamGeometry();
            using (var f = g.Open())
            {
                switch (kind)
                {
                    case InsigniaKind.Bar:
                        f.BeginFigure(P(cx - 2, -7), true); f.LineTo(P(cx + 2, -7)); f.LineTo(P(cx + 2, 7)); f.LineTo(P(cx - 2, 7));
                        break;
                    case InsigniaKind.Lozenge:
                        f.BeginFigure(P(cx, -7), true); f.LineTo(P(cx + 5, 0)); f.LineTo(P(cx, 7)); f.LineTo(P(cx - 5, 0));
                        break;
                    case InsigniaKind.Star:
                        for (int i = 0; i < 10; i++)
                        {
                            double r = i % 2 == 1 ? 2.8 : 6.5, a = -Math.PI / 2 + i * Math.PI / 5;
                            var p = P(cx + r * Math.Cos(a), r * Math.Sin(a));
                            if (i == 0) f.BeginFigure(p, true); else f.LineTo(p);
                        }
                        break;
                    case InsigniaKind.Crescent:
                        f.BeginFigure(P(cx + 1.5, -6.5), true);
                        f.ArcTo(P(cx + 1.5, 6.5), new Size(6.5 * scale, 6.5 * scale), 0, false, SweepDirection.CounterClockwise);
                        f.ArcTo(P(cx + 1.5, -6.5), new Size(8 * scale, 8 * scale), 0, false, SweepDirection.Clockwise);
                        break;
                    case InsigniaKind.Galaxy:
                        // Noyau, puis trois bras courbes (quadratiques), dans le style des autres signes.
                        Point G(double r, double t) => P(cx + r * Math.Cos(t), r * Math.Sin(t));
                        f.BeginFigure(P(cx + 3, 0), true);
                        f.ArcTo(P(cx - 3, 0), new Size(3 * scale, 3 * scale), 0, false, SweepDirection.Clockwise);
                        f.ArcTo(P(cx + 3, 0), new Size(3 * scale, 3 * scale), 0, false, SweepDirection.Clockwise);
                        f.EndFigure(true);
                        for (int i = 0; i < 3; i++)
                        {
                            double a = i * 2 * Math.PI / 3;
                            f.BeginFigure(G(3, a - 0.6), true);
                            f.QuadraticBezierTo(G(6.2, a + 0.9), G(6.6, a + 2.2));
                            f.QuadraticBezierTo(G(3.4, a + 1.7), G(3, a + 1.1));
                            if (i < 2) f.EndFigure(true);
                        }
                        break;
                    case InsigniaKind.Planet:
                        f.BeginFigure(P(cx + 4.2, 0), true);
                        f.ArcTo(P(cx - 4.2, 0), new Size(4.2 * scale, 4.2 * scale), 0, false, SweepDirection.Clockwise);
                        f.ArcTo(P(cx + 4.2, 0), new Size(4.2 * scale, 4.2 * scale), 0, false, SweepDirection.Clockwise);
                        break;
                }
                f.EndFigure(true);
            }
            context.DrawGeometry(brush, null, g);
            if (kind == InsigniaKind.Planet)
            {
                // Anneau incliné de −20°.
                var hub = P(cx, 0);
                var ring = new EllipseGeometry(new Rect(P(cx - 6.2, -2), P(cx + 6.2, 2)))
                {
                    Transform = new RotateTransform(-20, hub.X, hub.Y),
                };
                context.DrawGeometry(null, new Pen(brush, 1.3 * scale), ring);
            }
        }
    }

    /// <summary>Écu d'une formation navale ; <paramref name="hollow"/> = supposée (creux, pointillés, n° 405).</summary>
    public static void DrawNavalFormation(DrawingContext context, Point center, Color color, Color background, string label,
        NavalEchelon echelon, bool mobile, double scale, bool hollow = false)
    {
        var brush = Palette.Brush(color);
        Point P(double x, double y) => new(center.X + x * scale, center.Y + y * scale);
        IDashStyle? dash = hollow ? new DashStyle([2.5 / 1.4, 2 / 1.4], 0) : null;
        var outline = new Pen(brush, 1.4 * scale, dash, lineJoin: PenLineJoin.Miter);
        var shield = new StreamGeometry();
        using (var f = shield.Open())
        {
            f.BeginFigure(P(-12, 0), true);
            f.LineTo(P(0, -13));
            f.LineTo(P(12, 0));
            f.ArcTo(P(-12, 0), new Size(12 * scale, 12 * scale), 0, false, SweepDirection.Clockwise);
            f.EndFigure(true);
        }
        context.DrawGeometry(hollow ? null : brush, outline, shield);

        double size = (label.Length > 2 ? 6.5 : label.Length > 1 ? 8 : 9.5) * scale;
        var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, size,
            Palette.Brush(hollow ? color : background));
        var at = P(0, 2.2);
        context.DrawText(text, new Point(at.X - text.Width / 2, at.Y - text.Height / 2));

        int k = IsHighEchelon(echelon) ? 2 : 1;
        for (int q = 0; q < k; q++)
        {
            if (mobile)
            {
                double ya = -13 - (7 + 6 * q);
                var chevron = new StreamGeometry();
                using (var f = chevron.Open())
                {
                    f.BeginFigure(P(-8, ya + 8), false);
                    f.LineTo(P(0, ya));
                    f.LineTo(P(8, ya + 8));
                    f.EndFigure(false);
                }
                context.DrawGeometry(null, new Pen(brush, 2.2 * scale, hollow ? new DashStyle([2.5 / 2.2, 2 / 2.2], 0) : null, lineJoin: PenLineJoin.Miter), chevron);
            }
            else
            {
                double y = 17 + 5 * q;
                context.DrawLine(new Pen(brush, 2.6 * scale, hollow ? new DashStyle([2.5 / 2.6, 2 / 2.6], 0) : null), P(-13, y), P(13, y));
            }
        }

        // Taille sous l'écu (n° 702), sous le trait d'une formation fixe.
        int points = PointsOf(echelon);
        double ym = mobile ? 17.5 : 18 + 5 * k;
        for (int q = 0; q < points; q++)
            context.DrawEllipse(brush, null, P((q - (points - 1) / 2.0) * 5.2, ym + 1.5), 1.9 * scale, 1.9 * scale);
    }

    /// <summary>Rayon de l'icône d'une station en unités de la planche (n° 671 : taille de l'icône = taille du modèle).</summary>
    public static double FortRadius(StationClass c) => c switch
    {
        StationClass.Bastion => 14,
        StationClass.Fort => 18,
        _ => 22,
    };

    /// <summary>
    /// Station militaire = fort à la Vauban (n° 671, window.fortG) : étoile de 2k sommets, pointes au rayon r et
    /// rentrants à 0,7 r, première pointe en haut ; cour centrale de 0,22 r. Plein = détecté ; creux = fantôme (n° 405),
    /// alors la cour est pleine.
    /// </summary>
    public static void DrawFort(DrawingContext context, Point center, Color color, Color background, int bastions,
        double radius, bool filled)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            for (int q = 0; q < 2 * bastions; q++)
            {
                double a = -Math.PI / 2 + q * Math.PI / bastions, r = q % 2 == 1 ? radius * 0.7 : radius;
                var pt = new Point(center.X + r * Math.Cos(a), center.Y + r * Math.Sin(a));
                if (q == 0) g.BeginFigure(pt, true); else g.LineTo(pt);
            }
            g.EndFigure(true);
        }
        var brush = new SolidColorBrush(color);
        context.DrawGeometry(filled ? brush : null, new Pen(brush, 1.4, lineJoin: PenLineJoin.Miter), geometry);
        context.DrawEllipse(filled ? new SolidColorBrush(background) : brush, null, center, radius * 0.22, radius * 0.22);
    }

    /// <summary>Nombre de triangles d'une sortie de parasites : 1 aile, 2 escadrille, 3 flottille (n° 702).</summary>
    public static int TrianglesOf(NavalEchelon echelon) => echelon switch
    {
        NavalEchelon.Aile => 1,
        NavalEchelon.Escadrille => 2,
        _ => 3,
    };

    /// <summary>
    /// Sortie de parasites (n° 332, 702, planche 10) : triangles pointe vers le cap (M8 0 L-6 -6,5 V6,5), lettre de
    /// classe dans chacun. Une aile = un triangle ; une escadrille = deux côte à côte (±9) ; une flottille = trois en
    /// tri-force, un en haut (0, −9,3) et deux en bas (±9, 4,7). Plein = détecté, creux = fantôme (n° 405).
    /// </summary>
    public static void DrawParasites(DrawingContext context, Point center, double heading, Color color, Color background,
        string letter, NavalEchelon echelon, bool filled, double scale)
    {
        Point[] offsets = TrianglesOf(echelon) switch
        {
            1 => [new(0, 0)],
            2 => [new(-9, 0), new(9, 0)],
            _ => [new(0, -9.3), new(-9, 4.7), new(9, 4.7)],
        };
        var brush = new SolidColorBrush(color);
        // Repère écran : y vers le bas, donc le cap s'inverse.
        double cos = Math.Cos(-heading), sin = Math.Sin(-heading);
        foreach (var o in offsets)
        {
            var c = new Point(center.X + o.X * scale, center.Y + o.Y * scale);
            Point P(double x, double y) => new(c.X + (x * cos - y * sin) * scale, c.Y + (x * sin + y * cos) * scale);
            var tri = new StreamGeometry();
            using (var g = tri.Open())
            {
                g.BeginFigure(P(8, 0), true);
                g.LineTo(P(-6, -6.5));
                g.LineTo(P(-6, 6.5));
                g.EndFigure(true);
            }
            context.DrawGeometry(filled ? brush : null, new Pen(brush, 1.4 * scale, lineJoin: PenLineJoin.Miter), tri);
            var text = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 7 * scale,
                filled ? new SolidColorBrush(background) : brush);
            var l = P(-1, 0);
            context.DrawText(text, new Point(l.X - text.Width / 2, l.Y - text.Height / 2));
        }
    }

    /// <summary>
    /// Emblème d'un emplacement du pool (n° 1424, planche 2) : disque, triangle, carré, losange, croix, chevron, dans
    /// l'ordre des six emplacements. Mesures de la planche (demi-taille 6) multipliées par <paramref name="scale"/>.
    /// </summary>
    public static void DrawEmblem(DrawingContext context, Point center, int slot, Color ink, double scale)
    {
        var brush = new SolidColorBrush(ink);
        var stroke = new Pen(brush, 2.2 * scale, lineCap: PenLineCap.Square);
        Point P(double x, double y) => new(center.X + x * scale, center.Y + y * scale);
        StreamGeometry Path(bool closed, params (double X, double Y)[] points)
        {
            var g = new StreamGeometry();
            using var f = g.Open();
            f.BeginFigure(P(points[0].X, points[0].Y), closed);
            foreach (var (x, y) in points.Skip(1)) f.LineTo(P(x, y));
            f.EndFigure(closed);
            return g;
        }
        switch (((slot % 6) + 6) % 6)
        {
            case 0: context.DrawEllipse(brush, null, center, 5.5 * scale, 5.5 * scale); break;
            case 1: context.DrawGeometry(brush, null, Path(true, (0, -6), (6.5, 5), (-6.5, 5))); break;
            case 2: context.DrawRectangle(brush, null, new Rect(P(-5, -5), P(5, 5))); break;
            case 3: context.DrawGeometry(brush, null, Path(true, (0, -7), (6, 0), (0, 7), (-6, 0))); break;
            case 4:
                context.DrawLine(stroke, P(-6, 0), P(6, 0));
                context.DrawLine(stroke, P(0, -6), P(0, 6));
                break;
            default: context.DrawGeometry(null, stroke, Path(false, (-6, 4), (0, -4), (6, 4))); break;
        }
    }
}
