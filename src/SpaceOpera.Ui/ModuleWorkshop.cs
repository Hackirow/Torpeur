namespace SpaceOpera.Ui;

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using SpaceOpera.Core.Design;

/// <summary>
/// Atelier des modules (consigne JB du 13/12) : pour chaque famille revue, une IHM de consultation en plan d'ingénierie
/// et une IHM de conception à curseurs, dans la grammaire de la planche ART (fond faux-noir, trait faux-blanc).
/// Le calcul est celui de <see cref="ModuleDesigner"/> ; rien n'est encore branché sur la bataille.
/// </summary>
public sealed class ModuleWorkshop : Window
{
    private readonly ModuleFamilies _families;
    private readonly Blueprint _plan = new();
    private readonly Blueprint _preview = new() { Draft = true };
    private readonly StackPanel _controls = new() { Spacing = 6, Margin = new Thickness(12), Width = 320 };
    private readonly TabControl _tabs = new();
    private readonly TextBlock _validation = new() { TextWrapping = TextWrapping.Wrap, Foreground = Palette.Brush(Palette.Chartreuse) };
    private ModuleFamilyDef _family;
    private ModuleDesign _design;

    public ModuleWorkshop(ModuleFamilies families, string? familyId = null)
    {
        _families = families;
        Title = "Torpeur — atelier des modules navals";
        Width = 1440;
        Height = 900;
        Background = Palette.Brush(Palette.FauxNoir);
        _family = familyId is null ? families.Families[0] : families.Family(familyId);
        _design = ModuleDesigner.Default(_family);

        var side = new StackPanel { Spacing = 2, Margin = new Thickness(8), Width = 200 };
        foreach (var group in families.Groups)
        {
            side.Children.Add(new TextBlock
            {
                Text = group.Label.ToUpperInvariant(), FontWeight = FontWeight.Bold, FontSize = 11, Margin = new Thickness(0, 10, 0, 2),
                Foreground = Palette.Brush(Palette.FauxBlanc), Opacity = group.Ready ? 1 : 0.5,
            });
            var members = families.Families.Where(f => f.Group == group.Id).ToList();
            if (!group.Ready || members.Count == 0)
            {
                side.Children.Add(new TextBlock { Text = "à venir", FontSize = 11, Opacity = 0.5, Foreground = Palette.Brush(Palette.FauxBlanc), Margin = new Thickness(8, 0) });
                continue;
            }
            foreach (var f in members)
            {
                var button = new Button { Content = f.Label, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 2) };
                button.Click += (_, _) => SelectFamily(f.Id);
                side.Children.Add(button);
            }
        }

        var designPane = new DockPanel();
        var scroll = new ScrollViewer { Content = _controls };
        DockPanel.SetDock(scroll, Dock.Right);
        designPane.Children.Add(scroll);
        designPane.Children.Add(new Viewbox { Child = _preview, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top });

