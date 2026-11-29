using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AVTool.App.Dialogs;
using AVTool.Core;

namespace AVTool.App.Views;

/// <summary>Einrichtung Schritt für Schritt (wie ein Konfigurator): Betrieb, Angebot, Räume, Zahlung, Absage, Fertig.
/// Jede Frage wird durch Antippen beantwortet; gespeichert wird bei jedem »Weiter«.</summary>
public class EinrichtungPage : UserControl
{
    private static readonly string[] Titel = { "Ihr Betrieb", "Was rechnen Sie ab?", "Räume", "Zahlung", "Absage", "Fertig" };
    private readonly List<RadioButton> _pills = new();
    private readonly ContentControl _host = new() { Focusable = false };
    private readonly Button _weiter, _zurueck;
    private readonly Action _fertig;
    private readonly Func<bool>[] _speichern = new Func<bool>[6];
    private int _i;

    public EinrichtungPage(Action fertig)
    {
        _fertig = fertig;
        Background = Ui.Brush("Canvas");
        var root = new DockPanel();
        var head = new Border { Background = Ui.Brush("HeroGradient"), Padding = new Thickness(28, 16, 20, 16) };
        var hd = new DockPanel();
        var zu = Ui.Btn("Später fortsetzen", () => { if (Save()) _fertig(); }, null, 190);
        DockPanel.SetDock(zu, Dock.Right);
        hd.Children.Add(zu);
        hd.Children.Add(new TextBlock { Text = "Einrichtung – Schritt für Schritt", Foreground = Brushes.White, FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        head.Child = hd;
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        var bar = new WrapPanel { Margin = new Thickness(24, 14, 24, 6) };
        for (var i = 0; i < Titel.Length; i++)
        {
            var idx = i;
            var rb = new RadioButton { Content = $"{i + 1}  {Titel[i]}", Style = Ui.Style("Pill"), GroupName = "einr" };
            rb.Click += (_, _) => Ui.Guard(() => { if (Save()) Show(idx); else _pills[_i].IsChecked = true; });
            _pills.Add(rb);
            bar.Children.Add(rb);
        }
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        var fuss = new DockPanel { Margin = new Thickness(24, 0, 16, 14), LastChildFill = false };
        _weiter = Ui.Btn("Weiter", () => { if (!Save()) return; if (_i == Titel.Length - 1) { Setup.Abschliessen(); _fertig(); } else Show(_i + 1); }, "BtnPrimary", 240);
        _zurueck = Ui.Btn("Zurück", () => { if (Save()) Show(Math.Max(0, _i - 1)); }, null, 150);
        DockPanel.SetDock(_weiter, Dock.Right); DockPanel.SetDock(_zurueck, Dock.Right);
        fuss.Children.Add(_weiter); fuss.Children.Add(_zurueck);
        DockPanel.SetDock(fuss, Dock.Bottom);
        root.Children.Add(fuss);
        _host.Margin = new Thickness(24, 4, 24, 10);
        root.Children.Add(_host);
        Content = root;
        Show(0);
    }

    private bool Save()
    {
        Security.Require("RICHTLINIEN");
        return _speichern[_i]?.Invoke() ?? true;
    }

    public void Show(int i)
    {
        _i = i;
        _pills[i].IsChecked = true;
        _host.Content = Ui.Scroll(i switch { 0 => Betrieb(), 1 => Angebot(), 2 => Raeume(), 3 => Zahlung(), 4 => Absage(), _ => Fertig() });
        _weiter.Content = i == Titel.Length - 1 ? "Einrichtung abschließen" : "Weiter:  " + Titel[i + 1];
        _zurueck.Visibility = i > 0 ? Visibility.Visible : Visibility.Hidden;
    }

    private static Border Frage(string titel, string? hinweis, UIElement body)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(titel, "H2"));
        if (hinweis != null) { var h = Ui.Text(hinweis, "Hint"); h.Margin = new Thickness(0, -4, 0, 12); sp.Children.Add(h); }
        sp.Children.Add(body);
        var c = Ui.Card(sp);
        c.Margin = new Thickness(0, 0, 0, 16);
        return c;
    }

