using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using AVTool.App.Dialogs;
using AVTool.Core;

namespace AVTool.App.Views;

/// <summary>Einfache Artikelverwaltung: links Bereich antippen, rechts Artikel antippen (aendern) oder neuen Artikel anlegen.</summary>
public class ArtikelPage : UserControl
{
    private readonly ListBox _bereiche = new();
    private readonly ListBox _liste = new();
    private readonly TextBlock _titel = Ui.Text("", "H2");
    private string _kat = "";
    private bool _fuellen;
    public int Count => _liste.Items.Cast<ListBoxItem>().Count(i => i.IsEnabled);

    public ArtikelPage()
    {
        var root = new DockPanel { Margin = new Thickness(28, 24, 28, 22) };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var neu = Ui.Btn("＋  Neuer Artikel", () => Bearbeiten(0), "BtnPrimary", 220);
        DockPanel.SetDock(neu, Dock.Right);
        head.Children.Add(neu);
        var hl = new StackPanel();
        hl.Children.Add(Ui.Text("Artikel & Preise", "H1"));
        hl.Children.Add(Ui.Text("Links den Bereich antippen. Einen Artikel antippen, um ihn zu ändern – oder »Neuer Artikel«.", "Hint"));
        head.Children.Add(hl);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var lc = Ui.Card(_bereiche, "Bereiche");
        g.Children.Add(lc);
        var right = new DockPanel();
        DockPanel.SetDock(_titel, Dock.Top);
        right.Children.Add(_titel);
        right.Children.Add(_liste);
        var rc = Ui.Card(right);
        Grid.SetColumn(rc, 2);
        g.Children.Add(rc);
        root.Children.Add(g);
        Content = root;

        _bereiche.SelectionChanged += (_, _) => { if (!_fuellen && _bereiche.SelectedItem is ListBoxItem it) Ui.Guard(() => { _kat = (string)it.Tag; FillListe(); }); };
        _liste.SelectionChanged += (_, _) =>
        {
            if (_fuellen || _liste.SelectedItem is not ListBoxItem it) return;
            var id = (int)it.Tag;
            _liste.SelectedIndex = -1;
            Ui.Guard(() => Bearbeiten(id));
        };
        Fill();
    }

