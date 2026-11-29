using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using AVTool.App.Dialogs;
using AVTool.Core;

namespace AVTool.App.Views;

/// <summary>Auswahlkacheln (genau eine aktiv), z. B. privat/geschaeftlich oder Serviceform.</summary>
public class ChoiceGroup : WrapPanel
{
    private readonly List<(string Value, RadioButton Rb)> _items = new();
    public event Action? Changed;
    private bool _quiet;

    public ChoiceGroup(params (string Value, string Text)[] items)
    {
        var grp = Guid.NewGuid().ToString();
        foreach (var (v, t) in items)
        {
            var rb = new RadioButton { Content = t, Style = Ui.Style("Choice"), GroupName = grp, MinWidth = 118 };
            rb.Checked += (_, _) => { if (!_quiet) Changed?.Invoke(); };
            _items.Add((v, rb));
            Children.Add(rb);
        }
    }

    public string Value
    {
        get => _items.FirstOrDefault(i => i.Rb.IsChecked == true).Value ?? "";
        set { _quiet = true; foreach (var (v, rb) in _items) rb.IsChecked = string.Equals(v, value, StringComparison.OrdinalIgnoreCase); _quiet = false; }
    }
}

/// <summary>Vorgang: Abspracheassistent, Leistungen und Menue, Kalkulation, Vertrag, Akte, Abschluss.
/// Im Kundenmodus sind Kalkulation, Margen, Risikobewertungen und Richtlinien ausgeblendet.</summary>
public class VorgangPage : UserControl
{
    private static readonly (string, string)[] OrtText = { ("GESCHAEFTSRAUM", "In den Geschäftsräumen"), ("AUSSERHALB", "Außerhalb (z. B. beim Kunden)"), ("FERNABSATZ", "Fernabsatz (Telefon/E-Mail)") };
    private static readonly string[] Gaenge = { "Vorspeise", "Zwischengang", "Hauptgang", "Dessert", "Buffetbaustein", "Kindergericht" };

    public event Action? Closed;
    public readonly string Vid;
    private readonly Dictionary<(string Q, string Feld), FrameworkElement> _w = new();
    private readonly Dictionary<string, List<FrameworkElement>> _gruppen = new();
    private readonly List<FrameworkElement> _intern = new();
    private readonly TextBlock _hdr = new() { Foreground = Brushes.White, FontSize = 17, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _hdrSum = new() { Foreground = Brushes.White, FontSize = 22, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) };
    private readonly Button _btnKmode;
    private readonly ContentControl _host = new() { Focusable = false };
    private readonly List<RadioButton> _tabs = new();
    private readonly FrameworkElement?[] _pages = new FrameworkElement?[6];
    private bool _building;
    private int _tab = -1;
    private bool _loading;

    public VorgangPage(string vid)
    {
        Vid = vid;
        var root = new DockPanel();
        // Kopf
        var head = new Border { Background = Ui.Brush("HeroGradient"), Padding = new Thickness(24, 14, 16, 14) };
        var hd = new DockPanel();
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(_hdrSum);
        _btnKmode = Ui.Btn("Kundenmodus: AUS", ToggleKundenmodus, null, 190);
        right.Children.Add(_btnKmode);
        right.Children.Add(Ui.Btn("Speichern und schließen", ClosePage, "BtnGold"));
        DockPanel.SetDock(right, Dock.Right);
        hd.Children.Add(right);
        hd.Children.Add(_hdr);
        head.Child = hd;
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        // Reiter
        // Vier Hauptschritte links; Kalkulation und Akte (nur intern) dezent rechts
        var bar = new DockPanel { Margin = new Thickness(24, 14, 24, 10), LastChildFill = false };
        var titel = new[] { "1  Absprache", "2  Leistungen", "Kalkulation", "3  Vertrag", "Akte", "4  Unterschrift" };
        for (var i = 0; i < 6; i++)
        {
            var idx = i;
            var rb = new RadioButton { Content = titel[i], Style = Ui.Style("Pill"), GroupName = "vtabs" + vid };
            rb.Click += (_, _) => Ui.Guard(() => ShowTab(idx));
            _tabs.Add(rb);
        }
        foreach (var i in new[] { 4, 2 }) { _tabs[i].FontSize = 14; _tabs[i].Opacity = 0.85; DockPanel.SetDock(_tabs[i], Dock.Right); bar.Children.Add(_tabs[i]); }
        for (var i = 0; i < Ablauf.Length; i++)
        {
            var idx = i;
            var rb = new RadioButton { Content = $"{i + 1}  {Ablauf[i].Titel}", Style = Ui.Style("Pill"), GroupName = "flow" + vid };
            rb.Click += (_, _) => Ui.Guard(() => Go(idx));
            _flow.Add(rb);
            bar.Children.Add(rb);
        }
        DockPanel.SetDock(bar, Dock.Top);
        // Fusszeile: immer Zurueck / Weiter
        var fuss = new DockPanel { Margin = new Thickness(24, 0, 16, 14), LastChildFill = false };
        _weiter = Ui.Btn("Weiter", () => Go(Math.Min(Ablauf.Length - 1, _schritt + 1)), "BtnPrimary", 220);
        DockPanel.SetDock(_weiter, Dock.Right);
        fuss.Children.Add(_weiter);
        _zurueck = Ui.Btn("Zurück", () => Go(_tab is 2 or 4 ? _schritt : Math.Max(0, _schritt - 1)), null, 150);
        DockPanel.SetDock(_zurueck, Dock.Right);
        fuss.Children.Add(_zurueck);
        fuss.Children.Add(_fussHinweis);
        DockPanel.SetDock(fuss, Dock.Bottom);
        root.Children.Add(fuss);
        root.Children.Add(bar);
        _host.Margin = new Thickness(24, 0, 24, 18);
        root.Children.Add(_host);
        Content = root;
        Background = Ui.Brush("Canvas");
        Ensure(0);
        ShowTab(0);
    }

    // Ablauf: (Titel, Reiter, Schritt der Absprache)
    private static readonly (string Titel, int Tab, int Step)[] Ablauf =
    {
        ("Kunde", 0, 0), ("Veranstaltung", 0, 1), ("Gäste", 0, 2), ("Leistungen", 1, 0), ("Konditionen", 0, 3), ("Vertrag", 3, 0), ("Unterschrift", 5, 0),
    };
    private readonly List<RadioButton> _flow = new();
    private readonly TextBlock _fussHinweis = new() { FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private Button _weiter = new(), _zurueck = new();
    private int _schritt;

    /// <summary>Springt zu einem Schritt des Ablaufs.</summary>
    public void Go(int i)
    {
        var (_, tab, step) = Ablauf[i];
        if (tab == 0)
        {
            if (_tab == 0) ShowStep(step);
            else { _step = step; ShowTab(0); }
        }
        else ShowTab(tab);
    }

    private void MarkFlow()
    {
        var i = Array.FindIndex(Ablauf, a => a.Tab == _tab && (a.Tab != 0 || a.Step == _step));
        foreach (var rb in _flow) rb.IsChecked = false;
        foreach (var t in new[] { 2, 4 }) _tabs[t].IsChecked = _tab == t;
        if (i >= 0) { _schritt = i; _flow[i].IsChecked = true; }
        _weiter.Visibility = i >= 0 && i < Ablauf.Length - 1 ? Visibility.Visible : Visibility.Hidden;
        _weiter.Content = i >= 0 && i < Ablauf.Length - 1 ? "Weiter:  " + Ablauf[i + 1].Titel : "Weiter";
        _zurueck.Visibility = i > 0 || _tab is 2 or 4 ? Visibility.Visible : Visibility.Hidden;
        var fehlt = Setup.Offen();
        _fussHinweis.Text = fehlt.Count > 0 && Security.Can("INTERN_SEHEN") ? "Noch einrichten: " + string.Join(", ", fehlt) : "";
        _fussHinweis.Foreground = Ui.Brush("Warn");
    }

    /// <summary>Baut einen Reiter erst auf, wenn er gebraucht wird (schnelleres Oeffnen des Vorgangs).</summary>
    private void Ensure(int i)
    {
        if (_pages[i] != null || _building) return;
        _building = true;
        try
        {
            _pages[i] = i switch { 0 => BuildAbsprache(), 1 => BuildLeistungen(), 2 => BuildKalkulation(), 3 => BuildVertrag(), 4 => BuildAkte(), _ => BuildAbschluss() };
        }
        finally { _building = false; }
        ApplyMode();
    }

    // ================================================================ Allgemein
    private bool B2C => Util.Nz(Agreement.KundeOf(Vid).S("Typ"), "B2C") == "B2C";

    private void RefreshHeader()
    {
        var v = Agreement.GetVorgang(Vid);
        var k = Agreement.KundeOf(Vid);
        var t = Catalog.Totals(Vid);
        var name = Agreement.KundenName(k);
        _hdr.Text = $"{Vid}   ·   {v.S("Veranstaltungsart")} {Util.FmtDate(v["Datum"])}{(name.Length > 0 ? "   ·   " + name : "")}   ·   {v.S("Status")}";
        _hdrSum.Text = t.N("Brutto") > 0 ? (B2C ? Util.FmtEuro(t.N("Brutto")) : Util.FmtEuro(t.N("Netto")) + " netto") : "";
    }

    private void ApplyMode()
    {
        var intern = Security.Can("INTERN_SEHEN");
        _btnKmode.Content = "Kundenmodus: " + (Security.Kundenmodus ? "EIN" : "AUS");
        _btnKmode.Style = Ui.Style(Security.Kundenmodus ? "BtnGold" : "BtnBase");
        _tabs[4].Visibility = intern ? Visibility.Visible : Visibility.Collapsed;
        _tabs[2].Visibility = intern && Setup.Hat("KALKULATION") ? Visibility.Visible : Visibility.Collapsed;
        foreach (var e in _intern) e.Visibility = intern ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ToggleKundenmodus()
    {
        if (Security.Kundenmodus)
        {
            if (PinDialog.Confirm(Security.UserName)) Security.SetSession(Security.UserName, Security.UserRole, false);
        }
        else
        {
            if (_tab == 0) SaveAbsprache();
            Security.SetSession(Security.UserName, Security.UserRole, true);
        }
        ApplyMode();
        ShowTab(_tab is 2 or 4 && Security.Kundenmodus ? 1 : _tab, false);
    }

    public void ShowTab(int idx, bool speichern = true)
    {
        if (speichern && _tab == 0 && idx != 0)
        {
            try { SaveAbsprache(); }
            catch { _tabs[0].IsChecked = true; throw; }
        }
        if ((idx is 2 or 4) && !Security.Can("INTERN_SEHEN")) idx = 1;
        if (idx == 2 && !Setup.Hat("KALKULATION")) idx = 1;
        Ensure(idx);
        _tab = idx;
        _tabs[idx].IsChecked = true;
        _host.Content = _pages[idx];
        switch (idx)
        {
            case 0: LoadAbsprache(); break;
            case 1: RefreshLeistungen(); break;
            case 2: RefreshKalkulation(); break;
            case 3: RefreshVertrag(true); break;
            case 4: RefreshAkte(); break;
            case 5: RefreshAbschluss(); break;
        }
        RefreshHeader();
        MarkFlow();
    }

    private void ClosePage()
    {
        if (_tab == 0) SaveAbsprache();
        Closed?.Invoke();
    }

    // ================================================================ 1 Absprache
    private readonly List<RadioButton> _steps = new();
    private readonly List<FrameworkElement> _stepPages = new();
    private readonly ContentControl _stepHost = new() { Focusable = false };
    private readonly StackPanel _regeln = new();

    private T Reg<T>(string q, string feld, T ctl, string gruppe = "") where T : FrameworkElement
    {
        _w[(q, feld)] = ctl;
        return ctl;
    }

    private FrameworkElement F(WrapPanel p, string titel, string q, string feld, FrameworkElement ctl, double width = 300, string gruppe = "", bool intern = false)
    {
        Reg(q, feld, ctl);
        FrameworkElement el;
        if (ctl is CheckBox cb) { cb.Content = titel; cb.Width = width; cb.Margin = new Thickness(0, 6, 14, 14); el = cb; }
        else el = Ui.Field(titel, ctl, width);
        if (gruppe.Length > 0) { if (!_gruppen.ContainsKey(gruppe)) _gruppen[gruppe] = new(); _gruppen[gruppe].Add(el); }
        if (intern) _intern.Add(el);
        p.Children.Add(el);
        return el;
    }

    private static TextBox Area() => new() { Style = Ui.Style("Area") };
    private static TimeField Zeit() => new();
    private Stepper Num(int step = 1, int max = 100000)
    {
        var s = new Stepper { Step = step, Max = max };
        s.Changed += () => { if (!_loading) Ui.Guard(RefreshRegelnLive); };
        return s;
    }

    private static Border Section(string titel, string? hinweis, UIElement body)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(titel, "H2"));
        if (hinweis != null) { var h = Ui.Text(hinweis, "Hint"); h.Margin = new Thickness(0, -4, 0, 12); sp.Children.Add(h); }
        sp.Children.Add(body);
        var c = Ui.Card(sp);
        c.Margin = new Thickness(0, 0, 0, 16);
        return c;
    }

