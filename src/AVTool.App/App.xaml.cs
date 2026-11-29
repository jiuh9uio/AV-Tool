using System.IO;
using System.Windows;
using System.Windows.Threading;
using AVTool.App.Dialogs;
using AVTool.App.Views;
using AVTool.Core;

namespace AVTool.App;

public partial class App : Application
{
    /// <summary>Datenordner: neben dem Programm (portabel); falls dort nicht schreibbar, im Benutzerprofil.</summary>
    public static string DataDir()
    {
        if (_dataDir != null) return _dataDir;
        return _dataDir = DataDirSuchen();
    }

    private static string? _dataDir;
    private static string DataDirSuchen()
    {
        var env = Environment.GetEnvironmentVariable("AVTOOL_DATEN");
        if (!string.IsNullOrEmpty(env)) { Directory.CreateDirectory(env); return env; }
        try
        {   // Auf Wunsch verschobener Datenordner (Leistungstest > Daten auf dieses Gerät verschieben)
            if (File.Exists(Leistung.DatenZeiger))
            {
                var z = File.ReadAllText(Leistung.DatenZeiger).Trim();
                if (z.Length > 0 && Directory.Exists(z)) return z;
            }
        }
        catch { /* Standardordner */ }
        var d = Path.Combine(AppContext.BaseDirectory, "AVTool-Daten");
        try
        {
            Directory.CreateDirectory(d);
            var probe = Path.Combine(d, ".schreibtest");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return d;
        }
        catch
        {
            d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AVTool-Daten");
            Directory.CreateDirectory(d);
            return d;
        }
    }

    public App()
    {
        // Auf Wunsch (Einstellungen > Systemdiagnose): Touch ueber die Windows-Zeigereingabe statt ueber die aeltere Stift-Schnittstelle.
        try
        {
            Leistung.Zeigereingabe = File.Exists(Path.Combine(DataDir(), "zeigereingabe.an"));
            Leistung.Schnellmodus = File.Exists(Path.Combine(DataDir(), "schnellmodus.an"));
            if (Leistung.Zeigereingabe) AppContext.SetSwitch("Switch.System.Windows.Input.Stylus.EnablePointerSupport", true);
        }
        catch { /* Standardverarbeitung */ }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Mail.Secrets = new WindowsSecretStore();
        Mail.OutlookSender = OutlookSender.Send;
        if (Environment.GetEnvironmentVariable("AVTOOL_SELBSTTEST") == "1") { Shutdown(Selbsttest()); return; }
        DispatcherUnhandledException += (_, ev) =>
        {
            try { Audit.LogEvent("FEHLER", "UI", "", ev.Exception.ToString()); } catch { /* ohne Protokoll weiter */ }
            MessageBox.Show("Unerwarteter Fehler: " + ev.Exception.Message, "Smart Contract & Agreement Management", MessageBoxButton.OK, MessageBoxImage.Error);
            ev.Handled = true;
        };
        try
        {
            var pfad = Path.Combine(DataDir(), "avtool.db");
            var neu = !File.Exists(pfad);
            Db.OpenDb(pfad);
            Paths.EnsureFolders();
            if (neu) Setup.BeispieleEntfernen(true);    // Neuinstallation beginnt leer: keine Beispielwerte
            try { LegalKb.SyncFromData(); } catch (Exception ex) { Audit.LogEvent("FEHLER", "Rechtsdatenbank", "", ex.Message); }
        }
        catch (Exception ex)
        {
            MessageBox.Show("Die Datenbank konnte nicht geöffnet werden:\n" + ex.Message, "Smart Contract & Agreement Management", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        if (new PinDialog("Anmeldung", null, true).ShowDialog() != true) { Shutdown(0); return; }
        Backup.AutoBackupIfDue();
        var win = new MainWindow();
        MainWindow = win;
        win.Closed += (_, _) => { Db.CloseDb(); Shutdown(0); };
        win.Show();
        if (Security.IsDefaultPin(Security.UserName)) Ui.Info("Sie verwenden noch die Start-PIN 0000. Bitte ändern Sie die PIN unter »Einstellungen > Benutzer und PIN«.");
        if (!Setup.Eingerichtet && Security.Can("RICHTLINIEN")) win.ShowEinrichtung();
        else win.Erinnerungen();
        // Einmal je Programmversion: kurzer Leistungstest; nur bei Auffälligkeiten wird er angezeigt.
        var version = typeof(App).Assembly.GetName().Version?.ToString() ?? "";
        if (Db.Cfg("SYS_LEISTUNG_VERSION") != version)
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => Ui.Guard(() =>
            {
                Db.SetCfg("SYS_LEISTUNG_VERSION", version);
                var b = Leistung.Messen(true);
                if (b.Any(x => x.Ampel == "PROBLEM" || (x.Ampel == "ACHTUNG" && x.Fix.Length > 0))) new DiagnoseDialog(b).ShowDialog();
            })));
    }

