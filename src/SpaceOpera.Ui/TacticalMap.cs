namespace SpaceOpera.Ui;

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Definitions;
using SpaceOpera.Core.Geometry;
using SpaceOpera.Core.Journal;

/// <summary>
/// Carte tactique, vue des capteurs sur fond faux-noir (n° 389). Icônes de coques (n° 332, 334) : carré et triangle
/// fusionnés dans un rectangle 2×1, pointe vers le cap, lettre du type au centre, couleur de la nation (n° 390).
/// Vue d'un camp : ses vaisseaux vrais, et l'ennemi tel que le voit sa table de contacts, plein si détecté cet impulse,
/// creux si fantôme (n° 405). Vue « vérité » : tout l'état vrai, pour le débogage et le rejeu.
/// </summary>
public sealed class TacticalMap : Control
{
    private const double Unit = 9; // demi-hauteur d'icône en pixels : l'icône garde sa taille au zoom (n° 325)

    public BattleState? State { get; set; }
    public IReadOnlyList<BattleEvent> ImpulseEvents { get; set; } = [];
    /// <summary>Camp dont on affiche la perception ; null = vérité.</summary>
    public SideId? Viewpoint { get; set; }
    public ShipId? Selected { get; set; }
    /// <summary>Emprise de la carte en UDT, fixée pour tout le rejeu afin que l'échelle ne saute pas.</summary>
    public (Vec2 Min, Vec2 Max) Extent { get; set; } = (new Vec2(-100, -100), new Vec2(100, 100));

    public event Action<ShipId?>? ShipClicked;

