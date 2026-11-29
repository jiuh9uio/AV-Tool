using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AVTool.Core;

namespace AVTool.App.Dialogs;

/// <summary>Uhrzeit per Antippen: erst Stunde, dann Minuten - ohne Tastatur.</summary>
public class TimeDialog : DialogBase
{
    private int _h = -1, _m;
    private readonly TextBlock _anzeige = new() { FontSize = 34, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 10) };
    private readonly List<ToggleButton> _hb = new(), _mb = new();
    public string Value => _h < 0 ? "" : $"{_h:00}:{_m:00}";

    public TimeDialog(string start) : base("Uhrzeit wählen", 620)
    {
        var min = Util.TimeMin(start);
        if (min >= 0) { _h = min / 60 % 24; _m = min % 60 / 15 * 15; }
        var sp = new StackPanel();
        sp.Children.Add(_anzeige);
        sp.Children.Add(Ui.Text("Stunde", "FieldLabel"));
        var hg = new UniformGrid { Columns = 8, Margin = new Thickness(-4, 0, -4, 12) };
        foreach (var h in Enumerable.Range(6, 18).Concat(Enumerable.Range(0, 6)))
        {
            var b = new ToggleButton { Content = h.ToString("00"), Style = Ui.Style("BtnToggle"), Tag = h };
            b.Click += (_, _) => { _h = (int)b.Tag; Refresh(); };
            _hb.Add(b); hg.Children.Add(b);
        }
        sp.Children.Add(hg);
        sp.Children.Add(Ui.Text("Minuten", "FieldLabel"));
        var mg = new UniformGrid { Columns = 4, Margin = new Thickness(-4, 0, -4, 0) };
        foreach (var m in new[] { 0, 15, 30, 45 })
        {
            var b = new ToggleButton { Content = ":" + m.ToString("00"), Style = Ui.Style("BtnToggle"), Tag = m };
            b.Click += (_, _) => { _m = (int)b.Tag; if (_h < 0) _h = 18; Refresh(); };
            _mb.Add(b); mg.Children.Add(b);
        }
        sp.Children.Add(mg);
        SetBody(sp);
        Buttons.Children.Add(Ui.Btn("Keine Uhrzeit", () => { _h = -1; Ok(); }, "BtnGhost", 150));
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 120));
        Buttons.Children.Add(Ui.Btn("Übernehmen", Ok, "BtnPrimary", 170));
        Refresh();
    }

    private void Refresh()
    {
        foreach (var b in _hb) b.IsChecked = (int)b.Tag == _h;
        foreach (var b in _mb) b.IsChecked = _h >= 0 && (int)b.Tag == _m;
        _anzeige.Text = _h < 0 ? "– : –" : $"{_h:00}:{_m:00} Uhr";
    }
}

/// <summary>Datum ueber einen grossen Kalender.</summary>
public class DateDialog : DialogBase
{
    private readonly Calendar _cal = new() { FirstDayOfWeek = DayOfWeek.Monday, Language = System.Windows.Markup.XmlLanguage.GetLanguage("de-DE") };
    public DateTime? Value;

    public DateDialog(DateTime? start) : base("Datum wählen", 470)
    {
        _cal.SelectedDate = start;
        _cal.DisplayDate = start ?? DateTime.Today;
        _cal.LayoutTransform = new ScaleTransform(2.0, 2.0);
        _cal.HorizontalAlignment = HorizontalAlignment.Center;
        _cal.SelectedDatesChanged += (_, _) => { System.Windows.Input.Mouse.Capture(null); };
        SetBody(_cal);
        Buttons.Children.Add(Ui.Btn("Kein Datum", () => { Value = null; DialogResult = true; }, "BtnGhost", 130));
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 120));
        Buttons.Children.Add(Ui.Btn("Übernehmen", () => { Value = _cal.SelectedDate; DialogResult = true; }, "BtnPrimary", 170));
    }
}