        _tabs.ItemsSource = new[]
        {
            new TabItem { Header = "Plan d'ingénierie", Content = new Viewbox { Child = _plan, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top } },
            new TabItem { Header = "Conception", Content = designPane },
        };
        var root = new DockPanel();
        var sideScroll = new ScrollViewer { Content = side };
        DockPanel.SetDock(sideScroll, Dock.Left);
        root.Children.Add(sideScroll);
        root.Children.Add(_tabs);
        Content = root;
        Rebuild();
    }

    /// <summary>0 = plan d'ingénierie, 1 = conception.</summary>
    public void SetTab(int index) => _tabs.SelectedIndex = index;

    public void SelectFamily(string id)
    {
        _family = _families.Family(id);
        _design = ModuleDesigner.Default(_family);
        Rebuild();
    }

    /// <summary>
    /// Applique une conception (taille, curseurs, dimensions) : ligne de commande et rendu sans écran. Une clé qui
    /// nomme une dimension de la famille (n° 973) règle cette dimension ; les autres règlent les curseurs. Taille 0 =
    /// taille minimale imposée par les dimensions.
    /// </summary>
    public void Apply(int size, IReadOnlyDictionary<string, int> settings, double? targetRange = null)
    {
        var dimensionIds = ModuleDesigner.DimensionsOf(_family).Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        var sliders = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var dimensions = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (k, v) in settings) (dimensionIds.Contains(k) ? dimensions : sliders)[k] = v;
        _design = _design with { Sliders = sliders, Dimensions = dimensions, TargetRange = targetRange ?? _design.TargetRange };
        _design = _design with { Size = size > 0 ? size : Math.Max(1, ModuleDesigner.MinSizeOf(_family, _design)) };
        Rebuild();
    }

    /// <summary>Date, lieu et responsable de la conception (JB, 13/12).</summary>
    /// <summary>Ressource stockée, une seule par modèle (n° 863, 1026).</summary>
    public void ChooseResource(string resource)
    {
        _design = _design with { Resource = resource };
        Rebuild();
    }

    public void Sign(string? designer, string? place, string? date)
    {
        _design = _design with { Designer = designer ?? _design.Designer, Place = place ?? _design.Place, Date = date ?? _design.Date };
        Rebuild();
    }

    private void Update(ModuleDesign design)
    {
        _design = design;
        _preview.Sheet = ModuleDesigner.Compute(_family, _design);
        _preview.InvalidateVisual();
        _validation.Text = "";
    }

    private void Rebuild()
    {
        var sheet = ModuleDesigner.Compute(_family, _design);
        _plan.Sheet = sheet;
        _preview.Sheet = sheet;
        _plan.InvalidateVisual();
        _preview.InvalidateVisual();
        _controls.Children.Clear();
        var white = Palette.Brush(Palette.FauxBlanc);

        var name = new TextBox { Text = _design.Name };
        name.TextChanged += (_, _) => Update(_design with { Name = name.Text ?? "" });
        _controls.Children.Add(Caption("Modèle"));
        _controls.Children.Add(name);

        foreach (var (label, get, set) in new (string, Func<ModuleDesign, string?>, Func<ModuleDesign, string, ModuleDesign>)[]
        {
            ("Responsable de la conception (personnage)", d => d.Designer, (d, v) => d with { Designer = v }),
            ("Lieu (planète ou système)", d => d.Place, (d, v) => d with { Place = v }),
            ("Date", d => d.Date, (d, v) => d with { Date = v }),
        })
        {
            var box = new TextBox { Text = get(_design) ?? "" };
            box.TextChanged += (_, _) => Update(set(_design, box.Text ?? ""));
            _controls.Children.Add(Caption(label));
            _controls.Children.Add(box);
        }

        _controls.Children.Add(Caption("Taille (emplacements)"));
        var size = new SizeStepper { Min = 1, Max = ModuleDesigner.MaxSize, Value = _design.Size };
        size.ValueChanged += v => Update(_design with { Size = v });
        _controls.Children.Add(size);

        // Dimensions (n° 973) : même réglage que la taille (n° 983) ; la taille suit la taille minimale qu'elles imposent.
        foreach (var dim in ModuleDesigner.DimensionsOf(_family))
        {
            var caption = Caption(dim.Label + (dim.Minus is { } m && dim.Plus is { } pl ? $"  ({m} ↔ {pl})" : "")
                + (dim.Options is { Count: > 0 } opts ? $"  ({string.Join(" · ", opts)})" : ""));
            var step = new SizeStepper { Min = dim.Min, Max = dim.Max, Value = ModuleDesigner.Dimension(dim, _design) };
            step.ValueChanged += v =>
            {
                var dims = new SortedDictionary<string, int>(StringComparer.Ordinal);
                foreach (var (k, x) in _design.Dimensions ?? new SortedDictionary<string, int>()) dims[k] = x;
                dims[dim.Id] = v;
                var next = _design with { Dimensions = dims };
                int min = ModuleDesigner.MinSizeOf(_family, next);
                if (next.Size < min) { next = next with { Size = min }; size.Value = min; }
                Update(next);
            };
            _controls.Children.Add(caption);
            _controls.Children.Add(step);
        }

        if (_family.TargetRange is not null)
        {
            _controls.Children.Add(Caption("Portée cible (cases), bande verte, jaune, rouge (n° 861)"));
            var range = new NumericUpDown { Minimum = 1, Maximum = 200, Increment = 1, Value = (decimal)(_design.TargetRange ?? 10), FormatString = "0" };
            range.ValueChanged += (_, e) => Update(_design with { TargetRange = (double)(e.NewValue ?? 10) });
            _controls.Children.Add(range);
        }

        _controls.Children.Add(Caption("Curseurs à 5 crans (n° 961)"));
        foreach (var slider in ModuleDesigner.SlidersOf(_family))
        {
            var (min, max) = ModuleDesigner.Range(slider);
            var value = new TextBlock { Foreground = white, FontWeight = FontWeight.Bold, HorizontalAlignment = HorizontalAlignment.Right };
            var effect = new TextBlock { Foreground = white, FontSize = 11, Opacity = 0.8, TextWrapping = TextWrapping.Wrap };
            var notches = new NotchSelector { Min = min, Max = max, Value = ModuleDesigner.Notch(slider, _design), Axis = slider.Steps is null };
            void Show(int n)
            {
                value.Text = NotchText(slider, n);
                effect.Text = EffectText(slider, ModuleDesigner.X(slider, n));
            }
            notches.ValueChanged += n =>
            {
                Show(n);
                var sliders = new SortedDictionary<string, int>(StringComparer.Ordinal);
                foreach (var (k, v) in _design.Sliders) sliders[k] = v;
                sliders[slider.Id] = n;
                Update(_design with { Sliders = sliders });
            };
            Show(notches.Value);
            var head = new DockPanel();
            DockPanel.SetDock(value, Dock.Right);
            head.Children.Add(value);
            head.Children.Add(new TextBlock
            {
                Text = slider.Label + (slider.Provisional ? "  (provisoire)" : ""),
                Foreground = slider.Provisional ? Palette.Brush(Palette.Rose) : white,
            });
            var poles = new DockPanel();
            if (slider.Minus is not null || slider.Plus is not null)
            {
                var plus = new TextBlock { Text = (slider.Plus ?? "") + " ›", FontSize = 11, Opacity = 0.7, Foreground = white };
                DockPanel.SetDock(plus, Dock.Right);
                poles.Children.Add(plus);
                poles.Children.Add(new TextBlock { Text = "‹ " + (slider.Minus ?? ""), FontSize = 11, Opacity = 0.7, Foreground = white });
            }
            _controls.Children.Add(new StackPanel { Spacing = 2, Margin = new Thickness(0, 6, 0, 0), Children = { head, notches, poles, effect } });
        }

        var validate = new Button
        {
            Content = "HOMOLOGUER LE MODÈLE", Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, FontWeight = FontWeight.Bold, Padding = new Thickness(12),
            Foreground = Palette.Brush(Palette.Chartreuse), Background = Palette.Brush(Palette.FauxNoir),
            BorderBrush = Palette.Brush(Palette.Chartreuse), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(0),
        };
        validate.Click += (_, _) => Validate();
        _controls.Children.Add(validate);
        _controls.Children.Add(new TextBlock
        {
            Text = $"{Or(_design.Designer)} · {Or(_design.Place)} · {Or(_design.Date)}", FontSize = 11, Opacity = 0.8,
            Foreground = white, HorizontalAlignment = HorizontalAlignment.Center,
        });
        _controls.Children.Add(_validation);
    }

    /// <summary>Validation : le modèle conforme devient le plan d'ingénierie consulté ; sinon les écarts s'affichent.</summary>
    private void Validate()
    {
        var sheet = ModuleDesigner.Compute(_family, _design);
        if (sheet.Issues.Count > 0)
        {
            _validation.Foreground = Palette.Brush(Palette.Rose);
            _validation.Text = string.Join("\n", sheet.Issues);
            return;
        }
        _plan.Sheet = sheet;
        _plan.InvalidateVisual();
        _validation.Foreground = Palette.Brush(Palette.Chartreuse);
        _validation.Text = $"Modèle « {_design.Name} » homologué : voir le plan d'ingénierie.";
    }

    private static string Or(string? v) => string.IsNullOrWhiteSpace(v) ? "—" : v;

    private static TextBlock Caption(string text) =>
        new() { Text = text, FontSize = 11, Opacity = 0.8, Foreground = Palette.Brush(Palette.FauxBlanc), Margin = new Thickness(0, 6, 0, 0) };

    private static string NotchText(DesignSlider slider, int n)
    {
        if (slider.Steps is { } st) return $"{st[Math.Clamp(n, 0, st.Count - 1)]} %";
        return n switch { 0 => "neutre", 1 => "léger +1", -1 => "léger −1", 2 => "lourd +2", _ => "lourd −2" };
    }

    private string EffectText(DesignSlider slider, int x)
    {
        if (slider.Id == ModuleDesigner.Automation && _family.Ground)
            return x == 0 ? "personnel de la fiche" : $"experts {(x > 0 ? "+" : "−")}{Math.Abs(x)} %, Défense et Cohésion {(x > 0 ? "+" : "−")}{Math.Abs(x)} %";
        if (slider.Id == ModuleDesigner.Automation)
            return x == 0 ? "équipage de la fiche" : x > 0 ? $"équipage −{x} %, part de spécialistes {50 + x / 2} %" : $"équipage +{-x} %, en marins";
        if (x == 0) return "sans effet";
        string effects = string.Join(", ", slider.Effects.Select(e => $"{(e.Percent * x >= 0 ? "+" : "−")}{Math.Abs(e.Percent * x).ToString("0", CultureInfo.InvariantCulture)} % {(_family.Property(e.Property)?.Label ?? e.Property).ToLowerInvariant()}"));
        return slider.Note is null ? effects : effects + " — " + slider.Note;
    }
}

