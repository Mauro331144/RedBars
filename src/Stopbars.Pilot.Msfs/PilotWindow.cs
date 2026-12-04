using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Stopbars.Pilot.Core;
using Stopbars.UI;

namespace Stopbars.Pilot.Msfs;

/// <summary>Pilot window: connection state, what is shown around the aircraft, and the log.</summary>
sealed class PilotWindow : Window
{
    readonly ObservableCollection<string> _lines = [];

    public PilotWindow(PilotCore? core, string server, int airportCount)
    {
        Title = "RedBar – Pilot";
        Width = 780; Height = 640; MinWidth = 720; MinHeight = 420; Background = Ui.Bg;

        var sim = new Ui.Pill(); var srv = new Ui.Pill(); var ground = new Ui.Pill();
        var bar = Ui.AppBar("RedBar", out var sub, new StackPanel { Orientation = Orientation.Horizontal, Children = { sim, ground, srv } });
        sub.Text = $"Pilot · {airportCount} airports · {server}";

        var airport = Ui.Label("–", 28, FontWeight.SemiBold);
        var state = Ui.Label("", 13, color: Ui.Muted);
        var placement = Ui.Label("", 12, color: Ui.Muted);
        placement.TextWrapping = TextWrapping.Wrap;
        var near = new Ui.Stat("Near aircraft"); var lit = new Ui.Stat("Lit (red)", Ui.Red); var total = new Ui.Stat("At airport");
        var hero = Ui.Card(new StackPanel
        {
            Spacing = 14,
            Children =
            {
                Ui.Caption("Current airport"),
                airport, state, placement,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { near, lit, total } },
            },
        });

        var list = new ListBox
        {
            ItemsSource = _lines, Background = Brushes.Transparent, FontFamily = Ui.Mono, FontSize = 12, Padding = new Thickness(0),
            ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<string>((s, _) => new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap }),   // long lines wrap instead of being cut off
        };
        Avalonia.Automation.AutomationProperties.SetName(list, "Program log");
        var log = Ui.Card(new DockPanel { Children = { Ui.Top(new Border { Margin = new Thickness(0, 0, 0, 8), Child = Ui.Caption("Log") }), list } }, 12);

        Content = new DockPanel
        {
            Children =
            {
                Ui.Top(bar),
                new Grid { Margin = new Thickness(20), RowDefinitions = new RowDefinitions("Auto,16,*"), Children = { hero, Row(log, 2) } },
            },
        };

        void Refresh()
        {
            if (core is null)
            {
                sim.Set("Diagnostic mode", true); srv.Set("No server (diagnostic)", true, warn: true);
                ground.IsVisible = false;   // no ground state without the live core
                state.Text = "Diagnostic mode: the lamps of one airport toggle every 10 s without a server. Close the window to stop.";
                near.Set("–"); lit.Set("–"); total.Set("–");
                return;
            }
            sim.Set(core.SimConnected ? "Simulator connected" : "Waiting for the simulator", core.SimConnected, warn: true);
            ground.Set(core.OnGround ? "On the ground" : "Not on the ground", core.OnGround, warn: true);
            srv.Set(core.ServerConnected ? "Server connected" : "Server idle", core.ServerConnected, warn: true);
            airport.Text = core.Airport ?? "–";
            state.Text = core.Airport is null
                ? (core.SimConnected ? "Taxi or park at a covered airport (within 10 NM, on the ground). Stopbars appear automatically." : "Start MSFS. This program connects by itself.")
                : "Stopbars are shown live while you are here.";
            placement.Text = core.Placement;
            near.Set(core.Visible); lit.Set(core.Lit); total.Set(core.Total);
        }
        if (core is not null) core.Changed += () => Dispatcher.UIThread.Post(Refresh);
        Refresh();
        _list = list;
    }

    readonly ListBox _list = null!;
    static Control Row(Control c, int row) { Grid.SetRow(c, row); return c; }

    /// <summary>Thread-safe: adds a line to the log view (keeps the last 300).</summary>
    public void AddLog(string line) => Dispatcher.UIThread.Post(() =>
    {
        _lines.Add(line);
        while (_lines.Count > 300) _lines.RemoveAt(0);
        _list.ScrollIntoView(_lines.Count - 1);
    });
}
