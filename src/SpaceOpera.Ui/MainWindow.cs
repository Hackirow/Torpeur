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
/// Fenêtre de rejeu : carte tactique à gauche, fiche et journal à droite, curseur des rounds en bas.
/// La bataille est jouée d'avance par les IA ; l'IHM ne fait que relire les états et le journal.
/// </summary>
public sealed class MainWindow : Window
{
    private readonly BattleReplay _replay;
    private readonly TacticalMap _map = new();
    private readonly SectorDiagram _diagram = new();
    private readonly TextBlock _sheet = new() { TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("monospace"), FontSize = 12 };
    private readonly ListBox _journal = new() { FontFamily = new FontFamily("monospace"), FontSize = 11 };
    private readonly Slider _slider = new() { Minimum = 0, IsSnapToTickEnabled = true, TickFrequency = 1, SmallChange = 1, LargeChange = 5 };
    private readonly TextBlock _roundLabel = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
    private readonly ComboBox _view = new() { MinWidth = 180 };
    private readonly Button _play = new() { Content = "▶ Lecture" };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private ShipId? _selected;

    public MainWindow(BattleReplay replay)
    {
        _replay = replay;
        Title = "Torpeur — rejeu de bataille";
        Width = 1280;
        Height = 800;
        Background = Palette.Brush(Palette.FauxNoir);

        _map.Extent = ComputeBounds(replay);
        _map.ShipClicked += id => { _selected = id; Refresh(); };
        _slider.Maximum = replay.Snapshots.Count - 1;
        _slider.PropertyChanged += (_, e) => { if (e.Property == Avalonia.Controls.Primitives.RangeBase.ValueProperty) Refresh(); };
        _view.ItemsSource = new[] { "Vérité", "Vue du camp 0 (Sévérane)", "Vue du camp 1 (Hollmark)" };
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
        buttons.Children.AddRange([back, _play, forward, _view, _roundLabel]);
        DockPanel.SetDock(buttons, Dock.Left);
        bar.Children.Add(buttons);
        bar.Children.Add(_slider);

        var sheetPanel = new StackPanel { Spacing = 8, Margin = new Thickness(8) };
        sheetPanel.Children.Add(_diagram);
        sheetPanel.Children.Add(_sheet);
        var tabs = new TabControl
        {
            ItemsSource = new[]
            {
                new TabItem { Header = "Fiche", Content = new ScrollViewer { Content = sheetPanel } },
                new TabItem { Header = "Journal du round", Content = _journal },
            },
        };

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

    public int Round
    {
        get => (int)_slider.Value;
        set => _slider.Value = Math.Clamp(value, 0, (int)_slider.Maximum);
    }

    public void Select(ShipId? ship)
    {
        _selected = ship;
        Refresh();
    }

    public void SetView(int index) => _view.SelectedIndex = index;

    private void TogglePlay()
    {
        if (_timer.IsEnabled) { _timer.Stop(); _play.Content = "▶ Lecture"; }
        else { _timer.Start(); _play.Content = "⏸ Pause"; }
    }

    private void Refresh()
    {
        int round = Round;
        var state = _replay.Snapshots[round];
        var events = _replay.Journal.Events.Where(e => e.Round == round).ToList();
        SideId? viewpoint = _view.SelectedIndex switch { 1 => new SideId(0), 2 => new SideId(1), _ => null };
        _map.State = state;
        _map.RoundEvents = events;
        _map.Viewpoint = viewpoint;
        _map.Selected = _selected;
        _map.InvalidateVisual();

        string end = round == _replay.Snapshots.Count - 1 ? $" — fin : {_replay.Outcome.Reason}" : "";
        _roundLabel.Text = $"Round {round} / {_replay.Snapshots.Count - 1}{end}";
        _journal.ItemsSource = events.Select(Format).ToList();

        var ship = _selected is { } id ? state.Ships.FirstOrDefault(s => s.Id == id) : null;
        if (ship is not null && viewpoint is { } v && ship.Side != v)
        {
            // Vaisseau ennemi : la fiche ne montre que ce que la table de contacts sait (n° 370).
            var contact = state.ContactsOf(v).Find(ship.Id.Value);
            _diagram.Ship = null;
            _diagram.Squadron = null;
            _sheet.Text = contact is null ? "Aucun contact." : ShipSheetText.Of(contact, state.Round);
        }
        else
        {
            _diagram.Ship = ship;
            _diagram.Squadron = ship is null ? null : state.SquadronOf(ship);
            _sheet.Text = ship is null ? "Cliquer sur un vaisseau pour ouvrir sa fiche." : ShipSheetText.Of(ship, state.SquadronOf(ship));
        }
        _diagram.InvalidateVisual();
    }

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
