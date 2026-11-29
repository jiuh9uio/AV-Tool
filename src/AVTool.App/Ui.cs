using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AVTool.Core;

namespace AVTool.App;

/// <summary>Bausteine der Oberflaeche: Stile, Meldungen, Fehlerbehandlung, Formularhelfer.</summary>
public static class Ui
{
    /// <summary>Im Selbsttest werden keine blockierenden Dialoge angezeigt.</summary>
    public static bool TestMode;
    public static string LastMessage = "";

    public static T Res<T>(string key) => (T)Application.Current.FindResource(key);
    public static Brush Brush(string key) => Res<Brush>(key);
    public static Style Style(string key) => Res<Style>(key);

    public static Brush StufeBrush(string stufe) => stufe switch
    {
        "ROT" => new SolidColorBrush(Color.FromRgb(0xC0, 0x39, 0x2B)),
        "ORANGE" => new SolidColorBrush(Color.FromRgb(0xD3, 0x78, 0x14)),
        "GELB" => new SolidColorBrush(Color.FromRgb(0xB0, 0x92, 0x00)),
        "GRAU" => new SolidColorBrush(Color.FromRgb(0x78, 0x84, 0x96)),
        _ => new SolidColorBrush(Color.FromRgb(0x27, 0x8C, 0x50)),
    };
    public static string StufeText(string s) => s switch { "ROT" => "Rot", "ORANGE" => "Orange", "GELB" => "Gelb", "GRAU" => "Grau", "GRUEN" => "Grün", _ => s };

    // ---------------------------------------------------------------- Meldungen
    public static void Info(string text) { LastMessage = text; if (!TestMode) new Dialogs.MessageDialog("Hinweis", text, false).ShowDialog(); }
    public static void Warn(string text) { LastMessage = text; if (!TestMode) new Dialogs.MessageDialog("Bitte beachten", text, false, true).ShowDialog(); }
    public static bool Ask(string text) { if (TestMode) return true; var d = new Dialogs.MessageDialog("Bestätigen", text, true); return d.ShowDialog() == true; }
    public static string Input(string titel, string frage, bool einzeilig = false, bool passwort = false)
    {
        if (TestMode) return "Automatisierter Selbsttest – dokumentierte Begründung";
        var d = new Dialogs.InputDialog(titel, frage, einzeilig, passwort);
        return d.ShowDialog() == true ? d.Value : "";
    }

    /// <summary>Fuehrt eine Bedienaktion aus; fachliche Fehler erscheinen als Hinweis, unerwartete werden protokolliert.</summary>
    public static void Guard(Action a)
    {
        try { a(); }
        catch (AppError e) { Warn(e.Message); }
        catch (Exception e)
        {
            try { Audit.LogEvent("FEHLER", "UI", "", e.ToString()); } catch { /* Protokoll nicht verfuegbar */ }
            if (TestMode) throw;
            Warn("Unerwarteter Fehler: " + e.Message);
        }
    }

    // ---------------------------------------------------------------- Bausteine
    public static Button Btn(string text, Action onClick, string? style = null, double minWidth = 0)
    {
        var b = new Button { Content = text };
        if (style != null) b.Style = Style(style);
        if (minWidth > 0) b.MinWidth = minWidth;
        b.Click += (_, _) => Guard(onClick);
        return b;
    }

    public static TextBlock Text(string text, string style = "Body") => new() { Text = text, Style = Style(style) };

    public static Border Card(UIElement child, string? titel = null, string style = "Card")
    {
        var b = new Border { Style = Style(style) };
        if (titel == null) { b.Child = child; return b; }
        var dp = new DockPanel();
        var t = Text(titel, "H2");
        DockPanel.SetDock(t, Dock.Top);
        dp.Children.Add(t);
        dp.Children.Add(child);
        b.Child = dp;
        return b;
    }

