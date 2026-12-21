namespace SpaceOpera.Ui;

using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;

/// <summary>
/// Pictogrammes de la planche ART v101 (data/ui-pictos.json) : 38 icônes de modules (viewBox −14..14, carré plein à la
/// couleur de la nation, coin coupé si volatil, tracé faux-blanc) et 16 pictos de ressources (viewBox −10..10).
/// Petit lecteur SVG limité à ce que la planche exporte : path, rect, circle, ellipse, g avec transform
/// (translate, rotate, scale), fill, stroke, stroke-width, stroke-dasharray, opacity. Les textes sont ignorés.
/// </summary>
public static class Pictos
{
    /// <summary>Couleur de nation de l'export ART (Hollmark), remplacée au dessin.</summary>
    private const string ExportNation = "#157A73";
    private static Dictionary<string, XElement> _modules = new(StringComparer.Ordinal);
    private static Dictionary<string, (Color Color, XElement Svg)> _resources = new(StringComparer.Ordinal);

    /// <summary>Clé ART de l'icône de chaque famille codée.</summary>
    public static readonly IReadOnlyDictionary<string, string> FamilyIcon = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["generator"] = "reacteur", ["thruster"] = "propulseur", ["hyperdrive"] = "distorpeur", ["sensor"] = "senseurs",
        ["deflector"] = "deflecteur", ["jammer"] = "brouilleur", ["tank"] = "reservoir", ["store"] = "magasin",
        ["hold"] = "soute", ["rack"] = "rack", ["cannon"] = "canon", ["ray"] = "rayon", ["launcher"] = "lanceur", ["bridge"] = "pont",
        ["central"] = "central", ["staff"] = "pont-amiral", ["workshop"] = "avaries", ["yard"] = "chantier", ["tower"] = "tour",
        ["quarters"] = "quartiers", ["hangar"] = "baie", ["foyer"] = "foyer", ["barracks"] = "baraquement",
    };

    /// <summary>Anciennes clés ART et leur remplaçante (n° 1026-1028, planche v112) : un ancien export reste lisible.</summary>
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["munitions"] = "rack", ["cambuse"] = "magasin", ["fret"] = "soute", ["conduite"] = "central", ["hangar"] = "baie",
        ["rack"] = "munitions", ["magasin"] = "cambuse", ["soute"] = "fret", ["central"] = "conduite",
    };

    public static void Load(string path)
    {
        if (!File.Exists(path)) return;
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        _modules = doc.RootElement.GetProperty("modules").EnumerateObject()
            .ToDictionary(p => p.Name, p => XElement.Parse(p.Value.GetProperty("svg").GetString()!), StringComparer.Ordinal);
        _resources = doc.RootElement.GetProperty("ressources").EnumerateObject()
            .ToDictionary(p => p.Name, p => (Color.Parse(p.Value.GetProperty("couleur").GetString()!), XElement.Parse(p.Value.GetProperty("svg").GetString()!)),
                StringComparer.Ordinal);
    }

    /// <summary>Luminance relative (sRGB linéarisé).</summary>
    public static double Luminance(Color c)
    {
        static double Lin(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    /// <summary>Icône de module de côté <paramref name="size"/> centrée en <paramref name="center"/>.</summary>
    public static bool DrawModule(DrawingContext c, string key, Point center, double size, Color nation, double opacity = 1)
    {
        if (!_modules.TryGetValue(key, out var svg) && !(Aliases.TryGetValue(key, out var alias) && _modules.TryGetValue(alias, out svg)))
            return false;
        using (c.PushOpacity(opacity))
        using (c.PushTransform(Matrix.CreateScale(size / 28, size / 28) * Matrix.CreateTranslation(center.X, center.Y)))
            Draw(c, svg, col => col.Equals(ExportNation, StringComparison.OrdinalIgnoreCase) ? nation : Color.Parse(col));
        return true;
    }

    /// <summary>Pastille de ressource de rayon <paramref name="radius"/> : teinte, contour fin, picto noir ou blanc selon la clarté (n° 888).</summary>
    public static bool DrawResource(DrawingContext c, string key, Point center, double radius, Color outline)
    {
        if (!_resources.TryGetValue(key, out var r)) return false;
        c.DrawEllipse(new SolidColorBrush(r.Color), new Pen(new SolidColorBrush(outline), 0.8 * radius / 10), center, radius, radius);
        var ink = Luminance(r.Color) > 0.35 ? Color.Parse("#0A0A0A") : Colors.White;
        using (c.PushTransform(Matrix.CreateScale(radius / 10, radius / 10) * Matrix.CreateTranslation(center.X, center.Y)))
            Draw(c, r.Svg, col => col.Equals("#000000", StringComparison.OrdinalIgnoreCase) ? ink : Color.Parse(col));
        return true;
    }

    private static double Num(XElement e, string name, double fallback = 0) =>
        e.Attribute(name) is { } a ? double.Parse(a.Value, CultureInfo.InvariantCulture) : fallback;

    private static Matrix TransformOf(string? text)
    {
        var m = Matrix.Identity;
        if (string.IsNullOrWhiteSpace(text)) return m;
        foreach (var part in text.Split(')', StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = part.Split('(');
            if (bits.Length < 2) continue;
            var v = bits[1].Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();
            Matrix t = bits[0].Trim() switch
            {
                "translate" => Matrix.CreateTranslation(v[0], v.Length > 1 ? v[1] : 0),
                "scale" => Matrix.CreateScale(v[0], v.Length > 1 ? v[1] : v[0]),
                "rotate" when v.Length == 3 => Matrix.CreateTranslation(-v[1], -v[2]) * Matrix.CreateRotation(v[0] * Math.PI / 180) * Matrix.CreateTranslation(v[1], v[2]),
                "rotate" => Matrix.CreateRotation(v[0] * Math.PI / 180),
                _ => Matrix.Identity,
            };
            m = t * m; // SVG : la transformation de gauche s'applique en dernier
        }
        return m;
    }

    private static void Draw(DrawingContext c, XElement e, Func<string, Color> color)
    {
        using var _ = c.PushTransform(TransformOf(e.Attribute("transform")?.Value));
        using var __ = c.PushOpacity(Num(e, "opacity", 1));
        string tag = e.Name.LocalName;
        if (tag is "svg" or "g")
        {
            foreach (var child in e.Elements()) Draw(c, child, color);
            return;
        }
        string? fill = e.Attribute("fill")?.Value, stroke = e.Attribute("stroke")?.Value;
        IBrush? brush = fill is null ? new SolidColorBrush(color("#000000")) : fill == "none" ? null : new SolidColorBrush(color(fill));
        IPen? pen = stroke is null or "none" ? null : new Pen(new SolidColorBrush(color(stroke)), Num(e, "stroke-width", 1))
        {
            LineCap = e.Attribute("stroke-linecap")?.Value == "round" ? PenLineCap.Round : PenLineCap.Flat,
            LineJoin = e.Attribute("stroke-linejoin")?.Value == "round" ? PenLineJoin.Round : PenLineJoin.Miter,
            DashStyle = e.Attribute("stroke-dasharray") is { } d
                ? new DashStyle(d.Value.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(s => double.Parse(s, CultureInfo.InvariantCulture) / Num(e, "stroke-width", 1)), 0)
                : null,
        };
        switch (tag)
        {
            case "path": c.DrawGeometry(brush, pen, StreamGeometry.Parse(e.Attribute("d")!.Value)); break;
            case "rect": c.DrawRectangle(brush, pen, new Rect(Num(e, "x"), Num(e, "y"), Num(e, "width"), Num(e, "height"))); break;
            case "circle": c.DrawEllipse(brush, pen, new Point(Num(e, "cx"), Num(e, "cy")), Num(e, "r"), Num(e, "r")); break;
            case "ellipse": c.DrawEllipse(brush, pen, new Point(Num(e, "cx"), Num(e, "cy")), Num(e, "rx"), Num(e, "ry")); break;
        }
    }
}
