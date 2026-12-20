namespace SpaceOpera.Ui;

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SpaceOpera.Ai;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Journal;

/// <summary>
/// Fenêtre de rejeu : carte tactique à gauche, fiche et journal à droite, curseur des impulses en bas.
/// La bataille est jouée d'avance par les IA ; l'IHM ne fait que relire les états et le journal.
/// Hors mode MJ (n° 852), la fenêtre ne montre que la vue du camp du joueur et le journal que ce camp connaît
/// (<see cref="Disclosure"/>) ; en mode MJ, la vérité, les deux camps, tout le journal et la chronique de l'IA.
/// </summary>
public sealed class MainWindow : Window
{
    private readonly BattleReplay _replay;
    private readonly bool _gameMaster;
    private readonly SideId _player;
    private readonly Disclosure _disclosure;
    /// <summary>Point de vue de chaque entrée du sélecteur ; null = vérité.</summary>
    private readonly SideId?[] _viewpoints;
    private readonly TacticalMap _map = new();
    private readonly SectorDiagram _diagram = new();
    private readonly FormationMiniMap _miniMap = new();
    private readonly TextBlock _sheet = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ListBox _journal = new();
    private readonly Slider _slider = new() { Minimum = 0, IsSnapToTickEnabled = true, TickFrequency = 1, SmallChange = 1, LargeChange = 5 };
    private readonly TextBlock _impulseLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
    private readonly ComboBox _view = new() { MinWidth = 180 };
    private readonly Button _play = new() { Content = "▶ Lecture" };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private ShipId? _selected;