/// <summary>
/// Sélecteur à crans (n° 961, planche ART v106) : cinq cases égales de 10 px espacées de 2 px ; le cran choisi est plein
/// (chartreuse), les autres au contour #8A949C ; le neutre porte un petit trait vertical. Les cinq crans sont ouverts
/// (ART v107 ; n° 971 : ouverts dès le niveau 1).
/// </summary>
public sealed class NotchSelector : Control
{
    public int Min { get; set; } = -2;
    public int Max { get; set; } = 2;
    public int Value { get; set; }
    /// <summary>Axe à deux pôles (neutre au centre) plutôt que liste à sens unique.</summary>
    public bool Axis { get; set; } = true;
    public event Action<int>? ValueChanged;
    private const double Gap = 2;

    public NotchSelector()
    {
        Height = 12;
        MinWidth = 200;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    private int Count => Max - Min + 1;
    private double CellWidth => (Bounds.Width - Gap * (Count - 1)) / Count;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        int n = Min + Math.Clamp((int)(e.GetPosition(this).X / (CellWidth + Gap)), 0, Count - 1);
        if (n == Value) return;
        Value = n;
        InvalidateVisual();
        ValueChanged?.Invoke(n);
    }

    public override void Render(DrawingContext context)
    {
        var outline = new Pen(Palette.Brush(Color.Parse("#8A949C")), 1);
        for (int i = 0; i < Count; i++)
        {
            int n = Min + i;
            var r = new Rect(i * (CellWidth + Gap), 1, CellWidth, 10);
            if (n == Value) { context.DrawRectangle(Palette.Brush(Palette.Chartreuse), null, r); continue; }
            context.DrawRectangle(Palette.Brush(Palette.FauxNoir), outline, r);
            if (Axis && n == 0) context.DrawLine(outline, new Point(r.Center.X, r.Top + 2), new Point(r.Center.X, r.Bottom - 2));
        }
    }
}