    private void Fill()
    {
        _fuellen = true;
        var alle = Db.AllRows("tblKatalog", "ID");
        _bereiche.Items.Clear();
        void B(string text, string tag, int n)
        {
            var dp = new DockPanel();
            var c = new TextBlock { Text = n.ToString(), Foreground = Ui.Brush("InkMuted"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(c, Dock.Right);
            dp.Children.Add(c);
            dp.Children.Add(new TextBlock { Text = text, FontSize = 15.5, TextTrimming = TextTrimming.CharacterEllipsis });
            _bereiche.Items.Add(new ListBoxItem { Content = dp, Tag = tag, HorizontalContentAlignment = HorizontalAlignment.Stretch, IsSelected = tag == _kat });
        }
        B("Alle Artikel", "", alle.Count);
        foreach (var k in Setup.Kategorien()) B(k, k, alle.Count(r => r.S("Kategorie") == k));
        _fuellen = false;
        FillListe();
    }

    private void FillListe()
    {
        _fuellen = true;
        _titel.Text = _kat.Length == 0 ? "Alle Artikel" : _kat;
        _liste.Items.Clear();
        foreach (var r in Db.AllRows("tblKatalog", "ID").Where(r => _kat.Length == 0 || r.S("Kategorie") == _kat).OrderBy(r => r.N("Aktiv") == 1 ? 0 : 1))
        {
            var aktiv = r.N("Aktiv") == 1;
            var g = new Grid { Opacity = aktiv ? 1 : 0.5 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(125) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
            var l = new StackPanel();
            l.Children.Add(new TextBlock { Text = r.S("Bezeichnung") + (r.N("Schnellwahl") == 1 ? "  ★" : "") + (aktiv ? "" : "  (nicht aktiv)"), FontSize = 16, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            var unter = string.Join(" · ", new[] { _kat.Length == 0 ? r.S("Kategorie") : "", r.S("Gang"), r.S("Kost"), r.S("Beschreibung") }.Where(x => x.Length > 0));
            l.Children.Add(new TextBlock { Text = unter, FontSize = 13, Foreground = Ui.Brush("InkSoft"), TextTrimming = TextTrimming.CharacterEllipsis });
            g.Children.Add(l);
            var p = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(new TextBlock { Text = Util.FmtEuro(Util.Round2(r.N("NettoVK") * (1 + r.N("UStSatz") / 100))), FontSize = 17, FontWeight = FontWeights.SemiBold, Foreground = Ui.Brush("Primary"), HorizontalAlignment = HorizontalAlignment.Right });
            p.Children.Add(new TextBlock { Text = Util.FmtEuro(r.N("NettoVK")) + " netto", FontSize = 12.5, Foreground = Ui.Brush("InkMuted"), HorizontalAlignment = HorizontalAlignment.Right });
            Grid.SetColumn(p, 1);
            g.Children.Add(p);
            var e = new TextBlock { Text = "je " + r.S("Einheit"), FontSize = 13.5, Foreground = Ui.Brush("InkSoft"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
            Grid.SetColumn(e, 2);
            g.Children.Add(e);
            _liste.Items.Add(new ListBoxItem { Content = g, Tag = r.I("ID"), HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(12, 9, 12, 9) });
        }
        if (_liste.Items.Count == 0)
            _liste.Items.Add(new ListBoxItem { IsEnabled = false, Content = Ui.Text(_kat.Length == 0 ? "Noch keine Artikel. Tippen Sie oben rechts auf »＋ Neuer Artikel«." : "In diesem Bereich gibt es noch keine Artikel. Tippen Sie auf »＋ Neuer Artikel«.", "Hint"), Padding = new Thickness(12, 16, 12, 16) });
        _fuellen = false;
    }

    public void Bearbeiten(int id)
    {
        Security.Require("KATALOG_PFLEGEN");
        if (id == 0 && Setup.Kategorien().Count == 0) throw new AppError("Bitte zuerst unter Einstellungen > »Was rechne ich ab?« antippen, was Sie anbieten.");
        if (new ArtikelDialog(id, _kat).ShowDialog() == true) Fill();
    }
}

/// <summary>Artikel anlegen oder aendern - wenige Felder, Preise und Mengen ohne Tastatur.</summary>
public class ArtikelDialog : DialogBase
{
    private readonly Row _r;
    private readonly TextBox _name = new(), _beschr = new();
    private readonly ComboBox _kat = Ui.Combo(Setup.Kategorien()), _gang = Ui.Combo(new[] { "" }.Concat(Catalog.Gaenge));
    private readonly NumField _preis = new() { Titel = "Preis in Euro", Einheit = "€" }, _kosten = new() { Titel = "Eigene Kosten je Einheit in Euro", Einheit = "€" };
    private readonly ChoiceGroup _art = new(("B", "inkl. MwSt."), ("N", "netto"));
    private readonly ChoiceGroup _ust = new(("7", "7 %"), ("19", "19 %"), ("0", "0 %"));
    private readonly ChoiceGroup _einheit = Setup.Hat("STUNDEN")
        ? new(("Person", "Person"), ("Stück", "Stück"), ("Stunde", "Stunde"), ("Pauschal", "Pauschal"))
        : new(("Person", "Person"), ("Stück", "Stück"), ("Pauschal", "Pauschal"));
    private readonly ChoiceGroup _kost = new(("", "normal"), ("vegetarisch", "vegetarisch"), ("vegan", "vegan"));
    private readonly CheckBox _schnell = new() { Content = "In der Schnellwahl zeigen" }, _aktiv = new() { Content = "Aktiv (wird angeboten)" };
    private readonly Stepper _mind = new() { Titel = "Mindestmenge" };
    private readonly TextBlock _info = Ui.Text("", "Hint");
    private readonly WrapPanel _speise = new(), _mehr = new() { Visibility = Visibility.Collapsed };

    public ArtikelDialog(int id, string kategorie = "", string gang = "") : base(id == 0 ? "Neuer Artikel" : "Artikel ändern", 900)
    {
        _r = id == 0
            ? new Row { ["Kategorie"] = kategorie.Length > 0 ? kategorie : Setup.Kategorien().FirstOrDefault() ?? "Speisen", ["Gang"] = gang, ["UStSatz"] = 19.0, ["Einheit"] = "Person", ["Aktiv"] = 1, ["Mindestmenge"] = 1, ["Mindestmarge"] = Db.CfgN("POL_MIN_MARGE") }
            : Catalog.GetItem(id);
        var sp = new StackPanel();
        var p = new WrapPanel();
        p.Children.Add(Ui.Field("Bezeichnung", _name, 520));
        p.Children.Add(Ui.Field("Bereich", _kat, 340));
        sp.Children.Add(p);
        p = new WrapPanel();
        p.Children.Add(Ui.Field("Preis", _preis, 180));
        p.Children.Add(Ui.Field("Preis ist", _art, 270));
        p.Children.Add(Ui.Field("Mehrwertsteuer", _ust, 400));
        sp.Children.Add(p);
        _info.Margin = new Thickness(0, -8, 0, 10);
        sp.Children.Add(_info);
        sp.Children.Add(Ui.Field("Abrechnung je", _einheit));
        _speise.Children.Add(Ui.Field("Gang (für die Menüauswahl)", _gang, 300));
        _speise.Children.Add(Ui.Field("Kostform", _kost, 440));
        sp.Children.Add(_speise);
        sp.Children.Add(Ui.Field("Beschreibung (erscheint im Vertrag)", _beschr, 874));
        var sw = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
        _schnell.Margin = new Thickness(0, 0, 30, 0);
        sw.Children.Add(_schnell); sw.Children.Add(_aktiv);
        sp.Children.Add(sw);
        if (Setup.Hat("KALKULATION")) _mehr.Children.Add(Ui.Field("Eigene Kosten je Einheit (intern)", _kosten, 300));
        _mehr.Children.Add(Ui.Field("Mindestmenge", _mind, 230));
        _mehr.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(_mehr);
        SetBody(sp);

        _name.Text = _r.S("Bezeichnung");
        _beschr.Text = _r.S("Beschreibung");
        if (!_kat.Items.Contains(_r.S("Kategorie"))) _kat.Items.Add(_r.S("Kategorie"));
        Ui.SetCombo(_kat, _r.S("Kategorie"));
        Ui.SetCombo(_gang, _r.S("Gang"));
        var ust = _r.N("UStSatz");
        _ust.Value = ust == 7 ? "7" : ust == 0 ? "0" : "19";
        _art.Value = "B";
        _preis.Value = Util.Round2(_r.N("NettoVK") * (1 + ust / 100));
        _einheit.Value = Util.Nz(_r.S("Einheit"), "Person");
        if (_einheit.Value.Length == 0) _einheit.Value = "Pauschal";
        _kost.Value = _r.S("Kost");
        _schnell.IsChecked = _r.N("Schnellwahl") == 1;
        _aktiv.IsChecked = _r.N("Aktiv") == 1;
        _kosten.Value = _r.N("Selbstkosten");
        _mind.Value = Math.Max(1, _r.I("Mindestmenge"));

        _kat.SelectionChanged += (_, _) => Zeigen();
        // _netto ist massgeblich; es aendert sich nur, wenn Preis oder Steuersatz wirklich geaendert werden (kein Rundungsdrift beim blossen Oeffnen).
        _netto = _r.N("NettoVK");
        _preis.Changed += () => { _netto = _art.Value == "B" ? Math.Round(_preis.Value / Faktor, 4) : _preis.Value; Zeigen(); };
        _ust.Changed += () => { if (_art.Value == "B") _netto = Math.Round(_preis.Value / Faktor, 4); Zeigen(); };
        _art.Changed += () => { _preis.Value = Util.Round2(_art.Value == "B" ? _netto * Faktor : _netto); Zeigen(); };
        Zeigen();
        Buttons.Children.Add(Ui.Btn("Weitere Angaben", () => _mehr.Visibility = _mehr.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible, "BtnGhost", 170));
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 130));
        Buttons.Children.Add(Ui.Btn("Speichern", Save, "BtnPrimary", 190));
    }

    private double _netto;
    private double Faktor => 1 + Util.ToNum(_ust.Value) / 100;
    private double Netto() => _netto;

    private void Zeigen()
    {
        _speise.Visibility = Ui.ComboText(_kat) == "Speisen" ? Visibility.Visible : Visibility.Collapsed;
        var n = Netto();
        var b = Util.Round2(n * (1 + Util.ToNum(_ust.Value) / 100));
        _info.Text = n > 0 ? $"Privatkunden sehen {Util.FmtEuro(b)} (inkl. MwSt.), Geschäftskunden {Util.FmtEuro(n)} netto – jeweils als unverbindliche Preisempfehlung." : "Bitte den Preis antippen und eingeben.";
    }

    private void Save()
    {
        Security.Require("KATALOG_PFLEGEN");
        if (_name.Text.Trim().Length == 0) throw new AppError("Bitte eine Bezeichnung eingeben.");
        var speise = Ui.ComboText(_kat) == "Speisen";
        _r["Bezeichnung"] = _name.Text.Trim();
        _r["Beschreibung"] = _beschr.Text.Trim();
        _r["Kategorie"] = Ui.ComboText(_kat);
        _r["UStSatz"] = Util.ToNum(_ust.Value);
        _r["NettoVK"] = Netto();
        _r["UVP"] = Netto();
        _r["Einheit"] = _einheit.Value.Length > 0 ? _einheit.Value : "Pauschal";
        _r["Gang"] = speise ? Ui.ComboText(_gang) : "";
        _r["Kost"] = speise ? _kost.Value : "";
        _r["Schnellwahl"] = _schnell.IsChecked == true ? 1 : 0;
        _r["Aktiv"] = _aktiv.IsChecked == true ? 1 : 0;
        _r["Selbstkosten"] = _kosten.Value;
        _r["Mindestmenge"] = Math.Max(1, _mind.Value);
        var warn = Catalog.SaveItem(_r);
        if (warn.Length > 0) Ui.Info("Gespeichert. Hinweis: " + warn);
        Ok();
    }
}
