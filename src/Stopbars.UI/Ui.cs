using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Stopbars.UI;

/// <summary>Shared look of all Stopbars programs: dark slate surfaces, one blue accent, red/green/amber for state.</summary>
public static class Ui
{
    public static IBrush B(string hex) => new SolidColorBrush(Color.Parse(hex));

    public static readonly IBrush Bg = B("#0D1117");
    public static readonly IBrush Surface = B("#151B23");
    public static readonly IBrush Raised = B("#1C2430");
    public static readonly IBrush Border = B("#2A3340");
    public static readonly IBrush Text = B("#E6EDF3");
    public static readonly IBrush Muted = B("#8B98A8");
    public static readonly IBrush Accent = B("#4C8DFF");
    public static readonly IBrush Red = B("#F04438");
    public static readonly IBrush Green = B("#12B76A");
    public static readonly IBrush Amber = B("#F79009");
    public static readonly FontFamily Sans = new("Segoe UI Variable Text, Segoe UI, Inter, Arial");
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, Courier New");

    /// <summary>Dark Fluent theme with the Stopbars font; call from Application.Initialize.</summary>
    public static void Apply(Application app)
    {
        app.RequestedThemeVariant = ThemeVariant.Dark;
        app.Styles.Add(new FluentTheme());
        app.Resources["SystemAccentColor"] = Color.Parse("#4C8DFF");
        app.Styles.Add(new Style(x => x.OfType<Window>()) { Setters = { new Setter(TemplatedControl.FontFamilyProperty, Sans), new Setter(TemplatedControl.ForegroundProperty, Text) } });
    }

    /// <summary>Rounded surface panel.</summary>
    public static Border Card(Control child, double pad = 16, IBrush? bg = null) => new()
    {
        Background = bg ?? Surface, BorderBrush = Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
        Padding = new Thickness(pad), Child = child,
    };

    public static TextBlock Label(string text, double size = 13, FontWeight? weight = null, IBrush? color = null) => new()
    {
        Text = text, FontSize = size, FontWeight = weight ?? FontWeight.Normal, Foreground = color ?? Text, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Small caps-style section label.</summary>
    public static TextBlock Caption(string text) => new() { Text = text.ToUpperInvariant(), FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Muted, LetterSpacing = 0.8 } ;

    /// <summary>Status pill: coloured dot + text. Update with <see cref="Set"/>.</summary>
    public sealed class Pill : Border
    {
        readonly Ellipse _dot = new() { Width = 8, Height = 8, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _text = new() { FontSize = 12, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center };
        public Pill()
        {
            Background = Raised; BorderBrush = Border; BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(99);
            Padding = new Thickness(10, 4); Margin = new Thickness(0, 0, 8, 0);
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { _dot, _text } };
        }
        public void Set(string text, bool ok, bool warn = false)
        {
            _text.Text = text;
            _dot.Fill = ok ? Green : warn ? Amber : Red;
            _text.Foreground = Text;
        }
    }

    /// <summary>Number with caption, for dashboards.</summary>
    public sealed class Stat : Border
    {
        readonly TextBlock _value = new() { FontSize = 26, FontWeight = FontWeight.SemiBold };
        public Stat(string caption, IBrush? color = null)
        {
            Background = Surface; BorderBrush = Border; BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(10);
            Padding = new Thickness(16, 12); MinWidth = 130;
            _value.Foreground = color ?? Text;
            Child = new StackPanel { Spacing = 2, Children = { Caption(caption), _value } };
        }
        public void Set(object value) => _value.Text = value.ToString();
    }

    /// <summary>Brand mark: a small stopbar (row of red lamps) in a rounded square.</summary>
    public static Control Logo(double size = 30)
    {
        var lamps = new StackPanel { Orientation = Orientation.Horizontal, Spacing = size / 14, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        for (var i = 0; i < 5; i++) lamps.Children.Add(new Ellipse { Width = size / 8, Height = size / 8, Fill = Red });
        return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 4), Background = B("#2A0F10"), BorderBrush = B("#5A1C1F"), BorderThickness = new Thickness(1), Child = lamps };
    }

    /// <summary>Top bar: logo, title, subtitle and a free area on the right.</summary>
    public static Border AppBar(string title, out TextBlock subtitle, Control? right = null)
    {
        subtitle = Label("", 12, color: Muted);
        var left = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { Logo(), new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Label(title, 16, FontWeight.SemiBold), subtitle } } } };
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        g.Children.Add(left);
        if (right is not null) { Grid.SetColumn(right, 1); g.Children.Add(right); }
        return new Border { Background = Surface, BorderBrush = Border, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(20, 12), Child = g };
    }

    public static Control Top(Control c) { DockPanel.SetDock(c, Dock.Top); return c; }
}