/// <summary>
/// Réglage de taille et de dimension (n° 983, planches ART 25-26 v108) : le nombre dans une case unique 2 × 2 de taille
/// fixe (unité 12 : 24 × 24, contour 1,2, chiffre de 14 en gras), à droite un bouton 1 × 1 vert « + » et dessous un
/// rouge « − », signes blancs en gras ; « / max » en gris à droite. Conception : chartreuse, boutons actifs, estompés
/// (0,35) en butée. Plan figé : faux-blanc, boutons à 0,35 (<see cref="Draw"/>).
/// </summary>
public sealed class SizeStepper : Control
{
    private const double U = 12;
    private static readonly Color Plus = Color.Parse("#4C9A2A");
    private static readonly Color Minus = Color.Parse("#C8372D");
    private static readonly Typeface BoldFace = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
    private static readonly Typeface NormalFace = new(FontFamily.Default);
    private int _value = 1;

    public int Min { get; set; } = 1;
    public int Max { get; set; } = 4;
    public int Value { get => _value; set { _value = value; InvalidateVisual(); } }
    public event Action<int>? ValueChanged;

    public SizeStepper()
    {
        Height = 2 * U;
        Width = 3 * U + 60;
        HorizontalAlignment = HorizontalAlignment.Left;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p = e.GetPosition(this);
        if (p.X < 2 * U || p.X > 3 * U) return;
        int n = Math.Clamp(Value + (p.Y < U ? 1 : -1), Min, Max);
        if (n == Value) return;
        Value = n;
        ValueChanged?.Invoke(n);
    }

    public override void Render(DrawingContext context) => Draw(context, new Point(0, 0), Value, Min, Max, true);

    /// <summary>Valeur affichée : « +2 » pour une dimension signée (générateur, n° 982).</summary>
    public static string Show(int value, int min) => min < 0 && value > 0 ? $"+{value}" : value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Borne affichée à droite : « / max », ou « / ±max » pour une dimension signée.</summary>
    public static string Bound(int min, int max) => min < 0 ? $"/ ±{max}" : $"/ {max}";

    public static void Draw(DrawingContext c, Point at, int value, int min, int max, bool active)
    {
        var ink = active ? Palette.Chartreuse : Palette.FauxBlanc;
        var box = new Rect(at.X, at.Y, 2 * U, 2 * U);
        c.DrawRectangle(Palette.Brush(Palette.FauxNoir), new Pen(Palette.Brush(ink), 1.2), box.Deflate(0.6));
        Centered(c, Show(value, min), box, 14, ink);
        Button(c, new Rect(at.X + 2 * U, at.Y, U, U), Plus, "+", active && value < max);
        Button(c, new Rect(at.X + 2 * U, at.Y + U, U, U), Minus, "−", active && value > min);
        var bound = new FormattedText(Bound(min, max), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            NormalFace, 12, Palette.Brush(Color.Parse("#8A949C")));
        c.DrawText(bound, new Point(at.X + 3 * U + 8, at.Y + U - bound.Height / 2));
    }

    private static void Button(DrawingContext c, Rect r, Color color, string sign, bool enabled)
    {
        using (c.PushOpacity(enabled ? 1 : 0.35))
        {
            c.DrawRectangle(Palette.Brush(color), null, r.Deflate(0.5));
            Centered(c, sign, r, 11, Colors.White);
        }
    }

    private static void Centered(DrawingContext c, string text, Rect r, double size, Color color)
    {
        var t = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, BoldFace, size, Palette.Brush(color));
        c.DrawText(t, new Point(r.Center.X - t.Width / 2, r.Center.Y - t.Height / 2));
    }
}

/// <summary>
/// Plan d'ingénierie d'un MODÈLE de module (planche ART 25, v101 ; précision JB du 13/12 : l'état d'un module installé
/// relève d'un autre écran, le synoptique du vaisseau) : en-tête « plan · famille · module », grille des emplacements cotée, éventail d'arc (n° 847), tableau « par emplacement / total / champ » à droite,
/// pastilles de ressources (n° 888), équipage, bande de portée (n° 861), cartouche en bas à droite.
/// Valeur non chiffrée = « à fixer » ; champ de recherche manquant = « à créer » en rose (n° 790).
/// </summary>
public sealed class Blueprint : Control
{
    public ModuleSheet? Sheet { get; set; }
    /// <summary>Conception : l'en-tête affiche « BROUILLON » en chartreuse au lieu de l'état.</summary>
    public bool Draft { get; set; }
    private static readonly Typeface Bold = new(FontFamily.Default, FontStyle.Normal, FontWeight.Bold);
    private static readonly Typeface Normal = new(FontFamily.Default);
    private static readonly Color Dim = Color.FromArgb(160, 0xEC, 0xE9, 0xE0);
    private static readonly Color Grid = Color.Parse("#1A242D");
    private static readonly Color GridMajor = Color.Parse("#243341");
    private static readonly Color ChipOutline = Color.Parse("#8A949C");