    private FrameworkElement BuildAbsprache()
    {
        var arten = Db.AllRows("tblEventTypen").Select(r => r.S("Art")).ToList();
        var raeume = Db.AllRows("tblRaeume").Where(r => r.N("Aktiv") == 1).Select(r => r.S("Name"));

        // ---- Schritt 1: Auftraggeber
        var s1 = new StackPanel();
        var typ = Reg("k", "Typ", new ChoiceGroup(("B2C", "Privat"), ("B2B", "Geschäftlich"), ("OEFF", "Öffentliche Einrichtung")));
        typ.Changed += () => Ui.Guard(ApplyMaske);
        s1.Children.Add(Section("Privat oder geschäftlich?", "Bestimmt Preisangabe (brutto/netto), Vertragsklauseln und Verbraucherschutzregeln.", typ));
        var p = new WrapPanel();
        F(p, "Firma / Einrichtung", "k", "Firma", new TextBox(), 420, "B2B");
        F(p, "Vertreten durch", "k", "Vertreter", new TextBox(), 300, "B2B");
        F(p, "USt-IdNr.", "k", "UStID", new TextBox(), 200, "B2B");
        F(p, "Kaufmann / juristische Person des öffentlichen Rechts", "k", "Kaufmann", new CheckBox(), 460, "B2B");
        F(p, "Anrede", "k", "Anrede", Ui.Combo(new[] { "", "Frau", "Herr" }), 130);
        F(p, "Vorname", "k", "Vorname", new TextBox(), 230);
        F(p, "Nachname", "k", "Nachname", new TextBox(), 260);
        F(p, "Straße, Hausnr.", "k", "Strasse", new TextBox(), 330);
        F(p, "PLZ", "k", "PLZ", new TextBox(), 110);
        F(p, "Ort", "k", "Ort", new TextBox(), 240);
        F(p, "E-Mail", "k", "Email", new TextBox(), 330);
        F(p, "Telefon", "k", "Telefon", new TextBox(), 220);
        F(p, "Ansprechpartner am Veranstaltungstag", "v", "Ansprechpartner", new TextBox(), 330);
        s1.Children.Add(Section("Auftraggeber", null, p));
        p = new WrapPanel();
        F(p, "Name / Firma", "v", "RechnungName", new TextBox(), 330);
        F(p, "Straße, Hausnr.", "v", "RechnungStrasse", new TextBox(), 300);
        F(p, "PLZ", "v", "RechnungPLZ", new TextBox(), 110);
        F(p, "Ort", "v", "RechnungOrt", new TextBox(), 220);
        _rechSec = Section("Abweichende Rechnungsanschrift", "Nur ausfüllen, wenn die Rechnung an eine andere Anschrift geht.", p);
        _rechBtn = Ui.Btn("＋  Abweichende Rechnungsanschrift angeben", () => { _rechSec.Visibility = Visibility.Visible; _rechBtn!.Visibility = Visibility.Collapsed; }, "BtnGhost");
        _rechBtn.HorizontalAlignment = HorizontalAlignment.Left;
        s1.Children.Add(_rechBtn);
        s1.Children.Add(_rechSec);

        // ---- Schritt 2: Veranstaltung
        var s2 = new StackPanel();
        p = new WrapPanel();
        var art = (ComboBox)((StackPanel)F(p, "Veranstaltungsart", "v", "Veranstaltungsart", Ui.Combo(arten), 300)).Children[1];
        art.SelectionChanged += (_, _) => { if (!_loading) Ui.Guard(ApplyMaske); };
        F(p, "Datum", "v", "Datum", new DateField(), 200);
        F(p, "Beginn", "v", "Beginn", Zeit(), 130);
        F(p, "Ende", "v", "Ende", Zeit(), 130);
        F(p, "Raum / Bereich", "v", "RaumID", Ui.Combo(new[] { "" }.Concat(raeume)), 260);
        F(p, "Exklusive Raumnutzung", "v", "Exklusiv", new CheckBox(), 280, "A:RAUMMIETE|MINDESTUMSATZ");
        F(p, "Aufbau ab", "v", "AufbauAb", Zeit(), 130, "AUFBAU");
        F(p, "Abbau bis", "v", "AbbauBis", Zeit(), 130, "AUFBAU");
        s2.Children.Add(Section("Wann und wo?", null, p));
        p = new WrapPanel();
        F(p, "Betrieb außerhalb der Öffnungszeiten", "v", "Sonderoeffnung", new CheckBox(), 360, "A:SONDEROEFFNUNG");
        F(p, "Externe Dienstleister (DJ, Band, Fotograf …)", "v", "Fremddienstleister", new CheckBox(), 400);
        F(p, "Musik / Tanz", "v", "Musik", new CheckBox(), 220, "MUSIK");
        F(p, "Mitgebrachte Speisen/Getränke gewünscht", "v", "EigeneSpeisen", new CheckBox(), 400);
        s2.Children.Add(Section("Rahmen", null, p));

        // ---- Schritt 3: Gaeste und Verpflegung (Standardfragen)
        var s3 = new StackPanel();
        p = new WrapPanel();
        F(p, "Personen", "v", "Personen", Num(5), 230);
        F(p, "Personenzahl ist noch circa", "v", "PersonenCirca", new CheckBox(), 280);
        F(p, "Garantierte Mindestpersonenzahl", "v", "MindestPersonen", Num(5), 230);
        s3.Children.Add(Section("Wie viele Personen?", "Die garantierte Mindestpersonenzahl ist Grundlage der Abrechnung.", p));
        p = new WrapPanel();
        F(p, "Vegetarier", "v", "Vegetarier", Num(), 200);
        F(p, "Veganer", "v", "Veganer", Num(), 200);
        F(p, "Kinder", "v", "Kinder", Num(), 200);
        F(p, "Alter der Kinder", "v", "KinderAlter", new TextBox(), 220);
        F(p, "Allergien und Unverträglichkeiten", "v", "Allergien", Area(), 660);
        s3.Children.Add(Section("Kostformen, Allergien, Kinder", "Angaben erscheinen im Vertrag und lösen passende Regeln aus.", p));
        var sf = Reg("v", "Serviceform", new ChoiceGroup(("Menü", "Menü"), ("Buffet", "Buffet"), ("À-la-carte", "À la carte"), ("Tagung", "Tagungsverpflegung"), ("Ohne", "Ohne Verpflegung")));
        sf.Changed += () => { if (!_loading) Ui.Guard(RefreshRegelnLive); };
        s3.Children.Add(Section("Menü oder Buffet?", "Die Speisen selbst wählen Sie im Schritt »2 Leistungen«.", sf));
        p = new WrapPanel();
        F(p, "Hotelzimmer werden benötigt", "v", "HotelBenoetigt", new CheckBox(), 320);
        F(p, "Anzahl Zimmer", "v", "HotelZimmer", Num(), 200);
        F(p, "Nächte", "v", "HotelNaechte", Num(), 200);
        var hotel = Section("Übernachtung", null, p);
        _gruppen["A:HOTEL"] = new() { hotel };
        s3.Children.Add(hotel);

        // ---- Schritt 4: Wuensche und Konditionen
        var s4 = new StackPanel();
        p = new WrapPanel();
        F(p, "Technische Ausstattung", "v", "Technik", Area(), 440, "TECHNIK");
        F(p, "Dekoration", "v", "Dekoration", Area(), 440, "DEKO");
        F(p, "Personalbedarf (Sonderwunsch)", "v", "Personalbedarf", Area(), 440, "PERSONAL");
        F(p, "Sonderwünsche", "v", "Sonderwuensche", Area(), 440);
        F(p, "Individuelle Nebenabsprachen", "v", "Nebenabsprachen", Area(), 894);
        s4.Children.Add(Section("Wünsche", "Nebenabsprachen gelten nur als individuell ausgehandelt, wenn der Verhandlungsverlauf in der Vorgangsakte dokumentiert ist (Typ »Aushandlung«).", p));
        p = new WrapPanel();
        F(p, "Zahlungsziel (Tage)", "v", "ZahlungszielTage", Num(1, 365), 220);
        F(p, "Anzahlung (%)", "v", "AnzahlungProzent", Num(5, 100), 220);
        F(p, "Anzahlung fällig am", "v", "AnzahlungFaellig", new DateField(), 200);
        F(p, "Angebot gültig bis", "v", "AngebotGueltigBis", new DateField(), 200);
        F(p, "Ort des Vertragsschlusses", "v", "Abschlussort", Ui.Combo(OrtText.Select(o => o.Item2)), 320);
        F(p, "Rabatt (%) – intern", "v", "RabattProzent", Num(1, 100), 220, "", true);
        F(p, "Budget des Auftraggebers – intern", "v", "Budget", new NumField { Titel = "Budget in Euro", Einheit = "€" }, 260, "", true);
        s4.Children.Add(Section("Konditionen", null, p));

        _stepPages.AddRange(new FrameworkElement[] { Ui.Scroll(s1), Ui.Scroll(s2), Ui.Scroll(s3), Ui.Scroll(s4) });
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        var left = new DockPanel();
        for (var i = 0; i < 4; i++) _steps.Add(new RadioButton { GroupName = "steps" + Vid });
        left.Children.Add(_stepHost);
        g.Children.Add(left);
        var rc = Ui.Card(Ui.Scroll(_regeln), "Regeln & Hinweise");
        Grid.SetColumn(rc, 2);
        g.Children.Add(rc);
        return g;
    }

