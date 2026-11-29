using AVTool.App.Dialogs;
using System.Windows;
using System.Windows.Controls;
using AVTool.Core;

namespace AVTool.App.Views;

/// <summary>Stammdatenpflege: Liste links, Formular rechts. Fuer Leistungen, Beratungsregeln, Klauseln, Rechtsdatenbank, Konfiguration u. a.</summary>
public class TablePage : UserControl
{
    private static readonly HashSet<string> Lang = new() { "Text", "Beschreibung", "Kurzinhalt", "Anwendungsbereich", "Erlaeuterung", "Inhalt", "Details", "Leitsatz", "Hinweis", "Stornobedingungen", "Rechtsprechung" };
    private static readonly HashSet<string> Gesperrt = new() { "PinSalt", "PinHash", "Hash", "VorHash", "Verifiziert", "LetztePruefung", "GeprueftVon", "BruttoVK", "Version", "GueltigAb", "GeaendertVon", "Pruefstatus" };
    private static readonly Dictionary<string, (string A, string B)> Anzeige = new()
    {
        ["tblKatalog"] = ("Kategorie", "Bezeichnung"), ["tblKlauseln"] = ("KlauselKey", "Titel"), ["tblRecht"] = ("ID", "Verifiziert"), ["tblConfig"] = ("Schluessel", "Wert"),
        ["tblAudit"] = ("Zeit", "Aktion"), ["tblBenutzer"] = ("Name", "Rolle"), ["tblRaeume"] = ("Name", "KapazitaetMax"), ["tblEventTypen"] = ("Art", "Vertragstyp"),
        ["tblVorlagen"] = ("Schluessel", "Betreff"), ["tblRechtsprechung"] = ("Gericht", "Aktenzeichen"), ["tblRegeln"] = ("Bereich", "Titel"),
    };
    private static readonly Dictionary<string, string> Hinweise = new()
    {
        ["tblRecht"] = "Einträge gelten erst nach dokumentierter manueller Prüfung gegen die amtliche Quelle als verifiziert. Die Erstbefüllung ist NICHT verifiziert.",
        ["tblKlauseln"] = "Speichern erzeugt eine neue Version der Klausel; die bisherige Version bleibt erhalten. Neue Versionen sind ungeprüfte Entwürfe (anwaltliche Prüfung empfohlen).",
        ["tblBenutzer"] = "Rollen: ADMIN, GF (Geschäftsführung), MA (Mitarbeiter).",
        ["tblAudit"] = "Revisionsprotokoll (nur lesend). Die Datenbank verhindert Änderungen; jeder Eintrag ist mit dem Vorgänger verkettet.",
        ["tblKatalog"] = "Hier stellen Sie Ihre Leistungen selbst ein. UVP = unverbindliche Preisempfehlung (netto), NettoVK = Standardpreis. Gang: Vorspeise, Zwischengang, Hauptgang, Dessert, Buffetbaustein, Kindergericht. Kost: vegetarisch oder vegan. Klauseln: Themen der Klauselbibliothek (mit ; getrennt).",
        ["tblRegeln"] = "Eigene Regeln für das Beratungsgespräch. Bedingung z. B. SERVICEFORM=Buffet;PERSONEN<20. Art: HINWEIS, PFLICHT oder SPERRE (verhindert die Freigabe).",
        ["tblConfig"] = "Nur das Feld »Wert« kann geändert werden. Änderungen werden protokolliert.",
        ["tblRechtsprechung"] = "Entscheidungen nur mit überprüfbarer Fundstelle erfassen.",
    };

    private readonly string _tbl, _recht, _ff, _fw;
    private object? _key;
    private readonly ListBox _liste = new();
    private readonly TextBox _suche = new();
    private readonly Dictionary<string, TextBox> _f = new();