    /// <summary>Ressources (planche ART, n° 724, 888).</summary>
    private static readonly Dictionary<string, (Color Color, string Label, string Art)> ResourceChips = new(StringComparer.Ordinal)
    {
        ["energy"] = (Color.Parse("#FFE14D"), "Énergie", "nrj"),
        ["condensat"] = (Color.Parse("#5A2F86"), "Condensat", "car"),
        ["munitions"] = (Color.Parse("#7E2419"), "Munitions", "mun"),
        ["ordonnance"] = (Color.Parse("#1F4A8F"), "Ordonnance", "ord"),
        ["rations"] = (Color.Parse("#1E6B3F"), "Vivres", "rat"),
        ["kits"] = (Color.Parse("#7A5230"), "Kits", "pie"),
        ["civil"] = (Color.Parse("#F39C34"), "Ressources civiles", "bie"),
    };

    /// <summary>Couleur de la nation du concepteur (Hollmark par défaut, comme la planche).</summary>
    public Color Nation { get; set; } = Palette.Nations[1];

    private static readonly Dictionary<string, string> GroupLabels = new(StringComparer.Ordinal)
    {
        ["energy"] = "ÉNERGIE ET MOBILITÉ", ["detection"] = "DÉTECTION ET PROTECTION", ["logistics"] = "LOGISTIQUE",
        ["weapons"] = "ARMES", ["management"] = "MANAGEMENT", ["crew"] = "ÉQUIPAGE ET PARASITES", ["maintenance"] = "MAINTENANCE",
        ["infantry"] = "DOTATION · INFANTERIE", ["cavalry"] = "DOTATION · CAVALERIE", ["armored"] = "DOTATION · BLINDÉS", ["artillery"] = "DOTATION · ARTILLERIE",
        ["mixed"] = "DOTATION · MIXTE", ["support"] = "DOTATION · SUPPORT",
    };

    public Blueprint()
    {
        Width = 984;
        Height = 640;
    }

    private static string Or(string? v) => string.IsNullOrWhiteSpace(v) ? "—" : v;

    private static string Num(double? v) => v is { } x
        ? (Math.Abs(x - Math.Round(x)) < 0.05 ? Math.Round(x).ToString("0", CultureInfo.InvariantCulture) : x.ToString("0.0", CultureInfo.InvariantCulture))
        : "à fixer";

