namespace SpaceOpera.Ui;

using System.Globalization;
using Avalonia;
using Avalonia.Media;
using SpaceOpera.Core.Definitions;

/// <summary>
/// Symboles d'ART, repris de la planche (window.insG, window.pav), en unités de la planche multipliées par une échelle.
/// <list type="bullet">
/// <item>Insignes de grade (n° 692) : armée barre, losange, étoile ; marine demi-lune, planète, étoile ;
/// groupe = ⌈grade ÷ 3⌉, nombre = (grade − 1) mod 3 + 1.</item>
/// <item>Formation navale (n° 683, 688, 691) : écu pointe en haut sur demi-cercle, numéro arabe, 0 à 4 points dans
/// l'arrondi selon la taille (flottille, escadre, division, flotte, armada) ; chevron dans l'axe de la pointe = mobile,
/// trait à l'opposé = fixe, doublés pour flotte et armada.</item>
/// </list>
/// </summary>
public static class Symbols
{
    private static readonly Typeface Mono = new(new FontFamily("monospace"), FontStyle.Normal, FontWeight.Bold);

    public enum InsigniaKind { Bar, Lozenge, Star, Crescent, Planet }

    /// <summary>Forme et nombre d'exemplaires de l'insigne d'un grade.</summary>
    public static (InsigniaKind Kind, int Count) InsigniaOf(MilitaryRank rank, MilitaryBranch branch)
    {
        int grade = (int)rank, group = (grade + 2) / 3, count = (grade - 1) % 3 + 1;
        InsigniaKind[] kinds = branch == MilitaryBranch.Army
            ? [InsigniaKind.Bar, InsigniaKind.Lozenge, InsigniaKind.Star]
            : [InsigniaKind.Crescent, InsigniaKind.Planet, InsigniaKind.Star];
        return (kinds[group - 1], count);
    }

    /// <summary>Nombre de points dans l'arrondi de l'écu : flottille 0, escadre 1, division 2, flotte 3, armada 4.</summary>
    public static int PointsOf(NavalEchelon echelon) => echelon switch
    {
        NavalEchelon.Escadre => 1,
        NavalEchelon.Division => 2,
        NavalEchelon.Flotte => 3,
        NavalEchelon.Armada => 4,
        _ => 0,
    };

    /// <summary>Signe doublé pour l'échelon haut (flotte, armada).</summary>
    public static bool IsHighEchelon(NavalEchelon echelon) => echelon >= NavalEchelon.Flotte;

    public static void DrawInsignia(DrawingContext context, Point center, MilitaryRank rank, MilitaryBranch branch, Color color, double scale)
    {
        var (kind, count) = InsigniaOf(rank, branch);
        var brush = Palette.Brush(color);
        Point P(double x, double y) => new(center.X + x * scale, center.Y + y * scale);
        double step = kind == InsigniaKind.Planet ? 14 : 11;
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
                var ring = new EllipseGeometry(new Rect(P(cx - 6.5, -2), P(cx + 6.5, 2)))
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

        int points = PointsOf(echelon);
        var dot = Palette.Brush(hollow ? color : background);
        for (int q = 0; q < points; q++)
            context.DrawEllipse(dot, null, P((q - (points - 1) / 2.0) * 4.6, 7.2), 1.5 * scale, 1.5 * scale);

        double size = (label.Length > 2 ? 6.5 : label.Length > 1 ? 8 : 9.5) * scale;
        var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, size,
            Palette.Brush(hollow ? color : background));
        var at = P(0, points > 0 ? -1.2 : 2.2);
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
    }
}
