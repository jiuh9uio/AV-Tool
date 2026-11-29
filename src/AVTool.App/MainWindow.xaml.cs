using System.Windows;
using System.Windows.Controls;
using AVTool.App.Views;
using AVTool.Core;

namespace AVTool.App;

public partial class MainWindow : Window
{
    private readonly Dictionary<string, RadioButton> _nav = new();
    public FrameworkElement? Current => Host.Content as FrameworkElement;

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => Leistung.Schnellmodus ? new LeerPeer(this) : base.OnCreateAutomationPeer();

    public MainWindow()
    {
        InitializeComponent();
        Ui.TouchTuning(this);
        LogoImg.Source = Ui.Logo();
        BtnNeu.Click += (_, _) => Ui.Guard(Neu);
        BtnExit.Click += (_, _) => Close();
        AddNav("dashboard", "Übersicht", ShowDashboard);
        AddNav("vorgaenge", "Vorgänge", () => Show(new VorgaengePage(this)));
        AddNav("katalog", "Artikel & Preise", () => Show(new ArtikelPage()));
        AddNav("einstellungen", "Einstellungen", () => Show(new SettingsPage(this)));
        ShowDashboard();
    }

    private void AddNav(string key, string text, Action a)
    {
        var rb = new RadioButton { Content = text, Style = Ui.Style("Nav"), GroupName = "nav" };
        rb.Click += (_, _) => Ui.Guard(a);
        _nav[key] = rb;
        NavPanel.Children.Add(rb);
    }

    public void Show(FrameworkElement page, bool sidebar = true)
    {
        Side.Visibility = sidebar ? Visibility.Visible : Visibility.Collapsed;
        SideCol.Width = sidebar ? new GridLength(264) : new GridLength(0);
        Host.Content = page;
        UserInfo.Text = $"{Security.UserName}  ·  {Security.UserRole}";
    }

    public void ShowDashboard()
    {
        _nav["dashboard"].IsChecked = true;
        Show(new DashboardPage(this));
    }

    /// <summary>Einrichtung Schritt für Schritt (volle Breite); danach Artikel & Preise.</summary>
    public void ShowEinrichtung(int schritt = 0)
    {
        Security.Require("RICHTLINIEN");
        var p = new EinrichtungPage(() => { _nav["katalog"].IsChecked = true; Show(new ArtikelPage()); });
        Show(p, false);
        if (schritt > 0) p.Show(schritt);
    }

    /// <summary>Neu einrichten / zurücksetzen.</summary>
    public void Zuruecksetzen()
    {
        Security.Require("RICHTLINIEN");
        var d = new ResetDialog();
        if (d.ShowDialog() != true) return;
        if (d.Wahl == "BEISPIELE")
        {
            if (!Ui.Ask("Alle Beispielartikel, Beispielräume, Beispielregeln und voreingestellten Zahlen werden entfernt. Vorher wird automatisch eine Datensicherung erstellt.\n\nJetzt entfernen?")) return;
            Backup.BackupNow();
            Ui.Info(Setup.BeispieleEntfernen());
        }
        else if (d.Wahl == "NEU")
        {
            if (!Ui.Ask("Wirklich komplett neu beginnen?\n\nVorgänge, Kunden und PINs sind danach nicht mehr im Programm. Die bisherige Datenbank bleibt als Datei im Datenordner erhalten.")) return;
            var alt = App.NeuBeginnen();
            Ui.Info("Neue, leere Datenbank angelegt. Sie sind als Administrator angemeldet (PIN 0000 – bitte ändern).\n\nBisherige Datenbank: " + alt);
        }
        ShowEinrichtung();
    }

    public void ShowTable(string tbl, string titel, string recht, string filterFeld = "", string filterWert = "") =>
        Show(new TablePage(tbl, titel, recht, filterFeld, filterWert, () => Show(new SettingsPage(this))));

    public void Neu()
    {
        var d = new NeuDialog();
        if (d.ShowDialog() == true && d.Vid.Length > 0) OpenVorgang(d.Vid);
    }

    public void OpenVorgang(string vid)
    {
        var p = new VorgangPage(vid);
        p.Closed += () =>
        {
            if (Security.Kundenmodus)
            {
                if (!Dialogs.PinDialog.Confirm(Security.UserName)) return;
                Security.SetSession(Security.UserName, Security.UserRole, false);
            }
            ShowDashboard();
        };
        Show(p, false);     // volle Breite fuer das Kundengespraech
    }

    public void Erinnerungen()
    {
        var z = new List<string>();
        foreach (var (code, text) in new[] { ("ANGEBOT_LAEUFT_AB", "Angebot(e) laufen in den nächsten 7 Tagen ab oder sind abgelaufen"), ("UNTERSCHRIFT_OFFEN", "Vertrag/Verträge warten auf die Unterschrift"),
                     ("ANZAHLUNG_OFFEN", "Anzahlung(en) sind offen"), ("RISIKO", "Vertrags-/Stornorisiko(en)") })
        {
            var n = Agreement.KpiList(code).Count;
            if (n > 0) z.Add($"•  {n} {text}");
        }
        if (Mail.QueueCount() > 0) z.Add($"•  {Mail.QueueCount()} E-Mail(s) in der Versandwarteschlange");
        if (z.Count > 0) Ui.Info("Erinnerungen\n\n" + string.Join("\n", z) + "\n\nDetails in der Übersicht.");
    }
}

/// <summary>Neue Absprache: Veranstaltungsart, Auftraggeber, privat oder geschaeftlich.</summary>
public class NeuDialog : Dialogs.DialogBase
{
    private readonly ComboBox _art, _kunde;
    private readonly List<int> _kundenIds = new() { 0 };
    private string _typ = "B2C";
    public string Vid = "";

    public NeuDialog() : base("Neue Absprache", 620)
    {
        _art = Ui.Combo(Db.AllRows("tblEventTypen").Select(r => r.S("Art")));
        _art.SelectedIndex = 0;
        _kunde = Ui.Combo(new[] { "Neuer Kunde" });
        foreach (var k in Enumerable.Reverse(Db.AllRows("tblKunden")).Where(k => k.N("Anonymisiert") != 1))
        {
            _kunde.Items.Add($"{k.I("ID")}: {Agreement.KundenName(k)}");
            _kundenIds.Add(k.I("ID"));
        }
        _kunde.SelectedIndex = 0;
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text("Privat oder geschäftlich?", "FieldLabel"));
        var wp = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var (code, text) in new[] { ("B2C", "Privat"), ("B2B", "Geschäftlich"), ("OEFF", "Öffentliche Einrichtung") })
        {
            var rb = new RadioButton { Content = text, Style = Ui.Style("Choice"), GroupName = "typ", IsChecked = code == "B2C", MinWidth = 150 };
            rb.Checked += (_, _) => _typ = code;
            wp.Children.Add(rb);
        }
        sp.Children.Add(wp);
        sp.Children.Add(Ui.Field("Veranstaltungsart", _art));
        sp.Children.Add(Ui.Field("Auftraggeber", _kunde));
        SetBody(sp);
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 130));
        Buttons.Children.Add(Ui.Btn("Anlegen und öffnen", Create, "BtnPrimary", 230));
    }

    private void Create()
    {
        var kid = _kundenIds[Math.Max(0, _kunde.SelectedIndex)];
        if (kid == 0) kid = Agreement.NewKunde(new Row { ["Typ"] = _typ, ["Kaufmann"] = _typ == "OEFF" ? 1 : 0 });
        Vid = Agreement.NewVorgang(kid, Ui.ComboText(_art));
        Ok();
    }
}
