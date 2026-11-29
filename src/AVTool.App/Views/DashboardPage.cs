using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AVTool.Core;

namespace AVTool.App.Views;

/// <summary>Uebersicht mit zehn Kennzahlen; Antippen zeigt die zugehoerigen Vorgaenge.</summary>
public class DashboardPage : UserControl
{
    private static readonly (string Code, string Titel, bool Kritisch)[] Kpis =
    {
        ("OFFENE_ABSPRACHEN", "Offene Absprachen", false), ("UNBESTAETIGT", "Unbestätigte Veranstaltungen", false),
        ("UNTERSCHRIFT_OFFEN", "Ausstehende Unterschriften", false), ("ANSTEHEND", "Anstehend in 30 Tagen", false),
        ("ANZAHLUNG_OFFEN", "Offene Anzahlungen", false), ("ANGEBOT_LAEUFT_AB", "Auslaufende Angebotsfristen", true),
        ("RECHT_WARNUNG", "Rechtliche Warnmeldungen", true), ("UNRENTABEL", "Unrentable Veranstaltungen", true),
        ("UMSATZ", "Erwarteter Umsatz netto", false), ("RISIKO", "Vertrags- und Stornorisiken", true),
    };
    private readonly MainWindow _main;
    private readonly ListBox _liste = new();
    private readonly TextBlock _titel = Ui.Text("Kennzahl antippen, um die zugehörigen Vorgänge zu sehen", "H2");

    public DashboardPage(MainWindow main)
    {
        _main = main;
        var root = new DockPanel { Margin = new Thickness(28, 24, 28, 22) };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 18) };
        var refresh = Ui.Btn("Aktualisieren", () => _main.ShowDashboard());
        var send = Ui.Btn($"Versandwarteschlange ({Mail.QueueCount()})", Versand);
        var backup = Ui.Btn("Datensicherung", () => Ui.Info("Datensicherung erstellt:\n" + Backup.BackupNow(true)));
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(send); right.Children.Add(backup); right.Children.Add(refresh);
        DockPanel.SetDock(right, Dock.Right);
        head.Children.Add(right);
        var hs = new StackPanel();
        hs.Children.Add(Ui.Text(DateTime.Today.ToString("dddd, d. MMMM yyyy", new System.Globalization.CultureInfo("de-DE")).ToUpperInvariant(), "Eyebrow"));
        hs.Children.Add(Ui.Text("Übersicht", "H1"));
        head.Children.Add(hs);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var grid = new UniformGrid { Columns = 5, Margin = new Thickness(-7, 0, -7, 12) };
        foreach (var (code, titel, kritisch) in Kpis)
        {
            string wert; var n = 0;
            if (code == "UMSATZ") wert = Util.FmtEuro(Agreement.ErwarteterUmsatz());
            else { n = Agreement.KpiList(code).Count; wert = n.ToString(); }
            var sp = new StackPanel();
            var num = new TextBlock { Text = wert, FontSize = code == "UMSATZ" ? 24 : 34, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Res<FontFamily>("UiDisplay"),
                                      Foreground = kritisch && n > 0 ? Ui.Brush("Danger") : Ui.Brush("Ink"), Margin = new Thickness(0, 0, 0, 2) };
            sp.Children.Add(num);
            var cap = Ui.Text(titel, "Hint");
            sp.Children.Add(cap);
            var card = Ui.Card(sp);
            card.Margin = new Thickness(7);
            card.Padding = new Thickness(18, 14, 18, 16);
            card.MinHeight = 108;
            card.Cursor = System.Windows.Input.Cursors.Hand;
            if (kritisch && n > 0) { card.BorderBrush = Ui.Brush("Danger"); card.BorderThickness = new Thickness(0, 0, 0, 3); }
            card.MouseLeftButtonUp += (_, _) => Ui.Guard(() => ShowKpi(code, titel));
            grid.Children.Add(card);
        }
        DockPanel.SetDock(grid, Dock.Top);
        root.Children.Add(grid);

        var list = new DockPanel();
        var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        foot.Children.Add(Ui.Btn("Vorgang öffnen", Open, "BtnPrimary", 220));
        DockPanel.SetDock(foot, Dock.Bottom);
        DockPanel.SetDock(_titel, Dock.Top);
        list.Children.Add(_titel);
        list.Children.Add(foot);
        list.Children.Add(_liste);
        _liste.MouseDoubleClick += (_, _) => Ui.Guard(Open);
        root.Children.Add(Ui.Card(list));
        Content = root;
    }

    public void ShowKpi(string code, string titel)
    {
        var e = Agreement.KpiList(code);
        _liste.Items.Clear();
        foreach (var (vid, text) in e) _liste.Items.Add(Ui.RowItem(vid, (text, -1, false)));
        _titel.Text = $"{titel} ({e.Count})";
    }

    private void Open()
    {
        var vid = Ui.SelKey(_liste) as string;
        if (string.IsNullOrEmpty(vid)) throw new AppError("Bitte zuerst einen Vorgang in der Liste auswählen.");
        _main.OpenVorgang(vid);
    }

    private void Versand()
    {
        var n = Mail.QueueCount();
        if (n == 0) Ui.Info("Die Versandwarteschlange ist leer.");
        else if (Ui.Ask($"{n} E-Mail(s) warten auf den Versand. Jetzt senden? (Internetverbindung erforderlich)")) Ui.Info(Mail.SendQueued());
        _main.ShowDashboard();
    }
}