    public TablePage(string tbl, string titel, string recht, string filterFeld = "", string filterWert = "", Action? zurueck = null)
    {
        _tbl = tbl; _recht = recht; _ff = filterFeld; _fw = filterWert;
        var root = new DockPanel { Margin = new Thickness(28, 24, 28, 22) };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        if (zurueck != null) btns.Children.Add(Ui.Btn("Zurück", zurueck, "BtnGhost"));
        if (tbl == "tblRecht") { btns.Children.Add(Ui.Btn("Als geprüft dokumentieren", Verify)); btns.Children.Add(Ui.Btn("CSV-Import", ImportCsv)); }
        if (tbl == "tblBenutzer") btns.Children.Add(Ui.Btn("PIN setzen", SetPin));
        if (tbl == "tblAudit") btns.Children.Add(Ui.Btn("Protokollkette prüfen", () => { var n = Audit.VerifyChain(); Ui.Info(n == 0 ? "Die Protokollkette ist unversehrt." : $"ACHTUNG: Die Protokollkette ist ab Eintrag {n} verändert worden."); }));
        if (recht != "NIE" && tbl != "tblConfig") btns.Children.Add(Ui.Btn("Neu", Neu));
        if (recht != "NIE") btns.Children.Add(Ui.Btn("Speichern", Save, "BtnPrimary", 150));
        DockPanel.SetDock(btns, Dock.Right);
        head.Children.Add(btns);
        head.Children.Add(Ui.Text(titel, "H1"));
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);
        var hint = Ui.Text(Hinweise.GetValueOrDefault(tbl, ""), "Hint");
        hint.Margin = new Thickness(0, 0, 0, 14);
        DockPanel.SetDock(hint, Dock.Top);
        root.Children.Add(hint);

        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        var left = new DockPanel();
        _suche.Margin = new Thickness(0, 0, 0, 10);
        DockPanel.SetDock(_suche, Dock.Top);
        left.Children.Add(_suche);
        left.Children.Add(_liste);
        g.Children.Add(Ui.Card(left));
        var form = new StackPanel();
        foreach (var feld in Db.Fields(tbl))
        {
            var lang = Lang.Contains(feld) || (tbl == "tblVorlagen" && feld == "Text");
            var tb = new TextBox();
            if (lang) { tb.Style = Ui.Style("Area"); tb.MinHeight = tbl == "tblKlauseln" && feld == "Text" ? 260 : 100; }
            if (recht == "NIE" || Gesperrt.Contains(feld) || (tbl == "tblConfig" && feld != "Wert")) tb.IsReadOnly = true;
            _f[feld] = tb;
            form.Children.Add(Ui.Field(Titel(feld), tb));
        }
        var card = Ui.Card(Ui.Scroll(form));
        Grid.SetColumn(card, 2);
        g.Children.Add(card);
        root.Children.Add(g);
        _suche.TextChanged += (_, _) => Fill();
        _liste.SelectionChanged += (_, _) => Ui.Guard(ShowRow);
        Content = root;
        Fill();
    }

    private static string Titel(string feld) => feld switch
    {
        "UVP" => "UVP – unverbindliche Preisempfehlung (netto)", "NettoVK" => "Standardpreis netto", "BruttoVK" => "Standardpreis brutto (berechnet)",
        "UStSatz" => "Umsatzsteuersatz %", "Selbstkosten" => "Selbstkosten je Einheit", "Einkaufskosten" => "Einkaufskosten je Einheit",
        "Mindestmarge" => "Mindestmarge %", "Schnellwahl" => "Schnellwahl (1 = ja)", "Aktiv" => "Aktiv (1 = ja)", _ => feld
    };

    public int Count => _liste.Items.Count;
    public void SelectFirst() { if (_liste.Items.Count > 0) _liste.SelectedIndex = 0; }

    private void Fill()
    {
        var (a, b) = Anzeige.TryGetValue(_tbl, out var x) ? x : (Db.Fields(_tbl)[0], Db.Fields(_tbl)[1]);
        var s = _suche.Text.Trim().ToLowerInvariant();
        IEnumerable<Row> daten = Db.AllRows(_tbl);
        if (_tbl == "tblAudit") daten = daten.Reverse().Take(1000);
        _liste.Items.Clear();
        foreach (var r in daten)
        {
            if (_ff.Length > 0 && !_fw.Split('|').Contains(r.S(_ff))) continue;
            if (_tbl == "tblKlauseln" && r.N("Aktiv") != 1 && s.Length == 0) continue;
            var zeile = r.S(a) + " " + r.S(b);
            if (_tbl == "tblRecht") zeile += $" {r.S("Kurzinhalt")} {r.S("Rechtsgebiet")} {r.S("Paragraf")} {r.S("Gesetz")}";
            if (_tbl == "tblKlauseln") zeile += " " + r.S("Thema");
            if (s.Length > 0 && !zeile.ToLowerInvariant().Contains(s)) continue;
            var zweite = r.S(b);
            if (_tbl == "tblKlauseln") zweite += $"  (v{r.I("Version")}{(r.N("Aktiv") == 1 ? "" : ", inaktiv")})";
            if (_tbl == "tblKatalog") zweite += $"  ·  {Util.FmtEuro(r.N("NettoVK"))}";
            _liste.Items.Add(Ui.RowItem(r[Db.Pk(_tbl)]!, (r.S(a), 170, true), (zweite, -1, false)));
        }
    }

    private void ShowRow()
    {
        var k = Ui.SelKey(_liste);
        if (k == null) return;
        _key = k;
        var r = Db.Get(_tbl, k)!;
        foreach (var (feld, tb) in _f)
        {
            var v = r[feld];
            tb.Text = Db.FieldType(_tbl, feld) == 'D' ? Util.FmtDate(v) : v is double d ? d.ToString("0.####", new System.Globalization.CultureInfo("de-DE")) : (v?.ToString() ?? "");
        }
    }

    private Row Collect()
    {
        var d = new Row();
        foreach (var (feld, tb) in _f)
        {
            var t = tb.Text.Replace("\r\n", "\n").Trim();
            d[feld] = Db.FieldType(_tbl, feld) == 'D' ? Util.ToDate(t) : t;
        }
        return d;
    }

    private void Neu()
    {
        _key = null;
        _liste.SelectedIndex = -1;
        foreach (var (feld, tb) in _f) tb.Text = feld == "Aktiv" ? "1" : "";
    }

    private void Save()
    {
        Security.Require(_recht);
        var d = Collect();
        var pk = Db.Pk(_tbl);
        switch (_tbl)
        {
            case "tblKatalog":
                if (_key == null) d["ID"] = "";
                var w = Catalog.SaveItem(d);
                if (w.Length > 0) Ui.Info("Gespeichert. Hinweis: " + w);
                break;
            case "tblKlauseln":
                if (_key != null && !Ui.Ask($"Es wird eine neue Version der Klausel »{d.S("KlauselKey")}« angelegt. Bestehende Verträge bleiben unverändert. Fortfahren?")) return;
                Contract.NewClauseVersion(d);
                break;
            case "tblConfig":
                if (_key == null) return;
                Audit.LogEvent("EINSTELLUNG", "Konfiguration", _key.ToString()!, $"alt: {Db.Cfg(_key.ToString()!)} | neu: {d.S("Wert")}");
                Db.SetCfg(_key.ToString()!, d.S("Wert"));
                break;
            default:
                if (_tbl == "tblRecht")
                {
                    if (d.S("ID").Length == 0) throw new AppError("Bitte eine eindeutige ID vergeben (z. B. BGB-309-5).");
                    if (d.S("Quelle").Length == 0) throw new AppError("Ohne überprüfbare Quellenangabe kann keine Rechtsgrundlage gespeichert werden.");
                    d["Verifiziert"] = LegalKb.ST_UNVERIFIZIERT; d["LetztePruefung"] = null; d["GeprueftVon"] = "";
                }
                if (_key != null) { d.Remove(pk); Db.Update(_tbl, _key, d); }
                else
                {
                    if (Db.FieldType(_tbl, pk) == 'N') d[pk] = "";
                    else if (d.S(pk).Length == 0) throw new AppError($"Bitte das Feld »{pk}« ausfüllen.");
                    if (_tbl == "tblBenutzer") { d["PinSalt"] = "neu"; d["PinHash"] = ""; }
                    _key = Db.Insert(_tbl, d);
                }
                Audit.LogEvent("STAMMDATEN", _tbl, _key?.ToString() ?? "", "gespeichert");
                break;
        }
        Fill();
    }

    private void Verify()
    {
        if (_key == null) throw new AppError("Bitte zuerst eine Rechtsgrundlage auswählen.");
        var r = Db.Get("tblRecht", _key)!;
        var s = Ui.Input("Prüfung dokumentieren", $"Ich habe »{LegalKb.Zitat(_key.ToString()!)}« gegen die amtliche Quelle ({r.S("Quelle")}) geprüft. Geprüfter Rechtsstand (z. B. »zuletzt geändert durch Gesetz vom …«):", true);
        if (s.Length > 0) { LegalKb.MarkVerified(_key.ToString()!, s); Fill(); }
    }

    private void ImportCsv()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "CSV (*.csv)|*.csv" };
        if (dlg.ShowDialog() == true) { Ui.Info($"{LegalKb.ImportCsv(dlg.FileName)} Einträge importiert (Status: nicht verifiziert)."); Fill(); }
    }

    private void SetPin()
    {
        if (_key == null) throw new AppError("Bitte zuerst einen Benutzer auswählen.");
        var name = Db.Get("tblBenutzer", _key)!.S("Name");
        if (name != Security.UserName) Security.Require("BENUTZER");
        var s = Ui.Input("PIN setzen", $"Neue PIN für »{name}« (mindestens 4 Ziffern):", true, true);
        if (s.Length > 0) { Security.SetPin(name, s); Ui.Info("PIN geändert."); }
    }
}

