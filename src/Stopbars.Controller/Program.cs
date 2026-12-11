using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Stopbars.Aurora;
using Stopbars.Controller.Core;
using Stopbars.Protocol;
using Stopbars.UI;

// Settings: stopbars.json next to the program (server address, controller token, Aurora port). No command line needed.
var settings = AppSettings.Load();
var core = new ControllerCore(new AuroraClient("127.0.0.1", settings.AuroraPort), new Uri(settings.Server), settings.Token);
core.HasData = icao => File.Exists(AirportSync.FilePath(settings.ResolveDataDir(), icao));
// A map that exists locally is used as is; otherwise it is downloaded from the server, and only if the server does not have it either, the server builds it (allowed while this callsign is online on IVAO).
core.Provision = (icao, callsign, ct, busy) => AirportSync.EnsureAsync(icao, settings.ResolveDataDir(), new Uri(settings.Server), callsign, ct, busy, settings.Token);

AppBuilder.Configure(() => new StopbarsApp(core, settings.ResolveDataDir(), new Uri(settings.Server))).UsePlatformDetect()
    .StartWithClassicDesktopLifetime(args);

sealed class StopbarsApp(ControllerCore core, string dataDir, Uri serverUri) : Application
{
    sealed record Tile(string Id, string Runway, Border Box, Border Strip, TextBlock Sub);

    public override void Initialize() => Ui.Apply(this);

    public override void OnFrameworkInitializationCompleted()
    {
        string? current = null;                                   // airport shown right now; the UI follows the Aurora callsign
        string lastLogged = "";
        var revision = -1;                                        // last ControllerCore.DataRevision shown (a new map was downloaded or built)
        var map = new AirportMap([], [], []);
        MapView? mapView = null;

        // ---- app bar with status pills
        var aurora = new Ui.Pill(); var server = new Ui.Pill(); var login = new Ui.Pill();
        var bar = Ui.AppBar("RedBars", out var subtitle, new StackPanel { Orientation = Orientation.Horizontal, Children = { aurora, server, login } });

        // ---- hint banner
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Ui.Text };
        var hintBox = new Border { Background = Ui.B("#2B1D07"), BorderBrush = Ui.B("#6B4A12"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 10), Margin = new Thickness(20, 16, 20, 0), Child = hint, IsVisible = false };