/// <summary>Ziffernblock fuer Zahlen und Preise.</summary>
public class NumDialog : DialogBase
{
    private string _s;
    private readonly TextBlock _anzeige = new() { FontSize = 36, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 8, 12) };
    public double Value => Util.ToNum(_s.Length == 0 ? "0" : _s);

    public NumDialog(string titel, double start, bool dezimal) : base(titel, 400)
    {
        _s = start == 0 ? "" : (dezimal ? Util.FmtNum(start, 2).Replace(".", "") : ((long)Math.Round(start)).ToString());
        var neu = true;     // erste Ziffer ersetzt den vorhandenen Wert
        var sp = new StackPanel();
        sp.Children.Add(_anzeige);
        var g = new UniformGrid { Columns = 3, Margin = new Thickness(-5, 0, -5, 0) };
        void Taste(string t, Action a) { var b = Ui.Btn(t, () => { a(); _anzeige.Text = _s.Length == 0 ? "0" : _s; }, "BtnKey"); g.Children.Add(b); }
        foreach (var z in "123456789")
        {
            var c = z.ToString();
            Taste(c, () => { if (neu) { _s = ""; neu = false; } _s += c; });
        }
        Taste(dezimal ? "," : "C", () => { if (dezimal) { if (neu) { _s = "0"; neu = false; } if (!_s.Contains(',')) _s += _s.Length == 0 ? "0," : ","; } else { _s = ""; neu = false; } });
        Taste("0", () => { if (neu) { _s = ""; neu = false; } _s += "0"; });
        Taste("⌫", () => { neu = false; if (_s.Length > 0) _s = _s[..^1]; });
        sp.Children.Add(g);
        SetBody(sp);
        _anzeige.Text = _s.Length == 0 ? "0" : _s;
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 130));
        Buttons.Children.Add(Ui.Btn("Übernehmen", Ok, "BtnPrimary", 180));
    }
}

/// <summary>Leistungstest: misst auf dem Gerät Arbeitsspeicher, Prozessorlast, Grafik, Bildaufbau, Datenträger und
/// bremsende Windows-Dienste - mit Ampel, Erklärung in einfachen Worten und Abhilfe per Antippen.</summary>
public class DiagnoseDialog : DialogBase
{
    public DiagnoseDialog(List<Befund>? befunde = null) : base("Leistungstest", 940, 620)
    {
        befunde ??= Leistung.Messen();
        var sp = new StackPanel();
        int probleme = befunde.Count(b => b.Ampel == "PROBLEM"), achtung = befunde.Count(b => b.Ampel == "ACHTUNG");
        var kopf = Ui.Text(probleme > 0 ? $"{probleme} Ursache(n) gefunden, die das Programm auf diesem Gerät bremsen."
            : achtung > 0 ? $"{achtung} Punkt(e) können das Programm auf diesem Gerät bremsen."
            : "Auf diesem Gerät wurde nichts gefunden, was das Programm bremst.", "H2");
        sp.Children.Add(kopf);
        foreach (var b in befunde.OrderBy(b => b.Ampel switch { "PROBLEM" => 0, "ACHTUNG" => 1, "GUT" => 2, _ => 3 }))
        {
            var zeile = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var chip = Ui.Chip(b.Ampel switch { "PROBLEM" => "Problem", "ACHTUNG" => "Achtung", "GUT" => "Gut", _ => "Info" },
                Ui.StufeBrush(b.Ampel switch { "PROBLEM" => "ROT", "ACHTUNG" => "ORANGE", "GUT" => "GRUEN", _ => "GRAU" }));
            chip.Width = 78; chip.Margin = new Thickness(0, 2, 12, 0); chip.VerticalAlignment = VerticalAlignment.Top;
            zeile.Children.Add(chip);
            if (b.Fix.Length > 0)
            {
                var fix = b.Fix;
                var btn = Ui.Btn(b.FixText, () => { var m = Leistung.Anwenden(fix); if (m.Length > 0) Ui.Info(m); Ok(); }, b.Ampel is "PROBLEM" or "ACHTUNG" ? "BtnPrimary" : null);
                btn.MinHeight = 44; btn.FontSize = 14; btn.VerticalAlignment = VerticalAlignment.Top; btn.Margin = new Thickness(12, 0, 0, 0);
                DockPanel.SetDock(btn, Dock.Right);
                zeile.Children.Add(btn);
            }
            var t = new StackPanel();
            t.Children.Add(new TextBlock { Text = b.Titel + ":  " + b.Wert, FontSize = 15.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            t.Children.Add(new TextBlock { Text = b.Text, FontSize = 13.5, Foreground = Ui.Brush("InkSoft"), TextWrapping = TextWrapping.Wrap });
            zeile.Children.Add(t);
            sp.Children.Add(zeile);
        }
        var langsam = Ui.LangsameAktionen.Count == 0 ? "Seit Programmstart hat keine Bedienaktion länger als 0,12 Sekunden gerechnet."
            : $"Aktionen über 0,12 Sekunden seit Programmstart ({Ui.LangsameAktionen.Count}):\n" + string.Join("\n", Enumerable.Reverse(Ui.LangsameAktionen).Take(25));
        sp.Children.Add(Ui.Text(langsam, "Hint"));
        SetBody(Ui.Scroll(sp));
        var text = Leistung.AlsText(befunde) + Environment.NewLine + langsam;
        Buttons.Children.Add(Ui.Btn("Ergebnis kopieren", () => { Clipboard.SetText(text); Ui.Info("Das Ergebnis liegt in der Zwischenablage und kann in eine Nachricht eingefügt werden."); }, "BtnGhost", 200));
        Buttons.Children.Add(Ui.Btn("Schließen", Ok, "BtnPrimary", 160));
    }
}