    // ---------------------------------------------------------------- 1 Betrieb
    private UIElement Betrieb()
    {
        var felder = new (string Key, string Titel, double Breite)[]
        {
            ("FIRMA_NAME", "Name des Betriebs (mit Rechtsform)", 480), ("FIRMA_ANSCHRIFT", "Straße, PLZ, Ort", 480), ("FIRMA_VERTRETER", "Vertreten durch", 320),
            ("FIRMA_TELEFON", "Telefon", 240), ("FIRMA_EMAIL", "E-Mail", 380), ("FIRMA_UST_ID", "USt-IdNr. oder Steuernummer", 300),
            ("FIRMA_REGISTER", "Registergericht und -nummer (falls vorhanden)", 400), ("FIRMA_BANK", "Bankverbindung (IBAN)", 480), ("GERICHTSSTAND_ORT", "Ort des Gerichtsstands (für Geschäftskunden)", 320),
        };
        var wp = new WrapPanel();
        var boxes = new List<(string, TextBox)>();
        foreach (var (k, t, b) in felder) { var tb = new TextBox { Text = Db.Cfg(k) }; boxes.Add((k, tb)); wp.Children.Add(Ui.Field(t, tb, b)); }
        _speichern[0] = () => { foreach (var (k, tb) in boxes) if (tb.Text.Trim() != Db.Cfg(k)) Db.SetCfg(k, tb.Text.Trim()); return true; };
        return Frage("Ihr Betrieb", "Diese Angaben stehen im Kopf und Fuß jedes Vertrags.", wp);
    }