    public MainWindow(BattleReplay replay, bool gameMaster = false, SideId? player = null)
    {
        _replay = replay;
        _gameMaster = gameMaster;
        _player = player ?? new SideId(0);
        _disclosure = Disclosure.Of(replay.Snapshots);
        Title = gameMaster ? "Torpeur — rejeu de bataille — mode MJ" : "Torpeur — rejeu de bataille";
        Width = 1280;
        Height = 800;
        ApplyDisplayOptions();
        DisplayOptions.Changed += () => { ApplyDisplayOptions(); Refresh(); };

        _map.Extent = ComputeBounds(replay);
        _map.ShipClicked += id => { _selected = id; Refresh(); };
        _slider.Maximum = replay.Snapshots.Count - 1;
        _slider.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Primitives.RangeBase.ValueProperty) Refresh(); };
        _viewpoints = gameMaster ? [null, new SideId(0), new SideId(1)] : [_player];
        _view.ItemsSource = _viewpoints.Select(v => v is { } s ? $"Vue du camp {s.Value} ({SideName(s)})" : "Vérité").ToArray();
        _view.SelectedIndex = 0;
        _view.SelectionChanged += (_, _) => Refresh();
        _timer.Tick += (_, _) =>
        {
            if (_slider.Value >= _slider.Maximum) { TogglePlay(); return; }
            _slider.Value += 1;
        };
        _play.Click += (_, _) => TogglePlay();
        var back = new Button { Content = "◀" };
        back.Click += (_, _) => _slider.Value = Math.Max(0, _slider.Value - 1);
        var forward = new Button { Content = "▶" };
        forward.Click += (_, _) => _slider.Value = Math.Min(_slider.Maximum, _slider.Value + 1);

        var bar = new DockPanel { Margin = new Thickness(8), LastChildFill = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        buttons.Children.AddRange([back, _play, forward, _view, _impulseLabel]);
        DockPanel.SetDock(buttons, Dock.Left);
        bar.Children.Add(buttons);
        var options = DisplayOptions.Bar();
        options.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(options, Dock.Right);
        bar.Children.Add(options);
        bar.Children.Add(_slider);

        var sheetPanel = new StackPanel { Spacing = 8, Margin = new Thickness(8) };
        sheetPanel.Children.Add(_diagram);
        sheetPanel.Children.Add(_miniMap);
        sheetPanel.Children.Add(_sheet);
        var tabItems = new List<TabItem>
        {
            new() { Header = "Fiche", Content = new ScrollViewer { Content = sheetPanel } },
            new() { Header = "Journal de l'impulse", Content = _journal },
        };
        if (gameMaster) tabItems.Add(new TabItem { Header = "Chronique IA", Content = Chronicle() });
        var tabs = new TabControl { ItemsSource = tabItems };

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,420"),
            RowDefinitions = new RowDefinitions("*,Auto"),
        };
        Grid.SetColumn(_map, 0);
        Grid.SetColumn(tabs, 1);
        Grid.SetRow(bar, 1);
        Grid.SetColumnSpan(bar, 2);
        grid.Children.AddRange([_map, tabs, bar]);
        Content = grid;
        Refresh();
    }

    /// <summary>
    /// Options d'affichage (n° 1424) : fond clair ou sombre ; en lecture confortable, la fiche et le journal passent sans
    /// empattement, en corps relevé, interligne 1,5.
    /// </summary>
    private void ApplyDisplayOptions()
    {
        Background = Palette.Brush(Palette.Background);
        _sheet.FontFamily = DisplayOptions.TextFont;
        _sheet.FontSize = DisplayOptions.TextSize(12);
        _sheet.LineHeight = DisplayOptions.Comfortable ? 1.5 * _sheet.FontSize : double.NaN;
        _journal.FontFamily = DisplayOptions.TextFont;
        _journal.FontSize = DisplayOptions.TextSize(11);
    }

    public int Impulse
    {
        get => (int)_slider.Value;
        set => _slider.Value = Math.Clamp(value, 0, (int)_slider.Maximum);
    }

    public void Select(ShipId? ship)
    {
        _selected = ship;
        Refresh();
    }

    /// <summary>Entrée du sélecteur de vue ; hors mode MJ, seule la vue du joueur existe.</summary>
    public void SetView(int index) => _view.SelectedIndex = Math.Clamp(index, 0, _viewpoints.Length - 1);

    private void TogglePlay()
    {
        if (_timer.IsEnabled) { _timer.Stop(); _play.Content = "▶ Lecture"; }
        else { _timer.Start(); _play.Content = "⏸ Pause"; }
    }

    private void Refresh()
    {
        int impulse = Impulse;
        var state = _replay.Snapshots[impulse];
        var events = _replay.Journal.Events.Where(e => e.Impulse == impulse).ToList();
        SideId? viewpoint = _viewpoints[Math.Max(0, _view.SelectedIndex)];
        _map.State = state;
        _map.ImpulseEvents = events;
        _map.Viewpoint = viewpoint;
        _map.Selected = _selected;
        _map.InvalidateVisual();

        string end = impulse == _replay.Snapshots.Count - 1 ? $" — fin : {_replay.Outcome.Reason}" : "";
        _impulseLabel.Text = $"Impulse {impulse} / {_replay.Snapshots.Count - 1}{end}";
        // Journal : vérité complète en mode MJ, sinon ce que le camp regardé connaît (n° 852).
        var shown = viewpoint is { } side ? _disclosure.Visible(events, side, gameMaster: false) : events;
        _journal.ItemsSource = shown.Select(Format).ToList();

        var ship = _selected is { } id ? state.Ships.FirstOrDefault(s => s.Id == id) : null;
        if (ship is not null && viewpoint is { } v && ship.Side != v)
        {
            // Vaisseau ennemi : la fiche ne montre que ce que la table de contacts sait (n° 370).
            var contact = state.ContactsOf(v).Find(ship.Id.Value);
            _diagram.Ship = null;
            _diagram.Squadron = null;
            _miniMap.Show(null, null);
            _sheet.Text = contact is null ? "Aucun contact." : ShipSheetText.Of(contact, state.Impulse);
            SetHullTip(contact?.Hull);
        }
        else
        {
            _diagram.Ship = ship;
            _diagram.Squadron = ship is null ? null : state.SquadronOf(ship);
            _miniMap.Show(state, ship);
            _sheet.Text = ship is null ? "Cliquer sur un vaisseau pour ouvrir sa fiche." : ShipSheetText.Of(ship, state.SquadronOf(ship));
            SetHullTip(ship?.Design.Hull);
        }
        _diagram.InvalidateVisual();
        _miniMap.InvalidateVisual();
    }

    /// <summary>Chronique des intentions de l'IA (n° 735), invisible au joueur hors mode MJ (n° 739, 852).</summary>
    private ListBox Chronicle() => new()
    {
        FontFamily = DisplayOptions.TextFont, FontSize = DisplayOptions.TextSize(11),
        ItemsSource = Ai.Chronicle.Tell(_replay.Journal, [], _replay.Outcome).ToList(),
    };

    /// <summary>Infobulle de la fiche : la définition en jeu de la catégorie de coque (n° 882), si le glossaire l'a.</summary>
    private void SetHullTip(Core.Definitions.HullCategory? hull)
    {
        var term = hull is { } h ? App.Glossary.GetValueOrDefault(Core.Definitions.Glossary.KeyOf(h)) : null;
        ToolTip.SetTip(_sheet, term is null ? null : $"{term.Term} : {term.Definition}");
    }

    private static string SideName(SideId side) => side.Value switch { 0 => "Sévérane", 1 => "Hollmark", _ => $"camp {side.Value}" };

    private static string Format(BattleEvent e)
    {
        string values = string.Join(" ", e.Values.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)));
        string target = e.Target >= 0 ? $" → {e.Target}" : "";
        string cause = e.Cause is { } c ? $" (cause {c.Value})" : "";
        return $"#{e.Id.Value} {e.Phase,-9} {e.Type,-16} {e.Source}{target} {values}{cause}";
    }

    private static (Core.Geometry.Vec2 Min, Core.Geometry.Vec2 Max) ComputeBounds(BattleReplay replay)
    {
        var points = replay.Snapshots.SelectMany(s => s.Ships.Where(x => x.Status != ShipStatus.Destroyed).Select(x => x.Position))
            .Concat(replay.Snapshots[0].ExitPoints).ToList();
        if (replay.Snapshots[0].Emergence is { } z) points.Add(z.Center);
        double minX = points.Min(p => p.X) - 30, maxX = points.Max(p => p.X) + 30;
        double minY = points.Min(p => p.Y) - 30, maxY = points.Max(p => p.Y) + 30;
        return (new Core.Geometry.Vec2(minX, minY), new Core.Geometry.Vec2(maxX, maxY));
    }
}