    private static readonly Typeface Face = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);

    private double _scale = 1;
    private Point _origin;

    // Le plan de la grille a l'axe y vers le bas, comme l'écran (n° 1356) : pas de retournement, sinon la carte serait
    // vue en miroir (tribord à gauche).
    private Point ToScreen(Vec2 p) => new(_origin.X + (p.X - Extent.Min.X) * _scale, _origin.Y + (p.Y - Extent.Min.Y) * _scale);

    public override void Render(DrawingContext context)
    {
        var size = Extent.Max - Extent.Min;
        double w = Math.Max(1, Bounds.Width), h = Math.Max(1, Bounds.Height);
        _scale = Math.Min((w - 40) / Math.Max(1, size.X), (h - 40) / Math.Max(1, size.Y));
        _origin = new Point((w - size.X * _scale) / 2, (h - size.Y * _scale) / 2);
        context.FillRectangle(Palette.Brush(Palette.Background), new Rect(0, 0, w, h));
        if (State is null) return;

        DrawScale(context, h);
        var faint = new Pen(Palette.Brush(Color.FromArgb(90, Palette.Ink.R, Palette.Ink.G, Palette.Ink.B)), 1, new DashStyle([4, 4], 0));
        if (State.Emergence is { } z && (Viewpoint is null || Viewpoint == State.Defender || Viewpoint == z.Side))
            context.DrawEllipse(null, faint, ToScreen(z.Center), z.Radius * _scale, z.Radius * _scale);
        foreach (var exit in State.ExitPoints)
        {
            var c = ToScreen(exit);
            context.DrawRectangle(null, new Pen(Palette.Brush(Palette.Ink), 1), new Rect(c.X - 5, c.Y - 5, 10, 10));
        }

        DrawOccupiedHexes(context);
        DrawFire(context);
        foreach (var swarm in State.Swarms.Where(s => s.Count > 0 && Visible(s.Side)).OrderBy(s => s.Id.Value))
            DrawSwarm(context, swarm);

        foreach (var ship in State.Ships.OrderBy(s => s.Id.Value))
        {
            if (Viewpoint is { } side && ship.Side != side) continue;
            if (ship.Status is ShipStatus.Destroyed or ShipStatus.Escaped) continue;
            // Épave : couleur de la nation éteinte, pour ne pas la confondre avec un fantôme (creux, n° 405).
            var color = Palette.OfSide(ship.Side);
            if (ship.Status == ShipStatus.Wreck) color = Color.FromArgb(110, color.R, color.G, color.B);
            if (ship.Design.IsStation)
                DrawStation(context, ship.Position, color, ship.Design.Station ?? StationClass.Bastion, filled: true, selected: ship.Id == Selected);
            else
                DrawShip(context, ship.Position, ship.Heading, color, HullLetters.Of(ship.Design.Hull),
                    filled: true, selected: ship.Id == Selected);
        }
        if (Viewpoint is { } me) DrawContacts(context, me);
        DrawStackCounts(context);
        DrawEmblems(context);
        DrawFormations(context);
    }

    /// <summary>
    /// Contour de l'hexagone de chaque pion (n° 1356, 1373 : combat à plat, pion centré), dès qu'une case fait au moins
    /// 6 pixels à l'écran. Hexagone à sommet en haut, de largeur 1 dans le plan.
    /// </summary>
    private void DrawOccupiedHexes(DrawingContext context)
    {
        if (_scale < 6) return;
        var pen = new Pen(Palette.Brush(Color.FromArgb(110, Palette.Ink.R, Palette.Ink.G, Palette.Ink.B)), 1);
        double r = _scale / Math.Sqrt(3);
        foreach (var hex in VisiblePawns().Select(p => p.Hex).Distinct())
        {
            var c = ToScreen(hex.ToPlane());
            var g = new StreamGeometry();
            using (var x = g.Open())
            {
                for (int i = 0; i < 6; i++)
                {
                    double a = Math.PI / 6 + i * Math.PI / 3;
                    var p = new Point(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
                    if (i == 0) x.BeginFigure(p, false); else x.LineTo(p);
                }
                x.EndFigure(true);
            }
            context.DrawGeometry(null, pen, g);
        }
    }

    /// <summary>Stack (n° 1362) : un seul pion à l'écran, avec le nombre de vaisseaux de l'hexagone à sa droite.</summary>
    private void DrawStackCounts(DrawingContext context)
    {
        foreach (var group in VisiblePawns().GroupBy(p => (p.Side.Value, p.Hex.Q, p.Hex.R)).Where(g => g.Count() > 1).OrderBy(g => g.Key))
        {
            var first = group.First();
            var c = ToScreen(first.Hex.ToPlane());
            var text = new FormattedText("×" + group.Count().ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Face, 10, Palette.Brush(Palette.OfSide(first.Side)));
            context.DrawText(text, new Point(c.X + 2.6 * Unit, c.Y - 2.2 * Unit));
        }
    }

    /// <summary>
    /// Jamais la couleur seule (n° 1396, 1424) : l'emblème de l'emplacement du pool sous chaque pion, à gauche, à l'encre
    /// du fond ; il suit l'emplacement et non la nation.
    /// </summary>
    private void DrawEmblems(DrawingContext context)
    {
        foreach (var pawn in VisiblePawns().Distinct().OrderBy(p => (p.Side.Value, p.Hex.Q, p.Hex.R)))
        {
            var c = ToScreen(pawn.Hex.ToPlane());
            Symbols.DrawEmblem(context, new Point(c.X - 2.4 * Unit, c.Y + 2.6 * Unit), Palette.SlotOf(pawn.Side), Palette.Ink, 0.75);
        }
    }

    /// <summary>Pions visibles : vaisseaux du camp (ou tous, en vérité) et contacts ennemis à leur dernier hexagone.</summary>
    private IEnumerable<(SideId Side, Hex Hex)> VisiblePawns()
    {
        foreach (var ship in State!.Ships.Where(s => s.Status is ShipStatus.Active or ShipStatus.Wreck && Visible(s.Side)))
            yield return (ship.Side, ship.Hex);
        if (Viewpoint is not { } me) yield break;
        foreach (var c in State.ContactsOf(me).Tracks.Where(c => c.BestLevel > Core.Definitions.ContactLevel.None))
            if (State.Ships.FirstOrDefault(s => s.Id.Value == c.TrackId) is { } enemy)
                yield return (enemy.Side, c.LastHex);
    }

    /// <summary>
    /// Écu de chaque formation visible au-dessus de ses vaisseaux, à partir de l'escadre (n° 683, 688, 691, 702) :
    /// numéro arabe, chevron mobile, points de taille sous l'écu. Une flottille de vaisseaux se montre par ses vaisseaux.
    /// Le pavillon porte sa marque, un point sur le bord gauche (n° 545).
    /// </summary>
    private void DrawFormations(DrawingContext context)
    {
        // Stack de formations (n° 1457) : un seul pion, donc un seul écu au-dessus de l'hexagone. Retenu (CODE) : l'écu prend
        // l'échelon le plus haut du stack et le numéro de sa première formation ; l'effectif est le nombre à droite du pion.
        var merged = new HashSet<int>();
        foreach (var stack in Stacks.Of(State!.Ships.Where(s => Visible(s.Side))))
        {
            var squadrons = stack.Select(s => State.SquadronOf(s)).OfType<SquadronState>().Distinct().OrderBy(q => q.Id.Value).ToList();
            if (squadrons.Count < 2) continue;
            var side = stack[0].Side;
            var echelon = squadrons.Max(q => q.Echelon);
            var c = ToScreen(stack[0].Hex.ToPlane());
            if (Symbols.HasShield(echelon))
                Symbols.DrawNavalFormation(context, new Point(c.X, c.Y - 5.5 * Unit - 2), Palette.OfSide(side), Palette.InkOn(Palette.OfSide(side)),
                    (squadrons[0].Id.Value + 1).ToString(CultureInfo.InvariantCulture), echelon, mobile: true, scale: 0.9);
            foreach (var q in squadrons)
                if (State.Ships.Where(s => s.Side == q.Side && s.Squadron == q.Id && s.Status == ShipStatus.Active).All(s => s.Hex == stack[0].Hex))
                    merged.Add(q.Id.Value);
        }
        foreach (var sq in State.Squadrons.Where(q => Visible(q.Side)).OrderBy(q => q.Id.Value))
        {
            var ships = State.Ships.Where(s => s.Side == sq.Side && s.Squadron == sq.Id && s.Status == ShipStatus.Active).ToList();
            if (ships.Count == 0) continue;
            var top = ships.Select(s => ToScreen(s.Position)).OrderBy(p => p.Y).First();
            var centroid = ships.Aggregate(Vec2.Zero, (a, s) => a + s.Position) * (1.0 / ships.Count);
            // Une formation de stations est fixe (fortification) : trait sous l'écu au lieu du chevron (n° 683, 691).
            bool mobile = !ships.All(s => s.Design.IsStation);
            var anchor = new Point(ToScreen(centroid).X, top.Y - (mobile ? 5.5 : 6.5) * Unit);
            if (Symbols.HasShield(sq.Echelon) && !merged.Contains(sq.Id.Value))
                Symbols.DrawNavalFormation(context, new Point(anchor.X, anchor.Y - 2), Palette.OfSide(sq.Side), Palette.InkOn(Palette.OfSide(sq.Side)),
                    (sq.Id.Value + 1).ToString(CultureInfo.InvariantCulture), sq.Echelon, mobile, scale: 0.9);
            if (sq.Flagship is { } f && State.Ships.FirstOrDefault(s => s.Id == f) is { Status: ShipStatus.Active } flag)
            {
                var c = ToScreen(flag.Position);
                double left = flag.Design.IsStation ? StationRadius(flag.Design.Station ?? StationClass.Bastion) : 2 * Unit;
                context.DrawEllipse(Palette.Brush(Palette.Ink), new Pen(Palette.Brush(Palette.Background), 1.3),
                    new Point(c.X - left, c.Y), 3.4, 3.4);
            }
        }
    }

    private bool Visible(SideId side) => Viewpoint is null || Viewpoint == side;

    /// <summary>Ennemis vus par la table de contacts du camp : plein si revus cet impulse, creux sinon (n° 405).</summary>
    private void DrawContacts(DrawingContext context, SideId me)
    {
        var table = State!.ContactsOf(me);
        foreach (var c in table.Tracks)
        {
            if (c.BestLevel == Core.Definitions.ContactLevel.None) continue;
            var enemy = State.Ships.FirstOrDefault(s => s.Id.Value == c.TrackId);
            var color = enemy is null ? Palette.Barbarians : Palette.OfSide(enemy.Side);
            string letter = c.Hull is { } hull ? HullLetters.Of(hull) : "?";
            double heading = c.LastVelocity.Length > 1e-6 ? Math.Atan2(c.LastVelocity.Y, c.LastVelocity.X) : 0;
            if (c.Hull == HullCategory.Station)
            {
                // La classe de station n'est connue qu'à l'identification ; avant, l'icône la plus petite.
                var known = c.DesignId is not null && enemy?.Design.Station is { } k ? k : StationClass.Bastion;
                DrawStation(context, c.LastPosition, color, known, filled: !c.IsGhost(State.Impulse),
                    selected: enemy is not null && enemy.Id == Selected);
                continue;
            }
            DrawShip(context, c.LastPosition, heading, color, letter, filled: !c.IsGhost(State.Impulse),
                selected: enemy is not null && enemy.Id == Selected);
        }
    }

    /// <summary>Rayon à l'écran de l'icône de station : unités de la planche × (Unit ÷ 9).</summary>
    private static double StationRadius(StationClass c) => Symbols.FortRadius(c) * Unit / 9;

    private void DrawStation(DrawingContext context, Vec2 position, Color color, StationClass c, bool filled, bool selected)
    {
        var center = ToScreen(position);
        double r = StationRadius(c);
        Symbols.DrawFort(context, center, color, Palette.Background, Stations.Bastions(c), r, filled);
        if (selected) context.DrawEllipse(null, new Pen(Palette.Brush(Palette.Chartreuse), 2), center, r + Unit, r + Unit);
    }

    private void DrawShip(DrawingContext context, Vec2 position, double heading, Color color, string letter, bool filled, bool selected)
    {
        var center = ToScreen(position);
        // Le plan a déjà l'axe y vers le bas, comme l'écran : le cap s'applique tel quel.
        double cos = Math.Cos(heading), sin = Math.Sin(heading);
        Point P(double x, double y) => new(center.X + (x * cos - y * sin) * Unit, center.Y + (x * sin + y * cos) * Unit);
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(P(-2, -1), true);
            g.LineTo(P(0, -1));
            g.LineTo(P(2, 0));
            g.LineTo(P(0, 1));
            g.LineTo(P(-2, 1));
            g.EndFigure(true);
        }
        var brush = Palette.Brush(color);
        context.DrawGeometry(filled ? brush : null, new Pen(brush, 2), geometry);
        if (selected) context.DrawEllipse(null, new Pen(Palette.Brush(Palette.Chartreuse), 2), center, 3 * Unit, 3 * Unit);
        var text = new FormattedText(letter, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 11,
            Palette.Brush(filled ? Palette.InkOn(color) : color));
        context.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
    }

    /// <summary>Parasites = 1 à 3 triangles à lettre selon le rang, et leur nombre (n° 332, 702) ; salve de missiles = point et nombre.</summary>
    private void DrawSwarm(DrawingContext context, SwarmState swarm)
    {
        var c = ToScreen(swarm.Position);
        var brush = Palette.Brush(Palette.OfSide(swarm.Side));
        string label;
        if (swarm.Parasite is { } p)
        {
            // Symbols compte le cap avec y vers le haut ; le plan de la grille a y vers le bas.
            double heading = swarm.Velocity.Length > 1e-6 ? -Math.Atan2(swarm.Velocity.Y, swarm.Velocity.X) : 0;
            Symbols.DrawParasites(context, c, heading, Palette.OfSide(swarm.Side), Palette.InkOn(Palette.OfSide(swarm.Side)), HullLetters.Of(p.Role),
                swarm.Echelon ?? NavalEchelon.Aile, filled: true, scale: 1.0);
            label = swarm.Count.ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            context.DrawEllipse(brush, null, c, 3, 3);
            label = swarm.Count.ToString(CultureInfo.InvariantCulture);
        }
        var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 9, Palette.Brush(Palette.Ink));
        double dx = swarm.Parasite is null ? 7 : 7 + 9 * ((swarm.Echelon is NavalEchelon.Aile or null) ? 0 : 1);
        context.DrawText(text, new Point(c.X + dx, c.Y - 6));
    }

    /// <summary>Traits de tir de l'impulse : faux-blanc pour un coup au but, discret pour un raté.</summary>
    private void DrawFire(DrawingContext context)
    {
        var hit = new Pen(Palette.Brush(Palette.Rose), 1.5);
        var miss = new Pen(Palette.Brush(Color.FromArgb(70, Palette.Ink.R, Palette.Ink.G, Palette.Ink.B)), 1);
        foreach (var e in ImpulseEvents.Where(e => e.Type is "Hit" or "Miss"))
        {
            var from = State!.Ships.FirstOrDefault(s => s.Id.Value == e.Source);
            var to = State.Ships.FirstOrDefault(s => s.Id.Value == e.Target);
            if (from is null || to is null || !Visible(from.Side) && !Visible(to.Side)) continue;
            context.DrawLine(e.Type == "Hit" ? hit : miss, ToScreen(from.Position), ToScreen(to.Position));
        }
    }

    private void DrawScale(DrawingContext context, double h)
    {
        double udt = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1, 120 / _scale))));
        var pen = new Pen(Palette.Brush(Palette.Ink), 1);
        var start = new Point(16, h - 16);
        context.DrawLine(pen, start, new Point(16 + udt * _scale, h - 16));
        var text = new FormattedText($"{udt:0} cases", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 10, Palette.Brush(Palette.Ink));
        context.DrawText(text, new Point(16, h - 32));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (State is null) return;
        var p = e.GetPosition(this);
        var hit = State.Ships
            .Where(s => s.Status is ShipStatus.Active or ShipStatus.Wreck && (Viewpoint is null || s.Side == Viewpoint
                || State.ContactsOf(Viewpoint.Value).Find(s.Id.Value) is { BestLevel: > Core.Definitions.ContactLevel.None }))
            .Select(s => (s, d: Distance(p, ToScreen(Viewpoint is { } v && s.Side != v
                ? State.ContactsOf(v).Find(s.Id.Value)!.LastPosition : s.Position))))
            .Where(x => x.d <= 3 * Unit)
            .OrderBy(x => x.d).Select(x => (ShipId?)x.s.Id).FirstOrDefault();
        ShipClicked?.Invoke(hit);
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