public class VorgaengePage : UserControl
{
    private readonly MainWindow _main;
    private readonly ListBox _liste = new();
    private readonly TextBox _suche = new();

    public VorgaengePage(MainWindow main)
    {
        _main = main;
        var root = new DockPanel { Margin = new Thickness(28, 24, 28, 22) };
        var h = Ui.Text("Vorgänge", "H1");
        h.Margin = new Thickness(0, 0, 0, 14);
        DockPanel.SetDock(h, Dock.Top);
        root.Children.Add(h);
        var body = new DockPanel();
        var f = Ui.Field("Suche nach Nummer, Kunde, Art oder Status", _suche);
        DockPanel.SetDock(f, Dock.Top);
        body.Children.Add(f);
        var foot = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
        foot.Children.Add(Ui.Btn("Öffnen", Open, "BtnPrimary", 200));
        foot.Children.Add(Ui.Btn("Neue Absprache", main.Neu));
        DockPanel.SetDock(foot, Dock.Bottom);
        body.Children.Add(foot);
        body.Children.Add(_liste);
        root.Children.Add(Ui.Card(body));
        _suche.TextChanged += (_, _) => Fill();
        _liste.MouseDoubleClick += (_, _) => Ui.Guard(Open);
        Content = root;
        Fill();
    }

    private void Fill()
    {
        var s = _suche.Text.Trim().ToLowerInvariant();
        _liste.Items.Clear();
        foreach (var v in Enumerable.Reverse(Db.AllRows("tblVorgaenge")))
        {
            var kunde = Agreement.KundenName(Agreement.GetKunde(v.I("KundeID")));
            if (s.Length > 0 && !$"{v.S("ID")} {kunde} {v.S("Veranstaltungsart")} {v.S("Status")}".ToLowerInvariant().Contains(s)) continue;
            _liste.Items.Add(Ui.RowItem(v.S("ID"), (v.S("ID"), 130, true), (Util.FmtDate(v["Datum"]), 110, false), (v.S("Veranstaltungsart"), 200, false),
                (kunde, -1, false), (v.S("Status"), 150, false), (v.I("Personen") > 0 ? v.I("Personen") + " Pers." : "", 90, false)));
        }
    }

    private void Open()
    {
        var vid = Ui.SelKey(_liste) as string;
        if (string.IsNullOrEmpty(vid)) throw new AppError("Bitte einen Vorgang auswählen.");
        _main.OpenVorgang(vid);
    }
}