    private Border _rechSec = new();
    private Button? _rechBtn;
    private int _step;
    public void ShowStep(int i)
    {
        if (!_loading && _stepHost.Content != null) { SaveAbsprache(); }
        _step = i;
        _steps[i].IsChecked = true;
        _stepHost.Content = _stepPages[i];
        RefreshRegeln();
        if (_tab == 0) MarkFlow();
    }

    private void LoadAbsprache()
    {
        var v = Agreement.GetVorgang(Vid);
        var k = Agreement.KundeOf(Vid);
        _loading = true;
        foreach (var ((q, feld), ctl) in _w)
        {
            var r = q == "v" ? v : k;
            var s = r.S(feld);
            switch (ctl)
            {
                case ChoiceGroup cg: cg.Value = feld == "Typ" ? Util.Nz(s, "B2C") : s; break;
                case CheckBox cb: cb.IsChecked = r.N(feld) == 1; break;
                case Stepper st: st.Value = r.I(feld); break;
                case DateField df: df.Value = r.D(feld); break;
                case TimeField tf: tf.Value = s; break;
                case NumField nf: nf.Value = r.N(feld); break;
                case ComboBox c when feld == "RaumID":
                    var raum = r.I(feld) > 0 ? Db.Get("tblRaeume", r.I(feld)) : null;
                    Ui.SetCombo(c, raum?.S("Name") ?? ""); break;
                case ComboBox c when feld == "Abschlussort":
                    Ui.SetCombo(c, OrtText.FirstOrDefault(o => o.Item1 == Util.Nz(s, "GESCHAEFTSRAUM")).Item2 ?? OrtText[0].Item2); break;
                case ComboBox c: Ui.SetCombo(c, s); break;
                case TextBox tb: tb.Text = s.Replace("\n", "\r\n"); break;
            }
        }
        _loading = false;
        var rech = (v.S("RechnungName") + v.S("RechnungStrasse") + v.S("RechnungOrt")).Length > 0;
        _rechSec.Visibility = rech ? Visibility.Visible : Visibility.Collapsed;
        if (_rechBtn != null) _rechBtn.Visibility = rech ? Visibility.Collapsed : Visibility.Visible;
        ApplyMaske();
        _loading = true;
        ShowStep(_step);
        _loading = false;
    }