    /// <summary>Beschriftetes Feld (Beschriftung ueber dem Eingabeelement).</summary>
    public static StackPanel Field(string label, FrameworkElement control, double width = double.NaN)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 14, 14) };
        if (!double.IsNaN(width)) sp.Width = width;
        sp.Children.Add(Text(label, "FieldLabel"));
        sp.Children.Add(control);
        return sp;
    }

    public static Border Chip(string text, Brush bg, Brush? fg = null) => new()
    {
        Background = bg, CornerRadius = new CornerRadius(11), Padding = new Thickness(10, 3, 10, 3), HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Foreground = fg ?? Brushes.White }
    };

    public static ComboBox Combo(IEnumerable<string> items, bool editable = false)
    {
        var c = new ComboBox { IsEditable = editable };
        foreach (var i in items) c.Items.Add(i);
        return c;
    }

    public static void SetCombo(ComboBox c, string text)
    {
        if (c.IsEditable) { c.Text = text; return; }
        var i = c.Items.IndexOf(text);
        if (i < 0 && text.Length > 0) { c.Items.Add(text); i = c.Items.Count - 1; }
        c.SelectedIndex = i;
    }
    public static string ComboText(ComboBox c) => c.IsEditable ? (c.Text ?? "").Trim() : (c.SelectedItem as string ?? "");

    public static ScrollViewer Scroll(UIElement child) => new()
    {
        Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        PanningMode = PanningMode.VerticalOnly, Focusable = false
    };

    /// <summary>Listeneintrag mit Spalten (Text, Breite in Sternanteilen oder Pixeln, fett).</summary>
    public static ListBoxItem RowItem(object key, params (string Text, double Width, bool Bold)[] cols)
    {
        var g = new Grid();
        for (var i = 0; i < cols.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = cols[i].Width <= 0 ? new GridLength(Math.Max(1, -cols[i].Width), GridUnitType.Star) : new GridLength(cols[i].Width) });
            var t = new TextBlock { Text = cols[i].Text, FontSize = 15, FontWeight = cols[i].Bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            Grid.SetColumn(t, i);
            g.Children.Add(t);
        }
        return new ListBoxItem { Content = g, Tag = key };
    }
    public static object? SelKey(ListBox l) => (l.SelectedItem as ListBoxItem)?.Tag;

    private static readonly Dictionary<string, BitmapSource> BildCache = new();

    /// <summary>Laedt ein eingebettetes Bild einmalig, in passender Groesse dekodiert und eingefroren (schnelles Zeichnen).</summary>
    public static BitmapSource Bild(string name, int breite)
    {
        if (BildCache.TryGetValue(name, out var b)) return b;
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.UriSource = new Uri("pack://application:,,,/Assets/" + name);
        bi.DecodePixelWidth = breite;
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.EndInit();
        bi.Freeze();
        return BildCache[name] = bi;
    }

    public static BitmapSource Logo() => Bild("logo.png", 192);

    public static void Shot(FrameworkElement el, string path)
    {
        el.UpdateLayout();
        var w = (int)Math.Max(1, el.ActualWidth); var h = (int)Math.Max(1, el.ActualHeight);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(el);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = System.IO.File.Create(path);
        enc.Save(fs);
    }
}

/// <summary>Zahlenfeld mit grossen Minus-/Plus-Schaltflaechen (Touch).</summary>
public class Stepper : Grid
{
    private readonly TextBox _box = new() { TextAlignment = TextAlignment.Center, MinWidth = 70 };
    public int Step { get; set; } = 1;
    public int Max { get; set; } = 100000;
    public event Action? Changed;

    public Stepper()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var minus = new Button { Content = "–", MinWidth = 52, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(0), FontSize = 22 };
        var plus = new Button { Content = "+", MinWidth = 52, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(0), FontSize = 22 };
        minus.Click += (_, _) => { Value = Math.Max(0, Value - Step); Changed?.Invoke(); };
        plus.Click += (_, _) => { Value = Math.Min(Max, Value + Step); Changed?.Invoke(); };
        _box.LostFocus += (_, _) => { Value = Value; Changed?.Invoke(); };
        _box.InputScope = new System.Windows.Input.InputScope { Names = { new System.Windows.Input.InputScopeName(System.Windows.Input.InputScopeNameValue.Number) } };
        SetColumn(minus, 0); SetColumn(_box, 1); SetColumn(plus, 2);
        Children.Add(minus); Children.Add(_box); Children.Add(plus);
        Value = 0;
    }

    public int Value
    {
        get => (int)Math.Round(Util.ToNum(_box.Text));
        set => _box.Text = value == 0 ? "0" : value.ToString();
    }
}