        // ---- stats + toolbar
        var total = new Ui.Stat("Stopbars"); var onStat = new Ui.Stat("On", Ui.Red); var relStat = new Ui.Stat("Released", Ui.Green);
        var viewMap = new RadioButton { Content = "Map", GroupName = "view", IsChecked = true };
        var viewList = new RadioButton { Content = "List", GroupName = "view" };
        var search = new TextBox { PlaceholderText = "Filter, e.g. M24 or L1", Width = 220, VerticalAlignment = VerticalAlignment.Center };
        var onlyReleased = new CheckBox { Content = "Only released", VerticalAlignment = VerticalAlignment.Center };
        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Children = { search, onlyReleased, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { viewMap, viewList } } },
        };
        DockPanel.SetDock(right, Avalonia.Controls.Dock.Right);
        var toolbar = new DockPanel
        {
            Margin = new Thickness(20, 16, 20, 12), LastChildFill = false,
            Children = { right, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { total, onStat, relStat } } },
        };

        var legend = new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 20, 10), Spacing = 18,
            Children = { Legend(Ui.Red, "Red = stop bar on"), Legend(Ui.Green, "Green = released, relights automatically"),
                         Ui.Label("Click a tile or map marker to release or relight it · wheel = zoom · drag = move", 12, color: Ui.Muted) },
        };
        var groups = new StackPanel { Spacing = 14 };
        var scroll = new ScrollViewer { Content = groups, Margin = new Thickness(14) };
        var bodyGrid = new Grid();
        bodyGrid.Children.Add(scroll);
        // empty state: say why there is nothing to show instead of leaving a blank panel
        var empty = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, Foreground = Ui.Muted, FontSize = 14, MaxWidth = 520,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
        };
        bodyGrid.Children.Add(empty);
        var body = new Border { Margin = new Thickness(20, 0, 20, 20), Background = Ui.Surface, BorderBrush = Ui.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = bodyGrid };

        var tiles = new Dictionary<string, Tile>();
        var groupHeaders = new Dictionary<string, (TextBlock Title, WrapPanel Wrap, StackPanel Box)>();

        void ShowView()
        {
            var m = mapView is not null && viewMap.IsChecked == true;
            if (mapView is not null) mapView.IsVisible = m;
            scroll.IsVisible = !m;
            search.IsEnabled = onlyReleased.IsEnabled = !m;
        }

        // the airport changed (new callsign): load its data and rebuild
        void LoadAirport(string? icao)
        {
            current = icao;
            tiles.Clear(); groupHeaders.Clear(); groups.Children.Clear();
            if (mapView is not null) bodyGrid.Children.Remove(mapView);
            map = icao is null ? new AirportMap([], [], []) : AirportLayout.Load(icao, dataDir);
            mapView = map.HasLayout ? new MapView(core, map) : null;
            if (mapView is not null) bodyGrid.Children.Add(mapView);
            viewMap.IsVisible = mapView is not null;
            if (mapView is null) viewList.IsChecked = true; else viewMap.IsChecked = true;
            ShowView();
        }

        void BuildTiles()
        {
            var runways = map.Bars.ToDictionary(b => b.Id, b => b.Runway);
            foreach (var id in core.Stopbars.Keys.Where(id => !tiles.ContainsKey(id)).OrderBy(id => id, StringComparer.OrdinalIgnoreCase))
            {
                var runway = runways.GetValueOrDefault(id, "Other");
                if (!groupHeaders.TryGetValue(runway, out var g))
                {
                    var gt = new TextBlock { FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Ui.Muted, LetterSpacing = 0.8, Margin = new Thickness(0, 0, 0, 8) };
                    var wrap = new WrapPanel();
                    var box = new StackPanel { Children = { gt, wrap } };
                    g = groupHeaders[runway] = (gt, wrap, box);
                    groups.Children.Add(box);
                }
                var name = new TextBlock { Text = id, FontWeight = FontWeight.SemiBold, FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 84 };
                var sub = new TextBlock { FontSize = 11, Foreground = Ui.Muted };
                var strip = new Border { Width = 4 };
                var inner = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
                var text = new StackPanel { Margin = new Thickness(10, 7), VerticalAlignment = VerticalAlignment.Center, Children = { name, sub } };
                Grid.SetColumn(text, 1);
                inner.Children.Add(strip); inner.Children.Add(text);
                var boxTile = new Border
                {
                    Width = 112, Height = 52, Margin = new Thickness(0, 0, 8, 8), CornerRadius = new CornerRadius(8), Cursor = new Cursor(StandardCursorType.Hand),
                    Background = Ui.Raised, BorderBrush = Ui.Border, BorderThickness = new Thickness(1), ClipToBounds = true, Child = inner,
                };
                ToolTip.SetTip(boxTile, id);
                var captured = id;
                async Task Toggle()
                {
                    if (!core.CanSwitch) return;
                    var on = core.Stopbars.GetValueOrDefault(captured) == StopbarState.On;
                    await core.SetStopbarAsync(captured, on ? StopbarState.Off : StopbarState.On);
                }
                boxTile.PointerReleased += async (_, _) => await Toggle();
                // keyboard and screen reader access: focusable, Enter/Space switches, visible focus ring
                boxTile.Focusable = true;
                boxTile.KeyDown += async (_, e) => { if (e.Key is Key.Enter or Key.Space) { e.Handled = true; await Toggle(); } };
                boxTile.GotFocus += (_, _) => boxTile.BorderBrush = Ui.Accent;
                boxTile.LostFocus += (_, _) => boxTile.BorderBrush = Ui.Border;
                AutomationProperties.SetControlTypeOverride(boxTile, Avalonia.Automation.Peers.AutomationControlType.Button);
                tiles[id] = new Tile(id, runway, boxTile, strip, sub);
                g.Wrap.Children.Add(boxTile);
            }
        }

        void Refresh()
        {
            if ((core.Airport != current || core.DataRevision != revision) && core.Eligible) { revision = core.DataRevision; LoadAirport(core.Airport); }
            aurora.Set(core.AuroraConnected ? "Aurora" : "Aurora offline", core.AuroraConnected);
            server.Set(core.ServerConnected ? "Server" : "Server offline", core.ServerConnected);
            login.Set(core.LoggedIn ? "Logged in" : "Not logged in", core.LoggedIn, warn: true);
            subtitle.Text = $"Controller · {(core.Callsign is { } c ? c : "no callsign from Aurora")}";
            var state = $"aurora={core.AuroraConnected} server={core.ServerConnected} login={core.LoggedIn} callsign={core.Callsign} airport={core.Airport} busy={core.Busy} error={core.LastError}";
            if (state != lastLogged) { lastLogged = state; FileLog.Write("RedBars-Controller", state); }   // log file for bug reports
            hintBox.IsVisible = !core.CanSwitch || core.LastError is not null || core.Busy is not null || core.Notice is not null;
            hint.Text = core.Busy is { } busy ? busy : core.CanSwitch && core.LastError is null && core.Notice is { } note ? note : !core.CanSwitch
                ? (core.AuroraConnected
                    ? "Switching is disabled: connect in Aurora as <ICAO>_TWR or <ICAO>_GND (for example EDDF_TWR) and make sure that airport is among your controlled airports. <ICAO>_APP or <prefix>_CTR works only while no more local ATC of that airport is online on IVAO."
                    : "Aurora is not reachable. In Aurora open PVD > Settings (F7) > Other and set \"3rd Party Software Access\" to YES.")
                  + (core.LastError is { } e ? $"\nLast error: {e}" : "")
                : $"Last error: {core.LastError}";

            BuildTiles();
            var bars = core.Stopbars; var filter = search.Text?.Trim() ?? "";
            int released = 0;
            foreach (var (id, t) in tiles)
            {
                var on = bars.GetValueOrDefault(id) == StopbarState.On;
                if (!on) released++;
                var rel = core.ReleasedFor(id);
                t.Strip.Background = on ? Ui.Red : Ui.Green;
                t.Sub.Text = on ? "ON" : $"RELEASED {(rel is { } r ? $"{(int)r.TotalSeconds} s" : "")}".Trim();
                t.Sub.Foreground = on ? Ui.Red : Ui.Green;
                t.Box.Opacity = core.CanSwitch ? 1.0 : 0.5;
                AutomationProperties.SetName(t.Box, $"Stopbar {id}, {(on ? "on" : "released")}");
                t.Box.IsVisible = (filter.Length == 0 || id.Contains(filter, StringComparison.OrdinalIgnoreCase)) && (onlyReleased.IsChecked != true || !on);
            }
            foreach (var (runway, g) in groupHeaders)
            {
                var members = tiles.Values.Where(t => t.Runway == runway).ToList();
                g.Title.Text = runway == "Other" ? "OTHER" : $"RUNWAY {runway}  ·  {members.Count}";
                g.Box.IsVisible = members.Any(t => t.Box.IsVisible);
            }
            total.Set(tiles.Count); onStat.Set(tiles.Count - released); relStat.Set(released);
            empty.IsVisible = tiles.Count == 0 && mapView is null;
            empty.Text = core.Callsign is null ? "Waiting for Aurora. Log in to Aurora as a TWR, GND, APP or CTR position and RedBars picks up your callsign by itself."
                : !core.ServerConnected ? "Connecting to the RedBars server…"
                : core.LoggedIn ? $"{core.Airport} has no stopbars in RedBars' data (its AIP lists none, or none are mapped). Nothing to switch here."
                : "Waiting for the stopbar list of the airport…";
            mapView?.Redraw();
        }

        viewMap.IsCheckedChanged += (_, _) => ShowView();
        viewList.IsCheckedChanged += (_, _) => ShowView();
        search.TextChanged += (_, _) => Refresh();
        onlyReleased.IsCheckedChanged += (_, _) => Refresh();
        core.Changed += () => Dispatcher.UIThread.Post(Refresh);
        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };     // updates the "RELEASED n s" counters
        clock.Tick += (_, _) => { if (core.Stopbars.Values.Any(s => s == StopbarState.Off)) Refresh(); };
        clock.Start();

        var window = new Window
        {
            Title = "RedBars – Controller", Width = 1060, Height = 760, MinWidth = 960, MinHeight = 480, Background = Ui.Bg,
            Content = new DockPanel { Children = { Ui.Top(bar), Ui.Top(hintBox), Ui.Top(toolbar), Ui.Top(legend), body } },
        };
        Refresh();
        ShowView();
        var cts = new CancellationTokenSource();
        _ = Task.Run(async () => { core.Notice = await UpdateCheck.CheckAsync(serverUri, cts.Token); Dispatcher.UIThread.Post(Refresh); });
        window.Closed += (_, _) => cts.Cancel();
        _ = core.RunAsync(cts.Token);

        if (ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = window;
        base.OnFrameworkInitializationCompleted();
    }

    static Control Legend(IBrush color, string text) => new StackPanel
    {
        Orientation = Orientation.Horizontal, Spacing = 6,
        Children = { new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), Background = color, VerticalAlignment = VerticalAlignment.Center }, Ui.Label(text, 12, color: Ui.Muted) },
    };
}