    // ---------------------------------------------------------------- 2 Angebot
    private UIElement Angebot()
    {
        var wp = new WrapPanel();
        var schalter = new List<(string, ToggleButton)>();
        foreach (var a in Setup.Angebote)
        {
            var sp = new StackPanel { Margin = new Thickness(14, 10, 14, 10), Width = 248 };
            sp.Children.Add(new TextBlock { Text = a.Titel, FontSize = 17, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            sp.Children.Add(new TextBlock { Text = a.Text, FontSize = 13, FontWeight = FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Opacity = 0.85, Margin = new Thickness(0, 3, 0, 0) });
            var tb = new ToggleButton { Content = sp, Style = Ui.Style("BtnToggle"), Width = 280, MinHeight = 92, IsChecked = Setup.Hat(a.Key), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 12, 12) };
            schalter.Add((a.Key, tb));
            wp.Children.Add(tb);
        }
        _speichern[1] = () => { foreach (var (k, tb) in schalter) if (Setup.Hat(k) != (tb.IsChecked == true)) Setup.Setze(k, tb.IsChecked == true); return true; };
        return Frage("Was rechnen Sie ab?", "Antippen, was auf Ihren Betrieb zutrifft (grün = ja). Alles andere wird im Programm und im Vertrag ausgeblendet. Sie können das jederzeit ändern.", wp);
    }

    // ---------------------------------------------------------------- 3 Raeume
    private UIElement Raeume()
    {
        var liste = new StackPanel();
        var zeilen = new List<(int Id, TextBox Name, Stepper Kap, CheckBox Weg)>();
        void Zeile(int id, string name, int kap)
        {
            var tb = new TextBox { Text = name, Width = 380, Margin = new Thickness(0, 0, 14, 0) };
            var st = new Stepper { Value = kap, Step = 5, Width = 230, Titel = "Höchstens wie viele Personen?" };
            var weg = new CheckBox { Content = "entfernen", Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var z = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            z.Children.Add(tb); z.Children.Add(st);
            z.Children.Add(new TextBlock { Text = "Personen", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Foreground = Ui.Brush("InkSoft") });
            z.Children.Add(weg);
            liste.Children.Add(z);
            zeilen.Add((id, tb, st, weg));
        }
        foreach (var r in Db.AllRows("tblRaeume").Where(r => r.N("Aktiv") == 1)) Zeile(r.I("ID"), r.S("Name"), r.I("KapazitaetMax"));
        if (zeilen.Count == 0) Zeile(0, "", 0);
        var sp = new StackPanel();
        sp.Children.Add(liste);
        var neu = Ui.Btn("＋  Weiterer Raum", () => Zeile(0, "", 0), "BtnGhost");
        neu.HorizontalAlignment = HorizontalAlignment.Left;
        sp.Children.Add(neu);
        _speichern[2] = () =>
        {
            foreach (var (id, name, kap, weg) in zeilen)
            {
                var n = name.Text.Trim();
                if (id == 0) { if (n.Length > 0 && weg.IsChecked != true) Db.Insert("tblRaeume", new Row { ["ID"] = Db.NextId("tblRaeume"), ["Name"] = n, ["KapazitaetMax"] = kap.Value, ["Aktiv"] = 1 }); }
                else if (weg.IsChecked == true || n.Length == 0) Db.Update("tblRaeume", id, new Row { ["Aktiv"] = 0 });
                else Db.Update("tblRaeume", id, new Row { ["Name"] = n, ["KapazitaetMax"] = kap.Value });
            }
            return true;
        };
        return Frage("Ihre Räume", "Name und höchste Personenzahl – mehr braucht es nicht. Ohne Räume einfach leer lassen.", sp);
    }

    // ---------------------------------------------------------------- 4 Zahlung
    private UIElement Zahlung()
    {
        var all = new StackPanel();
        Stepper St(string key, int max, int step = 1) => new() { Value = (int)Db.CfgN(key), Max = max, Step = step };
        var zP = St("POL_ZAHLUNGSZIEL_B2C", 90); var zG = St("POL_ZAHLUNGSZIEL_B2B", 90); var zO = St("POL_ZAHLUNGSZIEL_OEFF", 90);
        var wp = new WrapPanel();
        wp.Children.Add(Ui.Field("Privatkunden (Tage)", zP, 240));
        wp.Children.Add(Ui.Field("Geschäftskunden (Tage)", zG, 240));
        wp.Children.Add(Ui.Field("Öffentliche Einrichtungen (Tage)", zO, 240));
        all.Children.Add(Frage("Bis wann muss die Rechnung bezahlt sein?", "Tage nach Rechnungsdatum.", wp));

        var anzJa = new ChoiceGroup(("0", "Nein"), ("1", "Ja, üblicherweise")) { Value = Db.Cfg("POL_ANZAHLUNG_VORBELEGEN") == "1" ? "1" : "0" };
        var anz = St("POL_ANZAHLUNG_STANDARD_PROZENT", 100, 5);
        wp = new WrapPanel();
        wp.Children.Add(Ui.Field("Anzahlung", anzJa, 330));
        wp.Children.Add(Ui.Field("Wie viel Prozent?", anz, 240));
        all.Children.Add(Frage("Verlangen Sie eine Anzahlung?", "Der Wert wird bei neuen Vorgängen vorgeschlagen und kann je Vorgang geändert werden.", wp));

        var mf = St("POL_MELDEFRIST_TAGE", 60); var tol = St("POL_TOLERANZ_PROZENT", 50);
        wp = new WrapPanel();
        wp.Children.Add(Ui.Field("Endgültige Personenzahl bis … Tage vorher", mf, 300));
        wp.Children.Add(Ui.Field("Kostenfreie Abweichung nach unten (%)", tol, 300));
        all.Children.Add(Frage("Verbindliche Personenzahl", "Bis wann muss der Gast die endgültige Zahl melden, und wie viel weniger Gäste sind ohne Berechnung in Ordnung?", wp));

        var kinder = new TextBox { Text = Db.Cfg("POL_KINDER_REGEL") };
        var kork = new NumField { Titel = "Korkgeld je Flasche in Euro (inkl. MwSt.)", Einheit = "€", Value = Db.CfgN("POL_KORKGELD") };
        var abruf = St("POL_HOTEL_ABRUFFRIST_TAGE", 120);
        wp = new WrapPanel();
        wp.Children.Add(Ui.Field("Kinderpreise (Text für den Vertrag, z. B. »Kinder bis 5 Jahre frei«)", kinder, 620));
        wp.Children.Add(Ui.Field("Korkgeld je mitgebrachter Flasche", kork, 260));
        if (Setup.Hat("HOTEL")) wp.Children.Add(Ui.Field("Hotelzimmer abrufen bis … Tage vor Anreise", abruf, 300));
        all.Children.Add(Frage("Nur falls zutreffend", "Leer bzw. 0 lassen, wenn Sie das nicht anbieten – dann erscheint dazu nichts im Vertrag.", wp));

        _speichern[3] = () =>
        {
            void S(string k, object w) { if (Db.Cfg(k) != Util.Str(w)) Db.SetCfg(k, w); }
            S("POL_ZAHLUNGSZIEL_B2C", zP.Value); S("POL_ZAHLUNGSZIEL_B2B", zG.Value); S("POL_ZAHLUNGSZIEL_OEFF", zO.Value);
            S("POL_ANZAHLUNG_VORBELEGEN", anzJa.Value == "1" && anz.Value > 0 ? "1" : "0"); S("POL_ANZAHLUNG_STANDARD_PROZENT", anz.Value);
            S("POL_MELDEFRIST_TAGE", mf.Value > 0 ? mf.Value.ToString() : ""); S("POL_TOLERANZ_PROZENT", mf.Value > 0 ? tol.Value.ToString() : "");
            S("POL_KINDER_REGEL", kinder.Text.Trim()); S("POL_KORKGELD", kork.Value);
            if (Setup.Hat("HOTEL")) S("POL_HOTEL_ABRUFFRIST_TAGE", abruf.Value > 0 ? abruf.Value.ToString() : "");
            return true;
        };
        return all;
    }

    // ---------------------------------------------------------------- 5 Absage
    private UIElement Absage()
    {
        var st = Setup.Storno();
        var ja = new ChoiceGroup(("0", "Nein, keine Pauschalen"), ("1", "Ja, gestaffelt nach Tagen")) { Value = st.Count > 0 ? "1" : "0" };
        var liste = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
        var zeilen = new List<(Stepper Tage, Stepper Pct)>();
        for (var i = 0; i < 5; i++)
        {
            var tage = new Stepper { Value = i < st.Count ? st[i].Tage : 0, Max = 365, Step = 1, Width = 230, Titel = "Tage vor der Veranstaltung" };
            var pct = new Stepper { Value = i < st.Count ? (int)st[i].Prozent : 0, Max = 100, Step = 5, Width = 230, Titel = "Prozent des Auftragswerts" };
            var z = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            z.Children.Add(new TextBlock { Text = "Absage bis", VerticalAlignment = VerticalAlignment.Center, Width = 100 });
            z.Children.Add(tage);
            z.Children.Add(new TextBlock { Text = "Tage vorher  →", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) });
            z.Children.Add(pct);
            z.Children.Add(new TextBlock { Text = "%", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
            liste.Children.Add(z);
            zeilen.Add((tage, pct));
        }
        liste.Children.Add(Ui.Text("Zeilen mit 0 % werden nicht verwendet. »0 Tage vorher« bedeutet: bis zum Veranstaltungstag. Je näher der Termin, desto höher der Prozentsatz.", "Hint"));
        liste.Visibility = ja.Value == "1" ? Visibility.Visible : Visibility.Collapsed;
        ja.Changed += () => liste.Visibility = ja.Value == "1" ? Visibility.Visible : Visibility.Collapsed;
        var sp = new StackPanel();
        sp.Children.Add(ja);
        sp.Children.Add(liste);
        _speichern[4] = () =>
        {
            Setup.SetzeStorno(ja.Value == "1" ? zeilen.Select(z => (z.Tage.Value, (double)z.Pct.Value)) : Array.Empty<(int, double)>());
            return true;
        };
        var all = new StackPanel();
        all.Children.Add(Frage("Berechnen Sie etwas, wenn der Gast absagt?", "Ohne Pauschalen steht dazu nichts im Vertrag; es gilt dann die gesetzliche Regelung.", sp));
        all.Children.Add(Ui.Text("Hinweis: Pauschalen bei Absage sind rechtlich anspruchsvoll. Das Programm prüft sie nur nach hinterlegten Regeln; die Vertragstexte sind ungeprüfte Entwürfe und ersetzen keine Rechtsberatung. Bitte lassen Sie Ihre Staffel anwaltlich prüfen.", "Hint"));
        return all;
    }

    // ---------------------------------------------------------------- 6 Fertig
    private UIElement Fertig()
    {
        _speichern[5] = () => true;
        var sp = new StackPanel();
        var offen = Setup.Offen();
        var an = Setup.Angebote.Where(a => Setup.Hat(a.Key)).Select(a => a.Titel).ToList();
        sp.Children.Add(Ui.Text("Sie rechnen ab: " + (an.Count > 0 ? string.Join(", ", an) : "noch nichts ausgewählt"), "Body"));
        var r = Db.AllRows("tblRaeume").Where(x => x.N("Aktiv") == 1).Select(x => x.S("Name")).ToList();
        sp.Children.Add(Ui.Text("Räume: " + (r.Count > 0 ? string.Join(", ", r) : "keine"), "Body"));
        sp.Children.Add(Ui.Text("Absage: " + (Setup.Storno().Count > 0 ? string.Join(" · ", Setup.Storno().Select(s => $"bis {s.Tage} Tage vorher {s.Prozent:0} %")) : "keine Pauschalen"), "Body"));
        var n = Db.AllRows("tblKatalog").Count(x => x.N("Aktiv") == 1);
        sp.Children.Add(Ui.Text($"Artikel: {n}", "Body"));
        if (offen.Count > 0)
        {
            var w = Ui.Text("Noch offen: " + string.Join(", ", offen) + ".", "Body");
            w.Foreground = Ui.Brush("Warn"); w.FontWeight = FontWeights.SemiBold; w.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(w);
        }
        var h = Ui.Text("Als Nächstes legen Sie unter »Artikel & Preise« Ihre Speisen, Getränke und Leistungen an. Die Einrichtung können Sie jederzeit unter Einstellungen wieder öffnen.", "Hint");
        h.Margin = new Thickness(0, 12, 0, 0);
        sp.Children.Add(h);
        return Frage("Zusammenfassung", null, sp);
    }
}

/// <summary>Neu einrichten oder zurücksetzen: drei klare Möglichkeiten.</summary>
public class ResetDialog : DialogBase
{
    /// <summary>"" | EINRICHTEN | BEISPIELE | NEU</summary>
    public string Wahl = "";

    public ResetDialog() : base("Neu einrichten", 760)
    {
        var sp = new StackPanel();
        void Opt(string code, string titel, string text, string stil)
        {
            var s = new StackPanel { Margin = new Thickness(6, 8, 6, 8) };
            s.Children.Add(new TextBlock { Text = titel, FontSize = 17, FontWeight = FontWeights.SemiBold });
            s.Children.Add(new TextBlock { Text = text, FontSize = 13.5, FontWeight = FontWeights.Normal, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            var b = new Button { Content = s, Style = Ui.Style(stil), HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) };
            b.Click += (_, _) => { Wahl = code; DialogResult = true; };
            sp.Children.Add(b);
        }
        Opt("EINRICHTEN", "Einrichtung öffnen", "Betrieb, Angebot, Räume, Zahlung und Absage Schritt für Schritt durchgehen. Es wird nichts gelöscht.", "BtnBase");
        Opt("BEISPIELE", "Beispielwerte entfernen", "Löscht alle mitgelieferten Beispielartikel, -räume, -regeln und voreingestellten Zahlen (Stornostaffel, Löhne, Zuschläge …). Ihre Vorgänge und Verträge bleiben erhalten. Danach startet die Einrichtung.", "BtnBase");
        Opt("NEU", "Komplett neu beginnen", "Startet mit einer leeren Datenbank – auch Vorgänge, Kunden und Benutzer-PINs sind dann weg (PIN wieder 0000). Die bisherige Datenbank wird nicht gelöscht, sondern im Datenordner aufbewahrt.", "BtnDanger");
        SetBody(sp);
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 140));
    }
}