    private static double Text(DrawingContext c, string s, double x, double y, double size = 13, bool bold = false, Color? color = null, bool right = false)
    {
        var t = new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, bold ? Bold : Normal, size, Palette.Brush(color ?? Palette.FauxBlanc));
        c.DrawText(t, new Point(right ? x - t.Width : x, y));
        return t.Width;
    }

    public override void Render(DrawingContext c)
    {
        c.DrawRectangle(Palette.Brush(Palette.FauxNoir), null, new Rect(Bounds.Size));
        if (Sheet is not { } s) return;
        var pen = new Pen(Palette.Brush(Palette.FauxBlanc), 1.5);
        var thin = new Pen(Palette.Brush(Dim), 1);
        for (double gx = 0; gx <= Width; gx += 16)
            c.DrawLine(new Pen(Palette.Brush(gx % 80 == 0 ? GridMajor : Grid), 1), new Point(gx, 0), new Point(gx, Height));
        for (double gy = 0; gy <= Height; gy += 16)
            c.DrawLine(new Pen(Palette.Brush(gy % 80 == 0 ? GridMajor : Grid), 1), new Point(0, gy), new Point(Width, gy));

        // En-tête.
        Text(c, $"{(Draft ? "CONCEPTION" : "PLAN")} · {GroupLabels.GetValueOrDefault(s.Family.Group, s.Family.Group.ToUpperInvariant())} · {s.Family.Label.ToUpperInvariant()}", 24, 20, 13, color: Dim);
        double nameW = Text(c, s.Design.Name.ToUpperInvariant(), 24, 38, 22, true);
        if (Draft)
        {
            var tag = new Rect(24 + nameW + 18, 41, 96, 24);
            c.DrawRectangle(null, new Pen(Palette.Brush(Palette.Chartreuse), 1.5), tag);
            Text(c, "BROUILLON", tag.Left + 12, tag.Top + 4, 12, true, Palette.Chartreuse);
        }
        else
        {
            var tag = new Rect(Width - 150, 41, 126, 24);
            c.DrawRectangle(null, pen, tag);
            Text(c, "HOMOLOGUÉ", tag.Left + 24, tag.Top + 4, 12, true);
        }

        // Grille des emplacements (une case par emplacement), cotée.
        int size = s.Design.Size;
        // Module dans une case unique de taille fixe (n° 997, planches ART 25-26 v109) : contour faux-blanc, croix d'axes en
        // pointillé, icône au centre à 40 % ; nombre d'emplacements dans une petite case au coin haut droit, « EMPL. » au-dessus.
        const double cell = 150;
        double gx0 = 84, gy0 = 120;
        var r = new Rect(gx0, gy0, cell, cell);
        c.DrawRectangle(null, new Pen(Palette.Brush(Palette.FauxBlanc), 1), r);
        var dash = new Pen(Palette.Brush(Dim), 1) { DashStyle = new DashStyle([3, 3], 0) };
        c.DrawLine(dash, new Point(r.Center.X, r.Top + 14), new Point(r.Center.X, r.Bottom - 14));
        c.DrawLine(dash, new Point(r.Left + 14, r.Center.Y), new Point(r.Right - 14, r.Center.Y));
        if (Pictos.FamilyIcon.TryGetValue(s.Family.Id, out var icon))
            Pictos.DrawModule(c, icon, r.Center, cell * 0.4, Nation, 1);
        double corner = Math.Max(14, cell * 0.28);
        var cornerBox = new Rect(r.Right - corner, r.Top, corner, corner);
        c.DrawRectangle(Palette.Brush(Palette.FauxNoir), new Pen(Palette.Brush(Palette.FauxBlanc), 1), cornerBox);
        var count = new FormattedText(size.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, corner * 0.55, Palette.Brush(Palette.FauxBlanc));
        c.DrawText(count, new Point(cornerBox.Center.X - count.Width / 2, cornerBox.Center.Y - count.Height / 2));
        var empl = new FormattedText("EMPL.", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Normal, 11, Palette.Brush(Dim));
        c.DrawText(empl, new Point(cornerBox.Center.X - empl.Width / 2, r.Top - empl.Height - 4));
        // Cotes des dimensions à droite de la case (calibre, affûts…).
        if (ModuleDesigner.DimensionsOf(s.Family) is { Count: > 0 } cotes)
        {
            double ax = r.Right + 18;
            c.DrawLine(thin, new Point(ax, r.Top), new Point(ax, r.Bottom));
            c.DrawLine(thin, new Point(ax - 5, r.Top), new Point(ax + 5, r.Top));
            c.DrawLine(thin, new Point(ax - 5, r.Bottom), new Point(ax + 5, r.Bottom));
            double ly = r.Center.Y - cotes.Count * 9;
            foreach (var d in cotes)
            {
                string shown = ModuleDesigner.OptionLabel(d, s.Design)?.ToUpperInvariant() ?? SizeStepper.Show(ModuleDesigner.Dimension(d, s.Design), d.Min);
                Text(c, $"{d.Label.ToUpperInvariant()} {shown}", ax + 10, ly, 12);
                ly += 18;
                // Protection (n° 1065) : cases du module et cases encaissées, sur la ligne suivante.
                if (d.Id == ModuleDesigner.Protection && s.ProtectionCells > 0)
                {
                    Text(c, $"{s.Cells} CASES · ENCAISSE {s.ProtectionCells}", ax + 10, ly, 12, color: Dim);
                    ly += 18;
                }
            }
        }
        double gridBottom = gy0 + cell;
        // Répartition en barre partagée de 7 de haut (n° 1007) : parts en faux-blanc à opacité décroissante, légende dessous.
        if (s.Family.Split is { Count: > 0 } split)
        {
            var vars = new Dictionary<string, double>(StringComparer.Ordinal) { ["size"] = size };
            foreach (var d in ModuleDesigner.DimensionsOf(s.Family)) vars[d.Id] = ModuleDesigner.Dimension(d, s.Design);
            var parts = split.Select(p => (p.Label, Slots: Math.Max(0, (int)Formula.Evaluate(p.Slots, vars)))).ToList();
            double[] opacity = [0.9, 0.55, 0.3];
            double bx = gx0, by = gridBottom + 10, total = Math.Max(1, parts.Sum(p => p.Slots));
            for (int i = 0; i < parts.Count; i++)
            {
                double w = cell * parts[i].Slots / total;
                if (w > 0) c.DrawRectangle(Palette.Brush(Color.FromArgb((byte)(255 * opacity[Math.Min(i, 2)]), 0xEC, 0xE9, 0xE0)), null, new Rect(bx, by, w, 7));
                bx += w;
            }
            Text(c, string.Join(" · ", parts.Select(p => $"{p.Label} {p.Slots}")), gx0, by + 10, 12, color: Dim);
            gridBottom += 34;
        }
        Text(c, $"{string.Join(", ", s.Family.Sectors).ToLowerInvariant()} · fiche {s.Family.Decisions}", gx0, gridBottom + 12, 12, color: Dim);
        // Mention grise des modules de logement (n° 1002, 1007), sous la ligne des secteurs.
        if (s.Family.NoComfort) { Text(c, "sans confort (n° 1002)", gx0, gridBottom + 30, 12, color: Dim); gridBottom += 18; }

        // Éventail d'arc (n° 847), proue en haut.
        var center = new Point(gx0 + 110, Math.Max(gridBottom + 150, 440));
        const double radius = 76;
        int arc = s.Family.Arc;
        if (arc <= 0 && !s.Family.Ground) Text(c, "sans arc (module interne)", gx0, gridBottom + 32, 13, color: Dim);
        else if (arc >= 360) c.DrawEllipse(Palette.Brush(Color.FromArgb(40, 0x2E, 0xC4, 0xB6)), new Pen(Palette.Brush(Color.Parse("#2EC4B6")), 1.5), center, radius, radius);
        else
        {
            double a0 = (-90 - arc / 2.0) * Math.PI / 180, a1 = (-90 + arc / 2.0) * Math.PI / 180;
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(center, true);
                g.LineTo(new Point(center.X + radius * Math.Cos(a0), center.Y + radius * Math.Sin(a0)));
                g.ArcTo(new Point(center.X + radius * Math.Cos(a1), center.Y + radius * Math.Sin(a1)), new Size(radius, radius), 0, arc > 180, SweepDirection.Clockwise);
                g.EndFigure(true);
            }
            c.DrawGeometry(Palette.Brush(Color.FromArgb(40, 0x2E, 0xC4, 0xB6)), new Pen(Palette.Brush(Color.Parse("#2EC4B6")), 1.5), geo);
        }
        if (arc > 0) c.DrawEllipse(Palette.Brush(Palette.FauxBlanc), null, center, 3, 3);
        if (arc > 0)
            Text(c, $"ARC {arc}° · " + string.Join(", ", s.Family.Sectors).ToLowerInvariant(), center.X - 90, center.Y + (arc >= 360 ? radius + 10 : 18), 12, color: Dim);

        // Taille et dimensions (n° 973), sous l'arc : réglage figé (n° 983), libellé au-dessus, trois par ligne.
        {
            var items = new List<(string Label, int Value, int Min, int Max)> { ("Taille (empl.)", size, 1, ModuleDesigner.MaxSize) };
            foreach (var d in ModuleDesigner.DimensionsOf(s.Family))
                items.Add((ModuleDesigner.OptionLabel(d, s.Design) is { } o ? $"{d.Label} : {o}" : d.Label, ModuleDesigner.Dimension(d, s.Design), d.Min, d.Max));
            double dx = gx0, dy = arc > 0 ? center.Y + (arc >= 360 ? radius + 10 : 18) + 36 : gridBottom + 64;
            Text(c, "DIMENSIONS", dx, dy, 11, color: Dim);
            dy += 18;
            for (int i = 0; i < items.Count; i++)
            {
                double x = dx + (i % 3) * 150, y = dy + (i / 3) * 50;
                Text(c, items[i].Label, x, y, 12, color: Dim);
                SizeStepper.Draw(c, new Point(x, y + 18), items[i].Value, items[i].Min, items[i].Max, false);
            }
        }

        // Tableau des propriétés, à droite.
        double tx = 522, ty = 92, right = Width - 24;
        double[] col = [tx, tx + 250, tx + 320, tx + 330];
        Text(c, "PROPRIÉTÉ", col[0], ty, 11, color: Dim);
        Text(c, "/ EMPL.", col[1], ty, 11, color: Dim, right: true);
        Text(c, "TOTAL", col[2], ty, 11, color: Dim, right: true);
        Text(c, "CHAMP", col[3], ty, 11, color: Dim);
        ty += 18;
        c.DrawLine(pen, new Point(tx, ty), new Point(right, ty));
        ty += 8;
        double rowH = s.Lines.Count > 19 ? 14 : s.Lines.Count > 15 ? 16 : s.Lines.Count > 11 ? 18 : 22; // fiches longues (rayon) : lignes resserrées
        foreach (var line in s.Lines)
        {
            var p = line.Property;
            double fs = rowH < 16 ? 12 : 13; // fiches très longues (dotations) : police réduite, sans filets
            Text(c, p.Label + (p.Unit is null ? "" : $" ({p.Unit})"), col[0], ty, fs);
            Text(c, p.Aggregate == Aggregate.Rate || line.PerSlot is null ? "—" : Num(line.PerSlot), col[1], ty, fs, color: Dim, right: true);
            Text(c, Num(line.Total), col[2], ty, fs, true, right: true);
            if (p.Field is { } field) Text(c, field, col[3], ty, fs, color: Dim);
            else Text(c, "à créer", col[3], ty, fs, color: Palette.Rose);
            ty += rowH;
            if (rowH >= 16) c.DrawLine(new Pen(Palette.Brush(GridMajor), 1), new Point(tx, ty - 3), new Point(right, ty - 3));
        }
        ty += 12;
        Text(c, s.Family.Ground ? "PERSONNEL" : "ÉQUIPAGE", tx, ty, 11, color: Dim);
        if (s.Family.CrewPending) Text(c, "à fixer", tx + 100, ty - 2, 13, true);
        else if (s.Family.Ground)
            Text(c, $"{s.Sailors} soldats · {s.Specialists} experts · {s.Line("officers")?.Total ?? 0:0} officiers", tx + 100, ty - 2, 13);
        else Text(c, $"{s.Sailors} marin{(s.Sailors > 1 ? "s" : "")} · {s.Specialists} spécialiste{(s.Specialists > 1 ? "s" : "")}", tx + 100, ty - 2, 13);
        ty += 26;

        // Pastilles de ressources : contour fin sur fond sombre, pictogramme noir ou blanc selon la clarté (n° 888).
        double cx = tx + 100;
        bool chips = false;
        void Chip(string key, string value)
        {
            var (color, label, art) = ResourceChips[key];
            var dot = new Point(cx + 9, ty + 9);
            if (!Pictos.DrawResource(c, art, dot, 9, ChipOutline))
            {
                c.DrawEllipse(Palette.Brush(color), new Pen(Palette.Brush(ChipOutline), 0.8), dot, 9, 9);
                Text(c, label[..1], dot.X - 4, dot.Y - 8, 11, true, Pictos.Luminance(color) > 0.35 ? Color.Parse("#0A0A0A") : Colors.White);
            }
            cx += 24 + Text(c, $"{label} {value}", cx + 24, ty + 1, 13) + 20;
            chips = true;
        }
        // Dotations terrestres : la consommation est déjà au tableau, en points par compagnie (n° 1164).
        if (!s.Family.Ground)
        {
            Text(c, "RESSOURCES", tx, ty + 2, 11, color: Dim);
            if (s.Family.Id == "generator" && s.Line("power")?.Total is { } produced) Chip("energy", $"+{Num(produced)}/impulse");
            if (s.Line("energy")?.Total is { } energy) Chip("energy", $"−{Num(energy)}/impulse");
            if (s.Family.Id is "generator" or "hyperdrive") Chip("condensat", Num(s.Line("consumption")?.Total));
            if (s.Storage is { } st) Chip(st.Resource, Num(st.Capacity));
            if (s.Storage is { Capacity: null }) Text(c, "capacité à fixer", cx, ty + 1, 13, color: Palette.Rose);
            if (!chips) Text(c, "aucune", cx, ty, 13, color: Dim);
            ty += 30;
        }

        // Bande verte, jaune, rouge (n° 861) : puissance @ distance.
        if (s.Band is { } b)
        {
            Text(c, "PORTÉE CIBLE", tx, ty, 11, color: Dim);
            double bw = 120, bx = tx + 100;
            (Color, string)[] parts =
            [
                (Color.Parse("#3FA34D"), $"{Num(b.ShortPower)} @ {Num(b.Short)}"),
                (Color.Parse("#E8C22A"), $"{Num(b.NominalPower)} @ {Num(b.Nominal)}"),
                (Color.Parse("#D6402B"), $"{Num(b.LongPower)} @ {Num(b.Long)}"),
            ];
            for (int i = 0; i < parts.Length; i++)
            {
                c.DrawRectangle(Palette.Brush(parts[i].Item1), null, new Rect(bx + i * bw, ty + 2, bw - 6, 10));
                Text(c, parts[i].Item2, bx + i * bw, ty + 16, 13, true);
            }
            Text(c, "puissance @ distance en cases (n° 835)", bx, ty + 36, 12, color: Dim);
            ty += 60;
        }
        if (s.Storage is { } store)
        {
            Text(c, "CONTENU", tx, ty, 11, color: Dim);
            Text(c, $"masse pleine {Num(store.FullMass)}", tx + 100, ty - 2, 13);
            ty += 26;
        }
        // Alertes : sous le tableau, ou en bas à gauche quand la fiche est trop longue pour laisser place au cartouche.
        double ix = tx, iy = ty;
        if (ty + 20 * s.Issues.Count > Height - 180) (ix, iy) = (gx0, Height - 24 - 20 * s.Issues.Count);
        foreach (var issue in s.Issues) { Text(c, "▲ " + issue, ix, iy, 13, color: Palette.Rose); iy += 20; }

        // Cartouche, en bas à droite.
        var box = new Rect(tx, Height - 172, right - tx, 154);
        c.DrawRectangle(Palette.Brush(Palette.FauxNoir), pen, box);
        (string, string)[] rowsText =
        [
            ("MODÈLE", s.Design.Name), ("FAMILLE", $"{s.Family.Label} · {GroupLabels.GetValueOrDefault(s.Family.Group, "").ToLowerInvariant()}"),
            ("RESPONSABLE", string.IsNullOrWhiteSpace(s.Design.Designer) ? "—" : s.Design.Designer + "  >"), ("LIEU", Or(s.Design.Place)),
            ("DATE", string.IsNullOrWhiteSpace(s.Design.Date) ? "—" : "homologué le " + s.Design.Date),
            ("TECHNOLOGIE", $"niveau {s.Design.Level}"), ("FICHE", s.Family.Decisions),
        ];
        double rh = box.Height / rowsText.Length;
        for (int i = 0; i < rowsText.Length; i++)
        {
            double y = box.Top + i * rh;
            if (i > 0) c.DrawLine(new Pen(Palette.Brush(GridMajor), 1), new Point(box.Left, y), new Point(box.Right, y));
            Text(c, rowsText[i].Item1, box.Left + 8, y + 5, 10, color: Dim);
            Text(c, rowsText[i].Item2, box.Left + 130, y + 3, 13);
        }
        c.DrawLine(new Pen(Palette.Brush(GridMajor), 1), new Point(box.Left + 122, box.Top), new Point(box.Left + 122, box.Bottom));
    }
}
