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
        var dimensionIds = (_family.Dimensions ?? []).Select(d => d.Id).ToHashSet(StringComparer.Ordinal);
        var sliders = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var dimensions = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var (k, v) in settings) (dimensionIds.Contains(k) ? dimensions : sliders)[k] = v;
        _design = _design with { Sliders = sliders, Dimensions = dimensions, TargetRange = targetRange ?? _design.TargetRange };
        _design = _design with { Size = size > 0 ? size : Math.Max(1, ModuleDesigner.MinSizeOf(_family, _design)) };
        Rebuild();
    }

    /// <summary>Date, lieu et responsable de la conception (JB, 13/12).</summary>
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
        var size = new NumericUpDown { Minimum = 1, Maximum = ModuleDesigner.MaxSize, Increment = 1, Value = _design.Size, FormatString = "0" };
        size.ValueChanged += (_, e) => Update(_design with { Size = (int)(e.NewValue ?? 1) });
        _controls.Children.Add(size);

        // Dimensions (n° 973) : pas à pas en cases pleines sur cases vides, même dessin que le plan (planche ART 25) ;
        // la taille suit la taille minimale qu'elles imposent.
        foreach (var dim in _family.Dimensions ?? [])
        {
            var caption = Caption("");
            var step = new DimensionSteps { Min = dim.Min, Max = dim.Max, Value = ModuleDesigner.Dimension(dim, _design) };
            void Label(int v) => caption.Text = $"{dim.Label} {DimensionSteps.Label(v, dim.Min, dim.Max)}"
                + (dim.Minus is { } m && dim.Plus is { } pl ? $"  ({m} ↔ {pl})" : "");
            Label(step.Value);
            step.ValueChanged += v =>
            {
                Label(v);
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
        if (slider.Id == ModuleDesigner.Automation)
            return x == 0 ? "équipage de la fiche" : x > 0 ? $"équipage −{x} %, part de spécialistes {50 + x / 2} %" : $"équipage +{-x} %, en marins";
        if (slider.Id == ModuleDesigner.Safety) return $"capacité −{x} % · survie à un coup au but {2 * x} % au plus (n° 874)";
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
/// Dimension réglée pas à pas (n° 973) : une case par pas jusqu'au maximum, pleines jusqu'à la valeur (planche ART 25).
/// En conception la valeur est en chartreuse ; sur le plan, figée, en faux-blanc (<see cref="Draw"/>).
/// </summary>
public sealed class DimensionSteps : Control
{
    public int Min { get; set; } = 1;
    public int Max { get; set; } = 4;
    public int Value { get; set; } = 1;
    public event Action<int>? ValueChanged;
    private const double Gap = 2;

    public DimensionSteps()
    {
        Height = 12;
        MinWidth = 200;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        int count = Count(Min, Max);
        double cell = (Bounds.Width - Gap * (count - 1)) / count;
        int first = Min < 0 ? Min : 1;
        int n = Math.Clamp((int)(e.GetPosition(this).X / (cell + Gap)) + first, Min, Max);
        if (n == Value) return;
        Value = n;
        InvalidateVisual();
        ValueChanged?.Invoke(n);
    }

    public override void Render(DrawingContext context) =>
        Draw(context, new Rect(0, 1, Bounds.Width, 10), Value, Min, Max, Palette.Chartreuse);

    /// <summary>Nombre de cases : une par pas de 1 au maximum ; dimension signée (générateur) : une par pas de min à max.</summary>
    public static int Count(int min, int max) => min < 0 ? max - min + 1 : max;

    /// <summary>Libellé de la valeur : « 4 / 10 », ou « +2 » pour une dimension signée.</summary>
    public static string Label(int value, int min, int max) => min < 0 ? (value > 0 ? $"+{value}" : $"{value}") : $"{value} / {max}";

    public static void Draw(DrawingContext c, Rect area, int value, int min, int max, Color fill)
    {
        var outline = new Pen(Palette.Brush(Color.Parse("#8A949C")), 1);
        int count = Count(min, max);
        double cell = (area.Width - Gap * (count - 1)) / count;
        for (int i = 0; i < count; i++)
        {
            var r = new Rect(area.X + i * (cell + Gap), area.Y, cell, area.Height);
            // Signée : une seule case pleine, comme un cran, trait au neutre ; sinon cases pleines jusqu'à la valeur.
            bool full = min < 0 ? min + i == value : i < value;
            if (full) { c.DrawRectangle(Palette.Brush(fill), null, r); continue; }
            c.DrawRectangle(Palette.Brush(Palette.FauxNoir), outline, r);
            if (min < 0 && min + i == 0) c.DrawLine(outline, new Point(r.Center.X, r.Top + 2), new Point(r.Center.X, r.Bottom - 2));
        }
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
    };

    /// <summary>Couleur de l'empire du concepteur (Hollmark par défaut, comme la planche).</summary>
    public Color Empire { get; set; } = Palette.Empires[1];

    private static readonly Dictionary<string, string> GroupLabels = new(StringComparer.Ordinal)
    {
        ["energy"] = "ÉNERGIE ET MOBILITÉ", ["detection"] = "DÉTECTION ET PROTECTION", ["logistics"] = "LOGISTIQUE",
        ["weapons"] = "ARMES", ["management"] = "MANAGEMENT",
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
        double cell = size <= 2 ? 110 : size <= 4 ? 78 : 52;
        int perRow = Math.Min(size <= 4 ? 4 : 6, size);
        int rows = (size + perRow - 1) / perRow;
        double gx0 = 84, gy0 = 136;
        string head = $"{string.Join(", ", s.Family.Sectors).ToUpperInvariant()} · {size} EMPLACEMENT{(size > 1 ? "S" : "")}";
        var headText = new FormattedText(head, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Normal, 13, Palette.Brush(Palette.FauxBlanc));
        c.DrawText(headText, new Point(gx0 + Math.Max(0, (perRow * cell - headText.Width) / 2), 86));
        c.DrawLine(thin, new Point(gx0, 108), new Point(gx0 + perRow * cell, 108));
        c.DrawLine(thin, new Point(gx0, 100), new Point(gx0, 116));
        c.DrawLine(thin, new Point(gx0 + perRow * cell, 100), new Point(gx0 + perRow * cell, 116));
        for (int i = 0; i < size; i++)
        {
            var r = new Rect(gx0 + i % perRow * cell, gy0 + i / perRow * cell, cell, cell).Deflate(3);
            c.DrawRectangle(null, pen, r);
            var dash = new Pen(Palette.Brush(Dim), 1) { DashStyle = new DashStyle([3, 3], 0) };
            c.DrawLine(dash, new Point(r.Center.X, r.Top + 14), new Point(r.Center.X, r.Bottom - 14));
            c.DrawLine(dash, new Point(r.Left + 14, r.Center.Y), new Point(r.Right - 14, r.Center.Y));
            // Icône du module en filigrane, 40 % de la case (planche ART 25).
            if (Pictos.FamilyIcon.TryGetValue(s.Family.Id, out var icon))
                Pictos.DrawModule(c, icon, r.Center, r.Width * 0.4, Empire, 0.35);
        }
        double gridBottom = gy0 + rows * cell;
        Text(c, $"une case par emplacement · fiche {s.Family.Decisions}", gx0, gridBottom + 12, 12, color: Dim);

        // Éventail d'arc (n° 847), proue en haut.
        var center = new Point(gx0 + 110, Math.Max(gridBottom + 150, 440));
        const double radius = 76;
        int arc = s.Family.Arc;
        if (arc <= 0) Text(c, "sans arc (module interne)", gx0, gridBottom + 32, 13, color: Dim);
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

        // Dimensions (n° 973), sous l'arc : cases pleines sur cases vides (planche ART 25).
        if (s.Family.Dimensions is { Count: > 0 } dimensions)
        {
            double dx = gx0, dy = arc > 0 ? center.Y + (arc >= 360 ? radius + 10 : 18) + 40 : gridBottom + 64;
            Text(c, "DIMENSIONS", dx, dy, 11, color: Dim);
            dy += 18;
            foreach (var d in dimensions)
            {
                int v = ModuleDesigner.Dimension(d, s.Design);
                int count = DimensionSteps.Count(d.Min, d.Max);
                Text(c, d.Label, dx, dy - 2, 13);
                DimensionSteps.Draw(c, new Rect(dx + 160, dy + 2, 12 * count + 2 * (count - 1), 10), v, d.Min, d.Max, Palette.FauxBlanc);
                Text(c, DimensionSteps.Label(v, d.Min, d.Max), dx + 160 + 14 * count + 6, dy - 2, 13, true);
                dy += 20;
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
        double rowH = s.Lines.Count > 15 ? 16 : s.Lines.Count > 11 ? 18 : 22; // fiches longues (rayon) : lignes resserrées
        foreach (var line in s.Lines)
        {
            var p = line.Property;
            Text(c, p.Label + (p.Unit is null ? "" : $" ({p.Unit})"), col[0], ty, 13);
            Text(c, p.Aggregate == Aggregate.Rate || line.PerSlot is null ? "—" : Num(line.PerSlot), col[1], ty, 13, color: Dim, right: true);
            Text(c, Num(line.Total), col[2], ty, 13, true, right: true);
            if (p.Field is { } field) Text(c, field, col[3], ty, 13, color: Dim);
            else Text(c, "à créer", col[3], ty, 13, color: Palette.Rose);
            ty += rowH;
            c.DrawLine(new Pen(Palette.Brush(GridMajor), 1), new Point(tx, ty - 3), new Point(right, ty - 3));
        }
        ty += 12;
        Text(c, "ÉQUIPAGE", tx, ty, 11, color: Dim);
        Text(c, $"{s.Sailors} marin{(s.Sailors > 1 ? "s" : "")} · {s.Specialists} spécialiste{(s.Specialists > 1 ? "s" : "")}", tx + 100, ty - 2, 13);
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
        Text(c, "RESSOURCES", tx, ty + 2, 11, color: Dim);
        if (s.Family.Id == "generator" && s.Line("power")?.Total is { } produced) Chip("energy", $"+{Num(produced)}/round");
        if (s.Line("energy")?.Total is { } energy) Chip("energy", $"−{Num(energy)}/round");
        if (s.Family.Id is "generator" or "hyperdrive") Chip("condensat", Num(s.Line("consumption")?.Total));
        if (s.Storage is { } st) Chip(st.Resource, Num(st.Capacity));
        if (!chips) Text(c, "aucune", cx, ty, 13, color: Dim);
        ty += 30;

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
            Text(c, "SÉCURITÉ", tx, ty, 11, color: Dim);
            Text(c, $"survie à un coup au but {store.SurvivalPercent} % · masse pleine {Num(store.FullMass)}", tx + 100, ty - 2, 13);
            ty += 26;
        }
        foreach (var issue in s.Issues) { Text(c, "▲ " + issue, tx, ty, 13, color: Palette.Rose); ty += 20; }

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
