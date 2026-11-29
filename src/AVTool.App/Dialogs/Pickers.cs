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

/// <summary>Systemdiagnose: zeigt, ob Windows das Programm grafikbeschleunigt zeichnet, welche Touch-Verarbeitung aktiv ist
/// und welche Bedienaktionen auffaellig lange gedauert haben.</summary>
public class DiagnoseDialog : DialogBase
{
    public static string ZeigerDatei => System.IO.Path.Combine(App.DataDir(), "zeigereingabe.an");

    public DiagnoseDialog() : base("Systemdiagnose", 860, 600)
    {
        var tier = RenderCapability.Tier >> 16;
        var zeiger = System.IO.File.Exists(ZeigerDatei);
        var src = PresentationSource.FromVisual(Application.Current.MainWindow);
        var dpi = src?.CompositionTarget != null ? src.CompositionTarget.TransformToDevice.M11 * 100 : 100;
        var z = new List<string>
        {
            "GRAFIK",
            tier == 2 ? "  Grafikbeschleunigung: voll (Stufe 2) – in Ordnung."
            : tier == 1 ? "  Grafikbeschleunigung: nur teilweise (Stufe 1) – Grafiktreiber aktualisieren."
            : "  Grafikbeschleunigung: KEINE (Stufe 0) – Windows zeichnet das Programm per Software. Das ist die wahrscheinlichste Ursache für träge Bedienung: Grafiktreiber installieren/aktualisieren; nicht über Remotedesktop bedienen.",
            $"  Bildschirm: {SystemParameters.PrimaryScreenWidth * dpi / 100:0} × {SystemParameters.PrimaryScreenHeight * dpi / 100:0} Pixel, Skalierung {dpi:0} %",
            $"  Energiesparmodus kann die Darstellung drosseln: {(SystemParameters.PowerLineStatus == PowerLineStatus.Offline ? "Gerät läuft im Akkubetrieb" : "Gerät hängt am Netz")}",
            "",
            "TOUCH-EINGABE",
            "  Wartezeit »Gedrückthalten«, Wischgesten und Tipp-Animation: abgeschaltet (Schaltflächen reagieren sofort).",
            $"  Verarbeitung: {(zeiger ? "Windows-Zeigereingabe (neu)" : "Standard")}. Umschalten mit der Schaltfläche unten; wirkt nach Neustart des Programms.",
            "  Hinweis: Die Windows-Zeigereingabe kann auf manchen Geräten flüssiger reagieren. Sie wurde nicht auf Ihrem Gerät erprobt – bitte danach die Unterschrift mit Stift und Finger testen und bei Problemen zurückschalten.",
            "",
            $"LANGSAME AKTIONEN (ab 0,12 s, seit Programmstart: {Ui.LangsameAktionen.Count})",
        };
        z.AddRange(Ui.LangsameAktionen.Count == 0 ? new[] { "  Keine – die Programmlogik reagiert schnell. Wirkt die Bedienung trotzdem träge, liegt es an Grafik oder Touch-Eingabe (siehe oben)." } : Enumerable.Reverse(Ui.LangsameAktionen).Take(60).Select(x => "  " + x));
        z.Add("");
        z.Add("Vollständiges Protokoll: " + System.IO.Path.Combine(App.DataDir(), "leistung.log"));
        SetBody(new TextBox { Text = string.Join(Environment.NewLine, z), IsReadOnly = true, Style = Ui.Style("Area"), FontSize = 14.5 });
        Buttons.Children.Add(Ui.Btn(zeiger ? "Touch: zurück auf Standard" : "Touch: Windows-Zeigereingabe testen", () =>
        {
            if (zeiger) System.IO.File.Delete(ZeigerDatei); else System.IO.File.WriteAllText(ZeigerDatei, "1");
            Ui.Info("Gespeichert. Bitte das Programm beenden und neu starten.");
            Ok();
        }, "BtnGhost", 300));
        Buttons.Children.Add(Ui.Btn("Schließen", Ok, "BtnPrimary", 160));
    }
}