    /// <summary>Komplett neu beginnen: Sicherung, bisherige Datenbank umbenennen (bleibt erhalten), leere Datenbank anlegen.</summary>
    public static string NeuBeginnen()
    {
        Security.Require("RICHTLINIEN");
        try { Backup.BackupNow(); } catch { /* die alte Datei bleibt ohnehin erhalten */ }
        var pfad = Db.Path!;
        var alt = Path.Combine(Path.GetDirectoryName(pfad)!, $"avtool_bis_{DateTime.Now:yyyy-MM-dd_HHmmss}.db");
        Db.CloseDb();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var ext in new[] { "-wal", "-shm" }) if (File.Exists(pfad + ext)) File.Delete(pfad + ext);
        File.Move(pfad, alt);
        Db.OpenDb(pfad);
        Paths.EnsureFolders();
        Setup.BeispieleEntfernen(true);
        Security.Login("Administrator", "0000");
        return alt;
    }

    private static void Pump()
    {
        Current.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
    }

    /// <summary>Selbsttest der fertigen EXE (laeuft auf dem Build-Server): Datenbank anlegen, alle Bildschirme aufbauen,
    /// Kernprozess bis zur unterzeichneten PDF, Bildschirmfotos speichern. Ergebnis: selbsttest_ok.txt bzw. selbsttest_fehler.txt.</summary>
    private int Selbsttest()
    {
        var dir = DataDir();
        var schritt = "Start";
        try
        {
            Ui.TestMode = true;
            var dbPfad = Path.Combine(dir, "selbsttest.db");
            if (File.Exists(dbPfad)) File.Delete(dbPfad);
            Db.OpenDb(dbPfad);
            Paths.EnsureFolders();
            if (!Security.Login("Administrator", "0000")) throw new Exception("Anmeldung fehlgeschlagen");
            foreach (var (ck, cv) in new[] { ("FIRMA_NAME", "Hotel & Restaurant Elbblick GmbH"), ("FIRMA_ANSCHRIFT", "Uferweg 5, 01067 Dresden"), ("FIRMA_VERTRETER", "Geschäftsführerin Anna Test"),
                         ("FIRMA_EMAIL", "info@example.org"), ("FIRMA_REGISTER", "Amtsgericht Dresden HRB 00000"), ("FIRMA_BANK", "IBAN DE00 0000 0000 0000 0000 00") })
                Db.SetCfg(ck, cv);
            var shots = Path.Combine(dir, "bilder");
            Directory.CreateDirectory(shots);
            var win = new MainWindow { WindowState = WindowState.Normal, Width = 1366, Height = 800, Left = 0, Top = 0 };
            MainWindow = win;
            win.Show();
            void Shot(string name) { Pump(); Ui.Shot((FrameworkElement)win.Content, Path.Combine(shots, name + ".png")); }
            var zeiten = new List<string>();
            void Messen(string name, Action a) { var sw = System.Diagnostics.Stopwatch.StartNew(); a(); Pump(); zeiten.Add($"{name}: {sw.ElapsedMilliseconds} ms"); }

            Pump();
            zeiten.Add("Leerlauf direkt nach dem Start: " + Leistung.LeerlaufDetail(1500));
            schritt = "Daten";
            var kid = Agreement.NewKunde(new Row { ["Typ"] = "B2C", ["Anrede"] = "Frau", ["Vorname"] = "Erika", ["Nachname"] = "Mustermann", ["Strasse"] = "Hauptstraße 1", ["PLZ"] = "01067", ["Ort"] = "Dresden", ["Email"] = "kunde@example.org" });
            var vid = Agreement.NewVorgang(kid, "Hochzeit");
            var v = Agreement.GetVorgang(vid);
            v["Datum"] = DateTime.Today.AddDays(200); v["Beginn"] = "16:00"; v["Ende"] = "23:00"; v["Personen"] = 80; v["MindestPersonen"] = 70; v["RaumID"] = 2;
            v["Vegetarier"] = 6; v["Veganer"] = 2; v["Kinder"] = 5; v["KinderAlter"] = "3 bis 9 Jahre"; v["Allergien"] = "1 x Nüsse, 1 x Gluten"; v["HotelBenoetigt"] = 1; v["HotelZimmer"] = 8; v["HotelNaechte"] = 1;
            v["AnzahlungProzent"] = 30; v["AnzahlungFaellig"] = DateTime.Today.AddDays(14); v["Serviceform"] = "Menü";
            Agreement.SaveVorgang(v);
            Shot("01_uebersicht");

            schritt = "Vorgang oeffnen";
            Messen("Vorgang öffnen", () => win.OpenVorgang(vid));
            var page = (VorgangPage)win.Current!;
            Shot("02_absprache_auftraggeber");
            page.ShowStep(2);
            Shot("03_absprache_gaeste_verpflegung");
            schritt = "Leistungen";
            Messen("Reiter Leistungen", () => page.ShowTab(1));
            foreach (var id in new[] { 1, 14, 20 }) Messen("Leistung hinzufügen", () => page.AddLeistung(id));
            page.ApplyNoShow();
            Shot("04_leistungen_menue");
            page.ToggleKundenmodus();
            Shot("05_leistungen_kundenmodus");
            page.ToggleKundenmodus();
            schritt = "Kalkulation";
            Messen("Reiter Kalkulation", () => page.ShowTab(2));
            Shot("06_kalkulation");
            schritt = "Vertrag";
            Messen("Reiter Vertrag", () => page.ShowTab(3));
            Shot("07_vertrag_vorschau");
            page.SaveVersion();
            page.RunCheck();
            Shot("08_vertrag_pruefung");
            page.Approve();
            var cid = Contract.LatestContractId(vid);
            schritt = "Abschluss";
            Messen("Reiter Abschluss", () => page.ShowTab(5));
            page.SetBestaetigt(true);
            foreach (var rolle in new[] { "KUNDE", "FIRMA" })
            {
                var dlg = new SignatureDialog(cid, rolle);
                dlg.Show();
                dlg.AddStroke(Enumerable.Range(0, 40).Select(i => new Point(60 + i * 9, 150 + Math.Sin(i / 2.0) * 45)));
                dlg.AddStroke(new[] { new Point(430, 110), new Point(470, 190), new Point(520, 120) });
                Pump();
                if (rolle == "KUNDE") Ui.Shot((FrameworkElement)dlg.Content, Path.Combine(shots, "09_unterschrift.png"));
                dlg.Accept();
                dlg.Close();
            }
            page.AFinal();
            var c = Contract.GetContract(cid);
            if (c.N("Gesperrt") != 1 || !File.Exists(c.S("PdfPfad")) || new FileInfo(c.S("PdfPfad")).Length < 5000) throw new Exception("Finale PDF fehlt oder ist zu klein");
            File.Copy(c.S("PdfPfad"), Path.Combine(shots, "vertrag_unterzeichnet.pdf"), true);
            Shot("10_abschluss");
            schritt = "Akte";
            Messen("Reiter Akte", () => page.ShowTab(4));
            Shot("11_vorgangsakte");
            schritt = "Stammdaten";
            Messen("Übersicht", () => win.ShowDashboard());
            Shot("12_uebersicht_mit_vorgang");
            var ap = new ArtikelPage();
            Messen("Artikel & Preise", () => win.Show(ap));
            if (ap.Count == 0) throw new Exception("Artikelliste leer");
            Shot("13_artikel");
            void DlgShot(Window d, string name) { d.Show(); Pump(); Ui.Shot((FrameworkElement)d.Content, Path.Combine(shots, name + ".png")); d.Close(); }
            DlgShot(new ArtikelDialog(14), "13a_artikel_aendern");
            DlgShot(new TimeDialog("18:30"), "13b_uhrzeit");
            DlgShot(new NumDialog("Preis in Euro", 49.9, true), "13c_ziffernblock");
            DlgShot(new DateDialog(DateTime.Today.AddDays(200)), "13d_datum");
            foreach (var (tbl, titel, recht) in new[] { ("tblRegeln", "Beratungsregeln", "RICHTLINIEN"), ("tblKlauseln", "Klauselbibliothek", "KLAUSELN_PFLEGEN"), ("tblRecht", "Rechtsdatenbank", "RECHT_PFLEGEN") })
            {
                var tp = new TablePage(tbl, titel, recht);
                win.Show(tp);
                if (tp.Count == 0) throw new Exception("Tabelle leer: " + tbl);
                tp.SelectFirst();
                Shot("13_" + tbl);
            }
            win.Show(new SettingsPage(win));
            Shot("14_einstellungen");
            schritt = "Einrichtung";
            DlgShot(new ResetDialog(), "15_neu_einrichten");
            var bericht = Setup.BeispieleEntfernen();
            if (Db.AllRows("tblKatalog").Any(r => r.N("Aktiv") == 1) || Setup.Eingerichtet) throw new Exception("Beispielwerte nicht entfernt: " + bericht);
            win.ShowEinrichtung();
            var ep = (EinrichtungPage)win.Current!;
            for (var i = 0; i < 6; i++) { var nr = i; Messen("Einrichtung Schritt " + (i + 1), () => ep.Show(nr)); Shot("16_einrichtung_" + (i + 1)); }
            win.Show(new ArtikelPage());
            Shot("17_artikel_leer");
            var login = new PinDialog("Anmeldung", null, true);
            login.Show(); Pump();
            Ui.Shot((FrameworkElement)login.Content, Path.Combine(shots, "00_anmeldung.png"));
            login.Close();
            schritt = "Leistung";
            var proc = System.Diagnostics.Process.GetCurrentProcess();
            for (var i = 1; i <= 4; i++) zeiten.Add($"Leerlauf {i} nach dem Durchlauf: " + Leistung.LeerlaufDetail(1500));
            var befunde = Leistung.Messen();
            proc.Refresh();
            zeiten.Add($"--- Ressourcen nach dem kompletten Durchlauf: Arbeitsspeicher {proc.WorkingSet64 / 1048576} MB (eigener Speicher {proc.PrivateMemorySize64 / 1048576} MB, Spitze {proc.PeakWorkingSet64 / 1048576} MB), Prozessorzeit gesamt {proc.TotalProcessorTime.TotalSeconds:0.0} s, Laufzeit {(DateTime.Now - proc.StartTime).TotalSeconds:0.0} s");
            zeiten.Add("--- Leistungstest:\n  " + Leistung.AlsText(befunde).Replace("\r\n", "\n").Replace("\n", "\n  "));
            DlgShot(new DiagnoseDialog(befunde), "18_leistungstest");
            File.WriteAllText(Path.Combine(dir, "selbsttest_ok.txt"), "" + $"Selbsttest bestanden: {Path.GetFileName(c.S("PdfPfad"))} ({new FileInfo(c.S("PdfPfad")).Length} Bytes), PDF-Prüfwert {c.S("PdfHash")}\nReaktionszeiten (inkl. Bildaufbau, jeweils erster Aufruf):\n  " + string.Join("\n  ", zeiten) + "\n");
            Db.CloseDb();
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(dir, "selbsttest_fehler.txt"), $"Schritt: {schritt}\n{ex}\nLetzte Meldung: {Ui.LastMessage}\n");
            return 1;
        }
    }
}