    /// <summary>Dynamische Maske: Feldgruppen je Veranstaltungsart und Kundentyp ein-/ausblenden.</summary>
    private void ApplyMaske()
    {
        if (_loading) return;
        var art = Ui.ComboText((ComboBox)_w[("v", "Veranstaltungsart")]);
        var gruppen = Agreement.EventGruppen(art).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var b2b = ((ChoiceGroup)_w[("k", "Typ")]).Value != "B2C";
        foreach (var (g, els) in _gruppen)
            foreach (var el in els)
                el.Visibility = (g == "B2B" ? b2b : g.StartsWith("A:") ? g[2..].Split('|').Any(Setup.Hat) : gruppen.Contains(g)) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SaveAbsprache()
    {
        var v = Agreement.GetVorgang(Vid);
        var k = Agreement.KundeOf(Vid);
        var personenAlt = v.N("Personen");
        foreach (var ((q, feld), ctl) in _w)
        {
            var r = q == "v" ? v : k;
            switch (ctl)
            {
                case ChoiceGroup cg: r[feld] = cg.Value; break;
                case CheckBox cb: r[feld] = cb.IsChecked == true ? 1 : 0; break;
                case Stepper st: r[feld] = st.Value; break;
                case DateField df: r[feld] = df.Value; break;
                case TimeField tf: r[feld] = tf.Value; break;
                case NumField nf: r[feld] = nf.Value; break;
                case ComboBox c when feld == "RaumID":
                    r[feld] = Db.AllRows("tblRaeume").FirstOrDefault(x => x.S("Name") == Ui.ComboText(c))?.I("ID") ?? 0; break;
                case ComboBox c when feld == "Abschlussort":
                    r[feld] = OrtText.FirstOrDefault(o => o.Item2 == Ui.ComboText(c)).Item1 ?? "GESCHAEFTSRAUM"; break;
                case ComboBox c: r[feld] = Ui.ComboText(c); break;
                case TextBox tb: r[feld] = tb.Text.Replace("\r\n", "\n").Trim(); break;
            }
        }
        if (k.S("Typ") == "OEFF") k["Kaufmann"] = 1;
        Agreement.ApplyEventDefaults(v);
        if (k.I("ID") > 0) Agreement.SaveKunde(k);
        var geaendert = Agreement.SaveVorgang(v);
        if (v.N("Personen") != personenAlt && v.N("Personen") > 0) Catalog.SyncPersonen(Vid, v.N("Personen"));
        if (geaendert.Count > 0 && Contract.LatestContractId(Vid) > 0 && Security.Can("INTERN_SEHEN"))
        {
            var impact = Contract.ChangeImpactText(Vid);
            if (impact.Length > 0)
                Ui.Info("Vertragsrelevante Angaben wurden geändert. Folgende Vertragsbestandteile müssen angepasst werden:\n\n" + impact + "\n" +
                        (Contract.SignedContractId(Vid) > 0 ? "Der unterzeichnete Vertrag bleibt unverändert; bitte einen Nachtrag erzeugen (Reiter Vertrag)." : "Bitte eine neue Vertragsversion erzeugen (Reiter Vertrag)."));
        }
    }

    private System.Windows.Threading.DispatcherTimer? _regelTimer;

    /// <summary>Speichern und Regeln neu auswerten - verzoegert, damit schnelles Tippen auf +/- nicht jedes Mal rechnet.</summary>
    private void RefreshRegelnLive()
    {
        if (Ui.TestMode) { SaveAbsprache(); RefreshRegeln(); return; }
        if (_regelTimer == null)
        {
            _regelTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _regelTimer.Tick += (_, _) => { _regelTimer!.Stop(); if (_tab == 0) Ui.Guard(() => { SaveAbsprache(); RefreshRegeln(); }); };
        }
        _regelTimer.Stop();
        _regelTimer.Start();
    }

    private void RefreshRegeln()
    {
        _regeln.Children.Clear();
        var liste = Rules.Evaluate(Vid);
        if (liste.Count == 0) { _regeln.Children.Add(Ui.Text("Aktuell greifen keine besonderen Regeln.", "Hint")); return; }
        foreach (var r in liste)
        {
            var art = r.S("Art");
            var (bg, fg) = art switch { "SPERRE" => (Ui.Brush("DangerSoft"), Ui.Brush("Danger")), "PFLICHT" => (Ui.Brush("GoldSoft"), (Brush)new SolidColorBrush(Color.FromRgb(0x7A, 0x5C, 0x00))), _ => (Ui.Brush("PrimarySoft"), Ui.Brush("PrimaryHover")) };
            var sp = new StackPanel();
            sp.Children.Add(Ui.Chip(art == "SPERRE" ? "Sperre" : art == "PFLICHT" ? "Pflicht" : "Hinweis", bg, fg));
            var t = Ui.Text(r.S("Titel"));
            t.FontWeight = FontWeights.SemiBold; t.Margin = new Thickness(0, 6, 0, 2);
            sp.Children.Add(t);
            sp.Children.Add(Ui.Text(r.S("Text"), "Hint"));
            _regeln.Children.Add(new Border { Child = sp, Padding = new Thickness(0, 0, 0, 14), Margin = new Thickness(0, 0, 0, 14), BorderBrush = Ui.Brush("Line"), BorderThickness = new Thickness(0, 0, 0, 1) });
        }
    }

    // ================================================================ 2 Leistungen und Menue
    private readonly ListBox _kat = new();
    private readonly WrapPanel _tiles = new();
    private readonly TextBox _ksuche = new();
    private readonly ListBox _pos = new() { AllowDrop = true };
    private readonly TextBlock _khinweis = Ui.Text("Leistung antippen oder in die Auswahl ziehen.", "Hint");
    private readonly TextBlock _sumNetto = Ui.Text("", "Hint"), _sumUst = Ui.Text("", "Hint"), _sumBrutto = Ui.Text("", "H1"), _mu = Ui.Text("", "Hint"), _internLbl = Ui.Text("", "Hint");
    private readonly TextBlock _noShow = Ui.Text("", "Hint");
    private Border? _noShowCard;
    private Button? _noShowBtn;

    private FrameworkElement BuildLeistungen()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(430) });
        // Kategorien
        void Kat(string text, string tag, bool kopf = false)
        {
            if (kopf) { _kat.Items.Add(new ListBoxItem { Content = new TextBlock { Text = text.ToUpperInvariant(), Style = Ui.Style("Eyebrow") }, IsEnabled = false, Padding = new Thickness(14, 12, 0, 2) }); return; }
            _kat.Items.Add(new ListBoxItem { Content = text, Tag = tag });
        }
        Kat("Schnellwahl", "S:");
        Kat("Menü zusammenstellen", "", true);
        if (Setup.Hat("SPEISEN")) foreach (var gang in Gaenge) Kat(gang, "G:" + gang);
        Kat("Alle Leistungen", "", true);
        Kat("Alle anzeigen", "A:");
        foreach (var k in Setup.Kategorien()) Kat(k, "K:" + k);
        _kat.SelectedIndex = 0;
        _kat.SelectionChanged += (_, _) => Ui.Guard(RefreshTiles);
        var left = new DockPanel();
        var sf = Ui.Field("Suche", _ksuche);
        sf.Margin = new Thickness(4, 8, 4, 0);
        DockPanel.SetDock(sf, Dock.Bottom);
        left.Children.Add(sf);
        left.Children.Add(_kat);
        _ksuche.TextChanged += (_, _) => Ui.Guard(RefreshTiles);
        var lc = Ui.Card(left);
        lc.Padding = new Thickness(10);
        g.Children.Add(lc);
        // Kacheln
        var mid = new DockPanel();
        DockPanel.SetDock(_khinweis, Dock.Bottom);
        _khinweis.Margin = new Thickness(6, 8, 0, 0);
        mid.Children.Add(_khinweis);
        mid.Children.Add(Ui.Scroll(_tiles));
        Grid.SetColumn(mid, 2);
        g.Children.Add(mid);
        // Auswahl
        var right = new DockPanel();
        var summen = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        var btns = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -8, 8) };
        btns.Resources.Add(typeof(Button), new Style(typeof(Button), Ui.Style("BtnBase")) { Setters = { new Setter(Control.PaddingProperty, new Thickness(2, 8, 2, 8)), new Setter(Control.FontSizeProperty, 14.0), new Setter(FrameworkElement.MinWidthProperty, 0.0) } });
        btns.Children.Add(Ui.Btn("–", () => ChangeMenge(-1)));
        btns.Children.Add(Ui.Btn("+", () => ChangeMenge(1)));
        btns.Children.Add(Ui.Btn("Preis", EditPreis));
        btns.Children.Add(Ui.Btn("Löschen", RemovePos, "BtnDanger"));
        summen.Children.Add(btns);
        var ns = new DockPanel();
        var nsBtn = _noShowBtn = Ui.Btn("Übernehmen", ApplyNoShow, "BtnGold");
        nsBtn.MinHeight = 40; nsBtn.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(nsBtn, Dock.Right);
        ns.Children.Add(nsBtn);
        ns.Children.Add(_noShow);
        _noShowCard = new Border { Background = Ui.Brush("GoldSoft"), CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 10, 10, 10), Margin = new Thickness(0, 0, 0, 10), Child = ns };
        summen.Children.Add(_noShowCard);
        summen.Children.Add(_sumNetto);
        summen.Children.Add(_sumUst);
        summen.Children.Add(_sumBrutto);
        summen.Children.Add(_mu);
        _internLbl.FontWeight = FontWeights.SemiBold;
        _internLbl.Margin = new Thickness(0, 6, 0, 0);
        summen.Children.Add(_internLbl);
        _intern.Add(_internLbl);
        DockPanel.SetDock(summen, Dock.Bottom);
        right.Children.Add(summen);
        right.Children.Add(_pos);
        _pos.Drop += (_, e) => Ui.Guard(() => { if (e.Data.GetData(typeof(string)) is string s && s.StartsWith("L:")) AddLeistung(int.Parse(s[2..])); });
        var rc = Ui.Card(right, "Ihre Auswahl");
        rc.AllowDrop = true;
        rc.Drop += (_, e) => Ui.Guard(() => { if (e.Data.GetData(typeof(string)) is string s && s.StartsWith("L:")) AddLeistung(int.Parse(s[2..])); });
        Grid.SetColumn(rc, 4);
        g.Children.Add(rc);
        return g;
    }

    private void RefreshLeistungen() { RefreshTiles(); RefreshAuswahl(); }

    private void RefreshTiles()
    {
        Ensure(1);
        var tag = (_kat.SelectedItem as ListBoxItem)?.Tag as string ?? "S:";
        var such = _ksuche.Text.Trim();
        List<Row> rows;
        if (such.Length > 0) rows = Catalog.CatalogRows("", such);
        else if (tag == "S:") rows = Catalog.CatalogRows("", "", true);
        else if (tag == "A:") rows = Catalog.CatalogRows("");
        else if (tag.StartsWith("G:")) rows = Catalog.MenuKomponenten(tag[2..]);
        else rows = Catalog.CatalogRows(tag[2..]);
        var b2c = B2C;
        _tiles.Children.Clear();
        var pflegen = Security.Can("INTERN_SEHEN") && Security.Can("KATALOG_PFLEGEN");
        foreach (var r in rows) _tiles.Children.Add(Tile(r, b2c, pflegen));
        if (pflegen)
        {
            var kat = tag.StartsWith("K:") ? tag[2..] : tag.StartsWith("G:") ? "Speisen" : "";
            var gang = tag.StartsWith("G:") ? tag[2..] : "";
            var plus = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            plus.Children.Add(new TextBlock { Text = "＋", FontSize = 44, Foreground = Ui.Brush("Primary"), HorizontalAlignment = HorizontalAlignment.Center });
            plus.Children.Add(new TextBlock { Text = "Neuer Artikel", FontSize = 17, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
            plus.Children.Add(new TextBlock { Text = gang.Length > 0 ? gang : kat.Length > 0 ? kat : "in den Katalog aufnehmen", FontSize = 13, Foreground = Ui.Brush("InkSoft"), HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
            var neu = new Button { Content = plus, Style = Ui.Style("BtnGhost"), Width = 262, Height = 232, Margin = new Thickness(6, 4, 8, 12) };
            neu.Click += (_, _) => Ui.Guard(() => { if (new ArtikelDialog(0, kat, gang).ShowDialog() == true) RefreshTiles(); });
            _tiles.Children.Add(neu);
        }
        else if (rows.Count == 0) _tiles.Children.Add(Ui.Text("Keine Leistungen in dieser Auswahl.", "Hint"));
    }

    private FrameworkElement Tile(Row r, bool b2c, bool pflegen)
    {
        var id = r.I("ID");
        var uvp = r.N("UVP") > 0 ? r.N("UVP") : r.N("NettoVK");
        var preis = b2c ? Util.FmtEuro(Util.Round2(uvp * (1 + r.N("UStSatz") / 100))) : Util.FmtEuro(uvp) + " netto";
        var sp = new DockPanel();
        var add = Ui.Btn("＋  Hinzufügen", () => AddLeistung(id), "BtnPrimary");
        add.Margin = new Thickness(0, 10, 0, 0); add.MinHeight = 42;
        DockPanel.SetDock(add, Dock.Bottom);
        sp.Children.Add(add);
        var top = new StackPanel();
        var chips = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        chips.Children.Add(Ui.Chip(r.S("Gang").Length > 0 ? r.S("Gang") : r.S("Kategorie"), Ui.Brush("SurfaceAlt"), Ui.Brush("InkSoft")));
        if (r.S("Kost").Length > 0) { var c = Ui.Chip(r.S("Kost"), Ui.Brush("PrimarySoft"), Ui.Brush("PrimaryHover")); c.Margin = new Thickness(6, 0, 0, 0); chips.Children.Add(c); }
        if (pflegen)
        {
            var kopf = new DockPanel();
            var edit = new Button { Content = "Ändern", Style = Ui.Style("BtnGhost"), MinHeight = 30, MinWidth = 0, FontSize = 12.5, Padding = new Thickness(10, 2, 10, 2), Margin = new Thickness(0, -4, -6, 4) };
            edit.Click += (_, _) => Ui.Guard(() => { if (new ArtikelDialog(id).ShowDialog() == true) RefreshTiles(); });
            DockPanel.SetDock(edit, Dock.Right);
            kopf.Children.Add(edit);
            kopf.Children.Add(chips);
            top.Children.Add(kopf);
        }
        else top.Children.Add(chips);
        var name = Ui.Text(r.S("Bezeichnung"));
        name.FontSize = 16.5; name.FontWeight = FontWeights.SemiBold; name.MaxHeight = 46;
        top.Children.Add(name);
        var d = Ui.Text(r.S("Beschreibung"), "Hint");
        d.MaxHeight = 38; d.Margin = new Thickness(0, 3, 0, 6);
        top.Children.Add(d);
        var pr = new StackPanel { Orientation = Orientation.Horizontal };
        pr.Children.Add(new TextBlock { Text = preis, FontSize = 19, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("Primary") });
        pr.Children.Add(new TextBlock { Text = "  je " + r.S("Einheit"), FontSize = 13, Foreground = Ui.Brush("InkSoft"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 2) });
        top.Children.Add(pr);
        top.Children.Add(new TextBlock { Text = "unverbindliche Preisempfehlung", FontSize = 11.5, Foreground = Ui.Brush("InkMuted") });
        sp.Children.Add(top);
        var card = Ui.Card(sp);
        card.Width = 262; card.Height = 232; card.Margin = new Thickness(6, 4, 8, 12); card.Padding = new Thickness(16, 14, 16, 14);
        Point? start = null;
        card.PreviewMouseLeftButtonDown += (_, e) => start = e.GetPosition(null);
        card.PreviewMouseMove += (_, e) =>
        {
            if (start == null || e.LeftButton != MouseButtonState.Pressed) return;
            var diff = e.GetPosition(null) - start.Value;
            if (Math.Abs(diff.X) + Math.Abs(diff.Y) < 28) return;
            start = null;
            DragDrop.DoDragDrop(card, "L:" + id, DragDropEffects.Copy);
        };
        return card;
    }

    private void RefreshAuswahl()
    {
        Ensure(1);
        var v = Agreement.GetVorgang(Vid);
        var b2c = B2C;
        var sel = _pos.SelectedIndex;
        _pos.Items.Clear();
        foreach (var p in Catalog.Positions(Vid))
        {
            var einzel = p.N("EinzelNetto") * (1 - v.N("RabattProzent") / 100) * (b2c ? 1 + p.N("UStSatz") / 100 : 1);
            var info = Catalog.PreisInfo(p);
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var l = new StackPanel();
            l.Children.Add(new TextBlock { Text = p.S("Bezeichnung"), FontSize = 15, FontWeight = FontWeights.SemiBold });
            var menge = p.N("Menge");
            var z = $"{Util.FmtNum(menge, menge == Math.Floor(menge) ? 0 : 1)} × {Util.FmtEuro(einzel)}";
            var abw = info.N("Abweichung");
            if (Math.Abs(abw) >= 0.5) z += $"   ({(abw > 0 ? "+" : "")}{Util.FmtNum(abw, 0)} % zur Empfehlung)";
            l.Children.Add(new TextBlock { Text = z, FontSize = 13, Foreground = Math.Abs(abw) >= 0.5 ? Ui.Brush("Warn") : Ui.Brush("InkSoft") });
            g.Children.Add(l);
            var s = new TextBlock { Text = Util.FmtEuro(menge * einzel), FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(s, 1);
            g.Children.Add(s);
            _pos.Items.Add(new ListBoxItem { Content = g, Tag = p.I("ID") });
        }
        if (sel >= 0 && sel < _pos.Items.Count) _pos.SelectedIndex = sel;
        var t = Catalog.Totals(Vid);
        _sumNetto.Text = "Summe netto   " + Util.FmtEuro(t.N("Netto"));
        _sumUst.Text = "Umsatzsteuer   " + Util.FmtEuro(t.N("USt"));
        _sumBrutto.Text = Util.FmtEuro(t.N("Brutto"));
        _mu.Text = v.N("Mindestumsatz") > 0 ? $"Vereinbarter Mindestumsatz: {Util.FmtEuro(v.N("Mindestumsatz"))} netto" : "";
        var ns = Pricing.NoShowVorschlag(Vid);
        var aktuell = v.N("NoShowGebuehrPP");
        if (Setup.Hat("NOSHOW") && (ns.N("BetragPPNetto") > 0 || aktuell > 0))
        {
            _noShowCard!.Visibility = Visibility.Visible;
            var vorschlag = b2c ? ns.N("BetragPPBrutto") : ns.N("BetragPPNetto");
            if (_noShowBtn != null) _noShowBtn.Visibility = aktuell > 0 && Math.Abs(aktuell - ns.N("BetragPPNetto")) < 0.005 ? Visibility.Collapsed : Visibility.Visible;
            _noShow.Text = aktuell > 0 && Math.Abs(aktuell - ns.N("BetragPPNetto")) < 0.005
                ? $"No-Show-Gebühr vereinbart: {Util.FmtEuro(vorschlag)} je nicht erschienener Person"
                : $"Vorschlag No-Show-Gebühr: {Util.FmtEuro(vorschlag)} je nicht erschienener Person{(aktuell > 0 ? $" (derzeit {Util.FmtEuro(aktuell)} netto)" : "")}";
        }
        else _noShowCard!.Visibility = Visibility.Collapsed;
        if (Security.Can("INTERN_SEHEN") && Setup.Hat("KALKULATION") && t.N("Anzahl") > 0)
        {
            var c = Pricing.Calculate(Vid);
            var text = $"INTERN · {c.S("Bewertung")} · Deckungsbeitrag {Util.FmtEuro(c.N("DB3"))} = {Util.FmtPct(c.N("DBQuote"))} (Ziel {Util.FmtPct(c.N("ZielQuote"))})";
            if (c.S("Bewertung") != "RENTABEL")
            {
                var s = Pricing.Suggestions(Vid);
                text += $"\nEmpfehlung: Raummiete {Util.FmtEuro(s[0].N("Raummiete"))} oder Mindestumsatz {Util.FmtEuro(s[1].N("Mindestumsatz"))} (Reiter Kalkulation)";
            }
            if (c.S("Warnung").Length > 0) text += "\n" + c.S("Warnung");
            _internLbl.Text = text;
            _internLbl.Foreground = Ui.StufeBrush(c.S("Bewertung") == "RENTABEL" ? "GRUEN" : c.S("Bewertung") == "GRENZWERTIG" ? "ORANGE" : "ROT");
        }
        else _internLbl.Text = "";
        RefreshHeader();
    }

    public void AddLeistung(int id)
    {
        var h = Catalog.AddPosition(Vid, id);
        _khinweis.Text = h.Length > 0 ? h : "Hinzugefügt.";
        RefreshAuswahl();
    }

    private int SelPos() => Ui.SelKey(_pos) is int i ? i : throw new AppError("Bitte zuerst eine Position in der Auswahl antippen.");
    private void ChangeMenge(int delta) { var id = SelPos(); Catalog.SetMenge(id, Db.Get("tblPositionen", id)!.N("Menge") + delta); RefreshAuswahl(); }
    private void RemovePos() { Catalog.RemovePosition(SelPos()); RefreshAuswahl(); }
    private void EditPreis()
    {
        var id = SelPos();
        var d = new PriceDialog(Db.Get("tblPositionen", id)!, B2C);
        if (d.ShowDialog() == true) { Catalog.SetPreis(id, d.NettoWert); RefreshAuswahl(); }
    }
    public void ApplyNoShow() { Pricing.ApplyNoShow(Vid); RefreshAuswahl(); _khinweis.Text = "No-Show-Gebühr übernommen – sie erscheint als eigene Regelung im Vertrag."; }

    // ================================================================ 3 Kalkulation
    private readonly TextBox _kreport = new() { IsReadOnly = true, Style = Ui.Style("Area"), FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 13.5 };
    private readonly TextBox _kpolicy = new() { IsReadOnly = true, Style = Ui.Style("Area"), FontSize = 14 };
    private readonly TextBox _kgrund = new() { IsReadOnly = true, Style = Ui.Style("Area"), FontSize = 14 };
    private readonly TextBox _kempf = new() { IsReadOnly = true, Style = Ui.Style("Area"), FontSize = 14 };
    private readonly ListBox _ksug = new();
    private List<Row> _sug = new();

    private FrameworkElement BuildKalkulation()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star) });
        var l = new Grid();
        l.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
        l.RowDefinitions.Add(new RowDefinition { Height = new GridLength(14) });
        l.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
        l.Children.Add(Ui.Card(_kreport, "Interne Kalkulation"));
        var pc = Ui.Card(_kpolicy, "Richtlinien und Beratungsregeln");
        Grid.SetRow(pc, 2);
        l.Children.Add(pc);
        g.Children.Add(l);
        var r = new DockPanel();
        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 10) };
        btns.Children.Add(Ui.Btn("Empfehlung übernehmen", ApplySuggestion, "BtnPrimary"));
        btns.Children.Add(Ui.Btn("Rabatt genehmigen (GF)", () => { Policy.RabattGenehmigen(Vid); RefreshKalkulation(); }));
        _kempf.MinHeight = 120; _kempf.MaxHeight = 150;
        DockPanel.SetDock(_kempf, Dock.Bottom);
        r.Children.Add(_kempf);
        DockPanel.SetDock(btns, Dock.Bottom);
        r.Children.Add(btns);
        _kgrund.MinHeight = 120; _kgrund.MaxHeight = 150;
        DockPanel.SetDock(_kgrund, Dock.Bottom);
        r.Children.Add(_kgrund);
        r.Children.Add(_ksug);
        _ksug.SelectionChanged += (_, _) => { if (Ui.SelKey(_ksug) is int i) _kgrund.Text = _sug[i].S("Begruendung"); };
        var rc = Ui.Card(r, "Abrechnungsmodelle – unverbindliche Preisempfehlungen");
        Grid.SetColumn(rc, 2);
        g.Children.Add(rc);
        return g;
    }

    private void RefreshKalkulation()
    {
        Ensure(2);
        _kreport.Text = Pricing.Report(Vid);
        _kpolicy.Text = Policy.AsText(Vid) + "\n" + Rules.AsText(Vid);
        _sug = Pricing.Suggestions(Vid);
        _ksug.Items.Clear();
        for (var i = 0; i < _sug.Count; i++)
        {
            var s = _sug[i];
            var werte = new List<string>();
            if (s.N("Raummiete") > 0) werte.Add("Miete " + Util.FmtNum(s.N("Raummiete"), 0) + " €");
            if (s.N("Mindestumsatz") > 0) werte.Add("Mindestumsatz " + Util.FmtNum(s.N("Mindestumsatz"), 0) + " €");
            var w = string.Join(" / ", werte);
            if (s.N("PauschalePP") > 0) w = Util.FmtNum(s.N("PauschalePP"), 2) + " € p. P.";
            if (s.N("Machbar") != 1) w = "nicht empfohlen";
            _ksug.Items.Add(Ui.RowItem(i, (s.I("Modell").ToString(), 30, true), (s.S("Titel"), -5, true), (w, -4, false), ("DB " + Util.FmtPct(s.N("DBQuote")), 100, false)));
        }
        _kgrund.Text = "Modell antippen, um die wirtschaftliche Begründung anzuzeigen.";
        var e = Pricing.Empfehlungen(Vid);
        _kempf.Text = string.Join("\n", new[] { e.S("AnzahlungText"), e.S("VerlaengerungText"), e.S("PersonalText"), e.S("NoShowText"), e.S("UntergrenzeText") }.Where(x => x.Length > 0));
    }

    private void ApplySuggestion()
    {
        if (Ui.SelKey(_ksug) is not int i) throw new AppError("Bitte zuerst ein Abrechnungsmodell auswählen.");
        if (!Ui.Ask($"Modell »{_sug[i].S("Titel")}« in den Vorgang übernehmen? Vorhandene Raummieten werden ersetzt.")) return;
        Pricing.ApplySuggestion(Vid, _sug[i]);
        RefreshKalkulation();
        RefreshHeader();
    }

    // ================================================================ 4 Vertrag
    private readonly ComboBox _vver = new() { MinWidth = 340 };
    private readonly List<int> _vids = new();
    private readonly FlowDocumentScrollViewer _vdoc = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, IsToolBarVisible = false };
    private readonly ListBox _vfind = new();
    private readonly TextBox _vdetail = new() { IsReadOnly = true, Style = Ui.Style("Area"), FontSize = 14 };
    private readonly TextBlock _vimpact = new() { Foreground = Ui.Brush("Danger"), FontWeight = FontWeights.SemiBold, FontSize = 14, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private List<Row> _findings = new();
    public int Cid;

    private FrameworkElement BuildVertrag()
    {
        var root = new DockPanel();
        var bar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        _vver.Margin = new Thickness(0, 0, 10, 0);
        _vver.SelectionChanged += (_, _) => { if (!_loading && _vver.SelectedIndex >= 0) Ui.Guard(() => { Cid = _vids[_vver.SelectedIndex]; RefreshVertrag(false); }); };
        bar.Children.Add(_vver);
        bar.Children.Add(Ui.Btn("Speichern und prüfen", () => { SaveVersion(); if (Security.Can("INTERN_SEHEN")) RunCheck(); }, "BtnPrimary"));
        foreach (var (t, a) in new (string, Action)[] { ("Freigeben", Approve), ("Gegenprüfung", RunAdversarial) })
        {
            var b = Ui.Btn(t, a);
            _intern.Add(b);
            bar.Children.Add(b);
        }
        bar.Children.Add(Ui.Btn("PDF", () => { var c = Contract.GetContract(NeedVersion()); Open(c.N("Gesperrt") == 1 && c.S("PdfPfad").Length > 0 ? c.S("PdfPfad") : DocumentPdf.ExportPdf(Cid, false)); }));
        bar.Children.Add(Ui.Btn("Vergleichen", Compare));
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        DockPanel.SetDock(_vimpact, Dock.Top);
        root.Children.Add(_vimpact);
        _intern.Add(_vimpact);
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var paper = Ui.Card(_vdoc);
        paper.Padding = new Thickness(6);
        g.Children.Add(paper);
        var r = new DockPanel { Width = 470, Margin = new Thickness(16, 0, 0, 0) };
        _vdetail.MinHeight = 120; _vdetail.Height = 210;
        DockPanel.SetDock(_vdetail, Dock.Bottom);
        r.Children.Add(_vdetail);
        var rb = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 8) };
        rb.Children.Add(Ui.Btn("Erläuterung ein/aus", () => _vdetail.Visibility = _vdetail.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible));
        rb.Children.Add(Ui.Btn("Alle", () => ShowReport("VALIDIERUNG")));
        rb.Children.Add(Ui.Btn("Gegenprüfung", () => ShowReport("GEGENPRUEFUNG")));
        DockPanel.SetDock(rb, Dock.Bottom);
        r.Children.Add(rb);
        r.Children.Add(_vfind);
        _vfind.SelectionChanged += (_, _) => Ui.Guard(ShowFinding);
        var rc = Ui.Card(r, "Prüfergebnis");
        Grid.SetColumn(rc, 1);
        rc.Margin = new Thickness(16, 0, 0, 0);
        r.Margin = new Thickness(0);
        g.Children.Add(rc);
        _intern.Add(rc);
        root.Children.Add(g);
        return root;
    }

    private void RefreshVertrag(bool neuLaden)
    {
        Ensure(3);
        if (neuLaden)
        {
            _loading = true;
            _vver.Items.Clear(); _vids.Clear();
            _vver.Items.Add("Live-Vorschau (aktueller Stand der Absprache)"); _vids.Add(0);
            foreach (var c in Db.Find("tblVertraege", new Row { ["VorgangID"] = Vid }, "Version"))
            {
                _vver.Items.Add($"Version {c.I("Version")} – {c.S("Art")} – {c.S("Status")}");
                _vids.Add(c.I("ID"));
            }
            var i = _vids.IndexOf(Cid);
            _vver.SelectedIndex = i >= 0 ? i : 0;
            Cid = _vids[_vver.SelectedIndex];
            _loading = false;
        }
        _vdoc.Document = DocumentView.Build(DocumentPdf.Build(Cid, Cid > 0 && Contract.IsLocked(Cid), Cid > 0 ? null : Vid));
        var impact = Contract.ChangeImpact(Vid);
        _vimpact.Text = impact.Count > 0 ? $"Die Absprache weicht von der letzten Vertragsversion ab ({impact.Count} Bestandteile) – bitte neue Version bzw. Nachtrag speichern." : "";
        _findings = Cid > 0 ? LegalCheck.Findings(Cid, "VALIDIERUNG") : new();
        _vfind.Items.Clear();
        for (var i = 0; i < _findings.Count; i++)
        {
            var f = _findings[i];
            var nr = f.I("KlauselNr");
            var g = new DockPanel();
            var chip = Ui.Chip(Ui.StufeText(f.S("Stufe")), Ui.StufeBrush(f.S("Stufe")));
            chip.Width = 74; chip.Margin = new Thickness(0, 0, 10, 0);
            g.Children.Add(chip);
            g.Children.Add(new TextBlock { Text = (nr is > 0 and < 900 ? $"§ {nr}  " : "") + f.S("Titel"), FontSize = 14.5, VerticalAlignment = VerticalAlignment.Center });
            _vfind.Items.Add(new ListBoxItem { Content = g, Tag = i, Padding = new Thickness(10, 8, 10, 8) });
        }
        _vdetail.Text = Cid == 0 ? "Live-Vorschau: Zum Prüfen bitte zuerst eine Version speichern.\n\n" + LegalCheck.DISCLAIMER
            : _findings.Count == 0 ? "Diese Version wurde noch nicht geprüft."
            : $"Gesamtergebnis: {Ui.StufeText(LegalCheck.WorstLevel(Cid))}\nFeststellung antippen für Begründung, Rechtsgrundlage, Angriffspunkte und Verbesserungsvorschlag.\n\n{LegalCheck.DISCLAIMER}";
    }

    private void ShowFinding()
    {
        if (Ui.SelKey(_vfind) is not int i) return;
        var f = _findings[i];
        var s = $"[{Ui.StufeText(f.S("Stufe"))}] {f.S("Titel")}\n\nBegründung: {f.S("Begruendung")}\nRechtsgrundlage: {f.S("Rechtsgrundlage")}\n";
        foreach (var (t, feld) in new[] { ("Angriffspunkte", "Angriffspunkte"), ("Verbesserung", "Vorschlag"), ("Alternative Formulierung", "Alternative") })
            if (f.S(feld).Length > 0) s += $"{t}: {f.S(feld)}\n";
        s += $"Prüfdatum: {Util.FmtDate(f["Pruefdatum"])}\nVerifizierungsstatus: {f.S("Verifizierung")}\n";
        var k = Contract.StoredClauses(Cid).FirstOrDefault(x => x.I("Nr") == f.I("KlauselNr"));
        if (k != null)
        {
            var lib = Db.Find("tblKlauseln", new Row { ["KlauselKey"] = k.S("KlauselKey") }).LastOrDefault();
            if (lib != null) s += $"\nErläuterung zur Klausel ({k.S("KlauselKey")}): {lib.S("Erlaeuterung")}\n";
        }
        _vdetail.Visibility = Visibility.Visible;
        _vdetail.Text = s + "\n" + LegalCheck.DISCLAIMER;
    }

    private void ShowReport(string instanz)
    {
        if (Cid == 0) return;
        _vdetail.Visibility = Visibility.Visible;
        var t = LegalCheck.Report(Cid, instanz);
        _vdetail.Text = t.Length > 0 ? t : "Noch nicht durchgeführt.";
    }

    private int NeedVersion() => Cid > 0 ? Cid : throw new AppError("Bitte zuerst eine gespeicherte Version auswählen (oder »Version speichern«).");

    public void SaveVersion()
    {
        if (Security.Can("INTERN_SEHEN") && Policy.HasBlocker(Vid))
            Ui.Info("Hinweis: Es bestehen Verstöße gegen Unternehmensrichtlinien oder Beratungsregeln (siehe Reiter Kalkulation). Die Version wird gespeichert, die Freigabe ist jedoch eingeschränkt.\n\n" + Policy.AsText(Vid));
        Cid = Contract.CreateDraft(Vid);
        RefreshVertrag(true);
        RefreshHeader();
    }

    public void RunCheck()
    {
        var s = LegalCheck.Run(NeedVersion());
        RefreshVertrag(true);
        Ui.Info($"Prüfung abgeschlossen. Gesamtergebnis: {Ui.StufeText(s)}\n\n{LegalCheck.DISCLAIMER}");
    }

    private void RunAdversarial()
    {
        var n = Adversarial.Run(NeedVersion());
        RefreshVertrag(true);
        if (!Ui.TestMode)
            new TextDialog($"Gegenprüfung ({n} Angriffspunkte) und Verbesserungsvorschläge", "ANGRIFFSPUNKTE AUS SICHT DER GEGENSEITE\n\n" + LegalCheck.Report(Cid, "GEGENPRUEFUNG") +
                           "\n\nRECHTLICH ZULÄSSIGE VERBESSERUNGEN (ZWEITE INSTANZ)\n\n" + LegalCheck.Report(Cid, "VERBESSERUNG")).ShowDialog();
    }

    public void Approve()
    {
        var cid = NeedVersion();
        if (!LegalCheck.HasRun(cid)) LegalCheck.Run(cid);
        var s = LegalCheck.WorstLevel(cid);
        var hinweis = "";
        if (LegalCheck.Rank(s) >= 3 || Policy.HasBlocker(Vid))
        {
            hinweis = Ui.Input("Freigabe mit Risiko", $"Prüfergebnis: {Ui.StufeText(s)}{(Policy.HasBlocker(Vid) ? " / Richtlinienverstöße" : "")}. Bitte die Begründung der Freigabe dokumentieren (z. B. anwaltliche Freigabe, Entscheidung der Geschäftsführung):");
            if (hinweis.Length == 0) return;
        }
        Contract.Approve(cid, hinweis);
        RefreshVertrag(true);
        RefreshHeader();
        Ui.Info("Version freigegeben. Der Vertrag kann jetzt im Reiter »Abschluss« unterzeichnet werden.");
    }

    private void Compare()
    {
        if (Cid == 0)
        {
            if (Contract.LatestContractId(Vid) == 0) throw new AppError("Es gibt noch keine gespeicherte Version zum Vergleichen.");
            new TextDialog("Vergleich: letzte Version → aktueller Stand", Contract.DiffAsText(Contract.ChangeImpact(Vid))).ShowDialog();
            return;
        }
        var i = _vids.IndexOf(Cid);
        if (i <= 1) throw new AppError("Zu dieser Version gibt es keine Vorgängerversion.");
        new TextDialog("Vergleich mit der Vorgängerversion", Contract.DiffAsText(Contract.DiffVersions(_vids[i - 1], Cid))).ShowDialog();
    }

    private static void Open(string pfad)
    {
        if (string.IsNullOrEmpty(pfad) || !System.IO.File.Exists(pfad)) throw new AppError("Datei nicht gefunden: " + pfad);
        if (Ui.TestMode) return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pfad) { UseShellExecute = true });
    }

    // ================================================================ 5 Vorgangsakte
    private readonly ListBox _jlist = new(), _dlist = new(), _zlist = new();
    private readonly TextBox _jdetail = new() { IsReadOnly = true, Style = Ui.Style("Area"), FontSize = 14 };
    private readonly TextBox _dsuche = new();

    private FrameworkElement BuildAkte()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        var l = new DockPanel();
        var b = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (var typ in new[] { "Telefonat", "E-Mail", "Gesprächsnotiz", "Aushandlung", "Bestätigung" })
        {
            var bt = Ui.Btn("+ " + typ, () => { if (new NoteDialog(Vid, typ).ShowDialog() == true) RefreshAkte(); });
            bt.Margin = new Thickness(0, 0, 8, 8);
            b.Children.Add(bt);
        }
        var st = Ui.Btn("Stornierung erfassen", Storno, "BtnDanger"); st.Margin = new Thickness(0, 0, 8, 8); b.Children.Add(st);
        var ex = Ui.Btn("Akte exportieren", () => { Open(DocumentPdf.ExportAkte(Vid)); RefreshAkte(); }); ex.Margin = new Thickness(0, 0, 8, 8); b.Children.Add(ex);
        DockPanel.SetDock(b, Dock.Bottom);
        l.Children.Add(b);
        _jdetail.MinHeight = 120; _jdetail.MaxHeight = 160;
        DockPanel.SetDock(_jdetail, Dock.Bottom);
        l.Children.Add(_jdetail);
        l.Children.Add(_jlist);
        _jlist.SelectionChanged += (_, _) =>
        {
            if (Ui.SelKey(_jlist) is int id) { var x = Db.Get("tblJournal", id)!; _jdetail.Text = $"{x.S("Typ")} · {x.S("Benutzer")} · {x.S("Zeit")}\n{x.S("Betreff")}\n\n{x.S("Inhalt")}"; }
        };
        g.Children.Add(Ui.Card(l, "Verlauf"));
        var r = new Grid();
        r.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3, GridUnitType.Star) });
        r.RowDefinitions.Add(new RowDefinition { Height = new GridLength(14) });
        r.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2, GridUnitType.Star) });
        var d = new DockPanel();
        var dh = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var ob = Ui.Btn("Öffnen", () => { if (Ui.SelKey(_dlist) is string p) Open(p); }, "BtnPrimary");
        ob.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(ob, Dock.Right);
        dh.Children.Add(ob);
        dh.Children.Add(_dsuche);
        _dsuche.TextChanged += (_, _) => Ui.Guard(RefreshAkte);
        DockPanel.SetDock(dh, Dock.Top);
        d.Children.Add(dh);
        d.Children.Add(_dlist);
        r.Children.Add(Ui.Card(d, "Dokumente"));
        var z = new DockPanel();
        var zb = Ui.Btn("Zahlung als erhalten buchen", () => { if (Ui.SelKey(_zlist) is int id) { Agreement.ZahlungErhalten(id, DateTime.Today); RefreshAkte(); } });
        zb.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(zb, Dock.Bottom);
        z.Children.Add(zb);
        z.Children.Add(_zlist);
        var zc = Ui.Card(z, "Zahlungen");
        Grid.SetRow(zc, 2);
        r.Children.Add(zc);
        Grid.SetColumn(r, 2);
        g.Children.Add(r);
        return g;
    }

    private void RefreshAkte()
    {
        Ensure(4);
        _jlist.Items.Clear();
        foreach (var x in Enumerable.Reverse(Db.Find("tblJournal", new Row { ["VorgangID"] = Vid })))
            _jlist.Items.Add(Ui.RowItem(x.I("ID"), (x.S("Zeit"), 160, false), (x.S("Typ"), 130, true), ((x.N("Vertragsrelevant") == 1 ? "● " : "") + x.S("Betreff"), -1, false)));
        _dlist.Items.Clear();
        foreach (var p in Paths.ListFiles(Vid, _dsuche.Text.Trim())) _dlist.Items.Add(Ui.RowItem(p, (System.IO.Path.GetFileName(p), -1, false)));
        _zlist.Items.Clear();
        foreach (var x in Db.Find("tblZahlungen", new Row { ["VorgangID"] = Vid }))
            _zlist.Items.Add(Ui.RowItem(x.I("ID"), ($"{x.S("Art")}  {Util.FmtEuro(x.N("Betrag"))}  fällig {Util.FmtDate(x["FaelligAm"])}  {x.S("Status")} {Util.FmtDate(x["ErhaltenAm"])}", -1, false)));
    }

    private void Storno()
    {
        if (!Ui.Ask("Stornierung für diesen Vorgang erfassen? Als Zugangsdatum wird das heutige Datum dokumentiert.")) return;
        var grund = Ui.Input("Stornierung", "Grund / Erklärung des Auftraggebers (optional):");
        var text = Agreement.Stornieren(Vid, grund, DateTime.Today);
        DocumentPdf.ExportAkte(Vid);
        RefreshAkte();
        RefreshHeader();
        Ui.Info(text);
    }

    // ================================================================ 6 Abschluss
    private readonly TextBox _astatus = new() { IsReadOnly = true, Style = Ui.Style("Area"), FontSize = 14.5 };
    private readonly CheckBox _abest = new() { Content = "Der Auftraggeber hat den Vertrag vollständig gelesen und bestätigt den Inhalt ausdrücklich." };

    private static Border Step(string nr, string titel, UIElement body)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(58) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.Children.Add(new Border { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), Background = Ui.Brush("Side"), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left,
            Child = new TextBlock { Text = nr, Foreground = Brushes.White, FontSize = 18, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } });
        var sp = new StackPanel();
        var t = Ui.Text(titel, "H2");
        t.FontSize = 17;
        sp.Children.Add(t);
        sp.Children.Add(body);
        Grid.SetColumn(sp, 1);
        g.Children.Add(sp);
        var c = Ui.Card(g);
        c.Margin = new Thickness(0, 0, 0, 12);
        c.Padding = new Thickness(18, 14, 18, 14);
        return c;
    }

    private FrameworkElement BuildAbschluss()
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        var steps = new StackPanel();
        steps.Children.Add(Step("1", "Vertrag gemeinsam lesen", Row(Ui.Btn("Vertragsvorschau (PDF) öffnen", APdf))));
        _abest.Click += (_, _) => Ui.Guard(ABestaetigt);
        steps.Children.Add(Step("2", "Inhalt bestätigen", _abest));
        steps.Children.Add(Step("3", "Unterschreiben", Row(Ui.Btn("Unterschrift Auftraggeber", () => ASign("KUNDE"), "BtnPrimary"), Ui.Btn("Unterschrift Unternehmen", () => ASign("FIRMA"), "BtnPrimary"))));
        steps.Children.Add(Step("4", "Abschließen", Row(Ui.Btn("Vertrag abschließen – finale PDF mit Prüfwert", AFinal, "BtnGold"))));
        steps.Children.Add(Step("5", "Versenden", Row(Ui.Btn("Vertrag per E-Mail senden", AMail), Ui.Btn("Anzahlung anfordern", () => MailTo("ANZAHLUNG_ANFORDERUNG", Latest(), "")), Ui.Btn("Erinnerung", () => MailTo("ERINNERUNG_UNTERSCHRIFT", Latest(), "")))));
        g.Children.Add(Ui.Scroll(steps));
        var r = new DockPanel();
        var hint = Ui.Text("Die Unterschrift auf dem Display ist eine einfache elektronische Signatur. Sie ist keine qualifizierte elektronische Signatur und ersetzt nicht die gesetzliche Schriftform. Zur Beweissicherung wird die Vertragskopie mit Prüfwert unmittelbar per E-Mail versendet.", "Hint");
        hint.Margin = new Thickness(0, 10, 0, 0);
        DockPanel.SetDock(hint, Dock.Bottom);
        r.Children.Add(hint);
        var b = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        b.Children.Add(Ui.Btn("Unterzeichnete PDF öffnen", () => Open(Contract.GetContract(Signed()).S("PdfPfad"))));
        b.Children.Add(Ui.Btn("Integrität prüfen", () => Ui.Info(Contract.VerifyIntegrity(Signed()) + "\n\nHinweis: Der Referenzwert liegt in der Datenbank und in der Begleitdatei *.sha256.txt. Für einen belastbaren Nachweis sollte er zusätzlich extern aufbewahrt werden (z. B. in der an den Kunden gesendeten E-Mail).")));
        DockPanel.SetDock(b, Dock.Bottom);
        r.Children.Add(b);
        r.Children.Add(_astatus);
        var rc = Ui.Card(r, "Stand");
        Grid.SetColumn(rc, 2);
        g.Children.Add(rc);
        return g;

        static WrapPanel Row(params Button[] bs) { var w = new WrapPanel(); foreach (var x in bs) { x.Margin = new Thickness(0, 0, 8, 6); w.Children.Add(x); } return w; }
    }

    private int Latest() { var c = Contract.LatestContractId(Vid); return c > 0 ? c : throw new AppError("Es ist noch keine Vertragsversion gespeichert (Reiter »Vertrag«)."); }
    private int Signed() { var c = Contract.SignedContractId(Vid); return c > 0 ? c : throw new AppError("Es liegt noch kein unterzeichneter Vertrag vor."); }

    private void RefreshAbschluss()
    {
        Ensure(5);
        var cid = Contract.LatestContractId(Vid);
        if (cid == 0)
        {
            _astatus.Text = "Es ist noch keine Vertragsversion gespeichert.\nBitte im Reiter »Vertrag« eine Version speichern, prüfen und freigeben.";
            _abest.IsChecked = false;
            return;
        }
        var c = Contract.GetContract(cid);
        var s = $"{c.S("Art")} – Version {c.I("Version")}\nStatus: {c.S("Status")}{(c.N("Gesperrt") == 1 ? "  (gesperrt – Änderungen nur per Nachtrag)" : "")}\nErstellt: {Util.FmtDate(c["ErstelltAm"])} von {c.S("ErstelltVon")}\n";
        if (Security.Can("INTERN_SEHEN")) s += LegalCheck.HasRun(cid) ? $"Prüfergebnis: {Ui.StufeText(LegalCheck.WorstLevel(cid))}\n" : "Prüfung: noch nicht durchgeführt\n";
        s += $"Freigabe: {(c.S("FreigabeVon").Length > 0 ? $"{c.S("FreigabeVon")} am {Util.FmtDate(c["FreigabeAm"])}" : "ausstehend")}\n";
        s += $"Inhalt bestätigt: {(c.N("Bestaetigt") == 1 ? "ja" : "nein")}\n";
        s += $"Unterschrift Auftraggeber: {(c.S("SigKundeAm").Length > 0 ? $"{c.S("SigKundeName")}, {c.S("SigKundeAm")}" : "ausstehend")}\n";
        s += $"Unterschrift Unternehmen: {(c.S("SigFirmaAm").Length > 0 ? $"{c.S("SigFirmaName")}, {c.S("SigFirmaAm")}" : "ausstehend")}\n";
        s += $"Signaturart: einfache elektronische Signatur\n\nPrüfwert Vertragstext (SHA-256):\n{c.S("TextHash")}\n";
        if (c.S("PdfHash").Length > 0) s += $"\nAbgeschlossen: {c.S("AbgeschlossenAm")}\nPrüfwert PDF (SHA-256):\n{c.S("PdfHash")}\n{c.S("PdfPfad")}";
        _astatus.Text = s;
        _abest.IsChecked = c.N("Bestaetigt") == 1;
    }

    private void APdf() { var cid = Latest(); var c = Contract.GetContract(cid); Open(c.N("Gesperrt") == 1 ? c.S("PdfPfad") : DocumentPdf.ExportPdf(cid, false)); }

    public void ABestaetigt()
    {
        try
        {
            var cid = Latest();
            if (Contract.GetContract(cid).S("Status") is not ("Freigegeben" or "Versendet")) throw new AppError("Die Vertragsversion muss zuerst geprüft und freigegeben werden (Reiter »Vertrag«).");
            Contract.SetBestaetigt(cid, _abest.IsChecked == true);
        }
        finally { RefreshAbschluss(); }
    }
    public void SetBestaetigt(bool wert) { _abest.IsChecked = wert; ABestaetigt(); }

    private void ASign(string rolle)
    {
        var cid = Latest();
        Contract.AssertEditable(cid);
        if (rolle == "KUNDE" && Contract.GetContract(cid).N("Bestaetigt") != 1) throw new AppError("Bitte zuerst die ausdrückliche Bestätigung des Vertragsinhalts durch den Auftraggeber einholen (Schritt 2).");
        if (new SignatureDialog(cid, rolle).ShowDialog() == true) RefreshAbschluss();
    }

    public void AFinal()
    {
        var cid = Latest();
        if (!Ui.Ask("Vertrag jetzt abschließen? Die unterzeichnete Version wird als PDF gespeichert und gesperrt; spätere Änderungen sind nur über einen Nachtrag möglich.")) return;
        var pfad = DocumentPdf.FinalizeSigned(cid);
        RefreshAbschluss();
        RefreshHeader();
        try { Backup.BackupNow(true); } catch { /* Sicherung ist nicht kritisch fuer den Abschluss */ }
        if (!Ui.TestMode && Ui.Ask($"Vertrag abgeschlossen.\n{pfad}\n\nJetzt per E-Mail an den Kunden senden?")) MailTo("VERTRAG_UNTERZEICHNET", cid, pfad);
    }

    private void MailTo(string vorlage, int cid, string anhang)
    {
        if (Ui.TestMode) return;
        new MailDialog(Vid, cid, vorlage, anhang).ShowDialog();
        RefreshAbschluss();
    }

    private void AMail()
    {
        var cid = Latest();
        var c = Contract.GetContract(cid);
        if (c.N("Gesperrt") == 1) MailTo("VERTRAG_UNTERZEICHNET", cid, c.S("PdfPfad"));
        else MailTo("VERTRAG_ENTWURF", cid, DocumentPdf.ExportPdf(cid, false));
    }
}