public class SettingsPage : UserControl
{
    public SettingsPage(MainWindow main)
    {
        var root = new DockPanel { Margin = new Thickness(28, 24, 28, 22) };
        var h = Ui.Text("Einstellungen", "H1");
        h.Margin = new Thickness(0, 0, 0, 16);
        DockPanel.SetDock(h, Dock.Top);
        root.Children.Add(h);
        var all = new StackPanel();
        var wp = new WrapPanel();
        void Gruppe(string titel, string hinweis)
        {
            var t = Ui.Text(titel, "H2");
            t.Margin = new Thickness(0, all.Children.Count > 0 ? 10 : 0, 0, 2);
            all.Children.Add(t);
            var hi = Ui.Text(hinweis, "Hint");
            hi.Margin = new Thickness(0, 0, 0, 12);
            all.Children.Add(hi);
            wp = new WrapPanel();
            all.Children.Add(wp);
        }
        void Tile(string titel, string text, Action a)
        {
            var sp = new StackPanel();
            sp.Children.Add(Ui.Text(titel, "H2"));
            sp.Children.Add(Ui.Text(text, "Hint"));
            var c = Ui.Card(sp);
            c.Width = 330; c.MinHeight = 118; c.Margin = new Thickness(0, 0, 16, 16); c.Cursor = System.Windows.Input.Cursors.Hand;
            c.MouseLeftButtonUp += (_, _) => Ui.Guard(a);
            wp.Children.Add(c);
        }
        Gruppe("Das Wichtigste", "Diese Angaben richten Sie einmal ein.");
        Tile("Leistungstest", "Läuft das Programm zäh? Misst in wenigen Sekunden Speicher, Prozessor, Grafik und Datenträger und bietet Abhilfe an", () => new DiagnoseDialog().ShowDialog());
        Tile("Einrichtung / Zurücksetzen", "Schritt für Schritt einrichten, Beispielwerte entfernen oder komplett neu beginnen", main.Zuruecksetzen);
        Tile("Firma und Briefpapier", "Name, Anschrift, Vertreter, Register, Bank, Logo für Verträge", () => main.ShowTable("tblConfig", "Firmenstammdaten", "RICHTLINIEN", "Gruppe", "Firma"));
        Tile("Räume", "Name und höchste Personenzahl", () => main.ShowEinrichtung(2));
        Tile("Was rechne ich ab?", "Angebot ein- und ausschalten: Raummiete, Mindestumsatz, Stunden, Hotel, Kalkulation …", () => main.ShowEinrichtung(1));
        Tile("Zahlung und Absage", "Zahlungsziel, Anzahlung, Personenmeldung, Stornostaffel", () => main.ShowEinrichtung(3));
        Tile("E-Mail", "Versandweg, Absender, Kopie-Adresse, SMTP-Server", () => main.ShowTable("tblConfig", "E-Mail-Einstellungen", "RICHTLINIEN", "Gruppe", "EMail"));
        Tile("SMTP-Passwort", "Sicher in der Windows-Anmeldeinformationsverwaltung speichern", () =>
        {
            Security.Require("RICHTLINIEN");
            var s = Ui.Input("SMTP-Passwort", $"Das Passwort wird ausschließlich in der Windows-Anmeldeinformationsverwaltung gespeichert – nicht in der Datenbank. Passwort für »{Db.Cfg("SMTP_BENUTZER")}«:", true, true);
            if (s.Length > 0) { Mail.SetSmtpPassword(s); Audit.LogEvent("SMTP_PASSWORT_GESETZT", "System", Db.Cfg("SMTP_BENUTZER")); Ui.Info("Passwort sicher gespeichert."); }
        });
        Tile("Benutzer und PIN", "Rollen und Zugangs-PIN", () => main.ShowTable("tblBenutzer", "Benutzer und PIN", "BENUTZER"));
        Tile("Externe Sicherung", "Datenbank auf einen externen Datenträger sichern", () =>
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Zielordner auf dem externen Datenträger" };
            if (dlg.ShowDialog() == true) Ui.Info("Sicherung erstellt:\n" + Backup.BackupTo(dlg.FolderName));
        });
        Gruppe("Für Fortgeschrittene", "Regeln, Vertragstexte und Kalkulation – nur ändern, wenn nötig.");
        Tile("Beratungsregeln", "Eigene Regeln und Hinweise für Menü, Buffet und Gästezahlen", () => main.ShowTable("tblRegeln", "Beratungsregeln", "RICHTLINIEN"));
        Tile("Klauselbibliothek", "Vertragsbausteine (versioniert)", () => main.ShowTable("tblKlauseln", "Klauselbibliothek", "KLAUSELN_PFLEGEN"));
        Tile("Rechtsdatenbank", "Rechtsgrundlagen und ihr Prüfstatus", () => main.ShowTable("tblRecht", "Rechtsdatenbank", "RECHT_PFLEGEN"));
        Tile("Unternehmensrichtlinien", "Mindest-Deckungsbeitrag, Anzahlung, Stornostaffeln, Kinderregel, No-Show", () => main.ShowTable("tblConfig", "Unternehmensrichtlinien", "RICHTLINIEN", "Gruppe", "Richtlinie"));
        Tile("Kalkulation", "Löhne, Öffnungszeiten, Saisonfaktoren, Steuersätze", () => main.ShowTable("tblConfig", "Kalkulationsparameter", "RICHTLINIEN", "Gruppe", "Kalkulation"));
        Tile("Veranstaltungsarten", "Vertragstyp und Feldgruppen der Maske", () => main.ShowTable("tblEventTypen", "Veranstaltungsarten", "RICHTLINIEN"));
        Tile("E-Mail-Vorlagen", "Texte für Vertrag, Erinnerung, Anzahlung", () => main.ShowTable("tblVorlagen", "E-Mail-Vorlagen", "RICHTLINIEN"));
        Tile("Pfade und Signatur", "Ablageordner, externer Sicherungsordner", () => main.ShowTable("tblConfig", "Pfade und Signatur", "RICHTLINIEN", "Gruppe", "Pfade|Signatur"));
        Tile("Rechtsprechung", "Entscheidungen mit Fundstelle erfassen", () => main.ShowTable("tblRechtsprechung", "Rechtsprechung", "RECHT_PFLEGEN"));
        Tile("Audit-Protokoll", "Lückenloses Änderungsprotokoll", () => { Security.Require("RICHTLINIEN"); main.ShowTable("tblAudit", "Audit-Protokoll", "NIE"); });
        Tile("Löschkonzept", "Kundendaten nach Ablauf der Aufbewahrungsfrist anonymisieren", () =>
        {
            var n = Agreement.AnonymisiereAbgelaufene(false);
            if (n == 0) Ui.Info($"Keine Kundendatensätze mit abgelaufener Aufbewahrungsfrist ({Db.Cfg("POL_AUFBEWAHRUNG_JAHRE")} Jahre).");
            else if (Ui.Ask($"{n} Kundendatensatz/-sätze mit abgelaufener Aufbewahrungsfrist gefunden. Personenbezogene Daten jetzt unwiderruflich anonymisieren?"))
                Ui.Info($"{Agreement.AnonymisiereAbgelaufene(true)} Datensätze anonymisiert. Zugehörige Dokumente bitte gesondert löschen.");
        });
        Tile("Prüfliste Recht (PDF)", "Alle Rechtsgrundlagen und Vertragsbausteine zum Abhaken – für Sie oder Ihre Anwältin/Ihren Anwalt", () =>
        {
            var pfad = LegalPruefliste.Export(System.IO.Path.Combine(App.DataDir(), $"Pruefliste_Recht_{DateTime.Today:yyyy-MM-dd}.pdf"));
            Ui.Info("Prüfliste erstellt:\n" + pfad);
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(pfad) { UseShellExecute = true }); } catch { /* kein PDF-Programm */ }
        });
        var foot = Ui.Text("Datenbank: " + Db.Path, "Hint");
        DockPanel.SetDock(foot, Dock.Bottom);
        root.Children.Add(foot);
        root.Children.Add(Ui.Scroll(all));
        Content = root;
    }
}
