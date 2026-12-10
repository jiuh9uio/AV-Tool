using System.IO;
using System.Windows;
using AVTool.Core;
using AVTool.Ui;

namespace AVTool.App;

/// <summary>Start des Programms: Datenbank öffnen, Programmfenster mit der Bedienoberfläche zeigen.</summary>
public partial class App : Application
{
    private static string? _dataDir;

    /// <summary>Datenordner: neben dem Programm (portabel); falls dort nicht schreibbar, im Benutzerprofil.</summary>
    public static string DataDir() => _dataDir ??= DataDirSuchen();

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

    private const string Titel = "Smart Contract & Agreement Management";

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bool selbsttest = Environment.GetEnvironmentVariable("AVTOOL_SELBSTTEST") == "1";
        Mail.Secrets = new WindowsSecretStore();
        Mail.OutlookSender = OutlookSender.Send;
        DispatcherUnhandledException += (_, ev) =>
        {
            try { Audit.LogEvent("FEHLER", "Programm", "", ev.Exception.ToString()); } catch { /* ohne Protokoll weiter */ }
            if (!selbsttest) MessageBox.Show("Unerwarteter Fehler: " + ev.Exception.Message, Titel, MessageBoxButton.OK, MessageBoxImage.Error);
            ev.Handled = true;
        };
        try
        {
            var pfad = Path.Combine(DataDir(), "avtool.db");
            var neu = !File.Exists(pfad);
            Db.OpenDb(pfad);
            Paths.EnsureFolders();
            if (neu) Setup.BeispieleEntfernen(true);    // Neuinstallation beginnt leer: keine Beispielwerte
            // Einmalig: mitgelieferte Beispielartikel entfernen (selbst angelegte und umbenannte bleiben, verwendete werden abgeschaltet)
            if (Db.Cfg("SYS_BEISPIELARTIKEL_ENTFERNT") != "1") { Setup.BeispielartikelEntfernen(); Db.SetCfg("SYS_BEISPIELARTIKEL_ENTFERNT", "1"); }
            // Einzelplatz: einmalig auf Start ohne Anmeldung umstellen (unter Einstellungen > Anmeldung beim Start wieder einschaltbar)
            if (Db.Cfg("SYS_ANMELDUNG_UMGESTELLT") != "1") { Db.SetCfg("SYS_OHNE_ANMELDUNG", "1"); Db.SetCfg("SYS_ANMELDUNG_UMGESTELLT", "1"); }
            try { LegalKb.SyncFromData(); } catch (Exception ex) { Audit.LogEvent("FEHLER", "Rechtsdatenbank", "", ex.Message); }
        }
        catch (Exception ex)
        {
            if (selbsttest) { File.WriteAllText(Path.Combine(DataDir(), "selbsttest_fehler.txt"), "Datenbank: " + ex); Shutdown(1); return; }
            MessageBox.Show("Die Datenbank konnte nicht geöffnet werden:\n" + ex.Message, Titel, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        var win = new WebFenster(selbsttest);
        MainWindow = win;
        var host = new AVTool.Lan.LanHost(new WinHost(win));
        UiApi.Host = host;
        if (!selbsttest) host.StartenFallsEingeschaltet();      // Zugriff vom iPad/Handy, falls in den Einstellungen eingeschaltet
        Leistung.AnzeigeSpeicher = win.AnzeigeSpeicherMb;
        win.Closed += (_, _) => { try { host.Stoppen(); } catch { /* beim Beenden */ } try { Db.CloseDb(); } catch { /* beim Beenden */ } Shutdown(0); };
        if (!selbsttest) { win.Show(); return; }
        Shutdown(await Selbsttest(win));
    }

    /// <summary>Selbsttest der fertigen EXE (läuft auf dem Build-Server): Die Oberfläche bedient sich im echten Programmfenster selbst –
    /// Anmeldung, Einrichtung, Artikel, Absprache in sieben Schritten, beide Unterschriften, unterzeichnete PDF – und speichert Bildschirmfotos.</summary>
    private static async Task<int> Selbsttest(WebFenster win)
    {
        var dir = DataDir();
        try
        {
            win.BilderOrdner = Path.Combine(dir, "bilder");
            Directory.CreateDirectory(win.BilderOrdner);
            win.Left = 0; win.Top = 0; win.Width = 1296; win.Height = 759;      // Inhalt etwa 1280 x 720 wie auf dem Tablet
            var start = System.Diagnostics.Stopwatch.StartNew();
            win.Show();
            var fertig = await Task.WhenAny(win.TestErgebnis, Task.Delay(TimeSpan.FromSeconds(150)));
            if (fertig != win.TestErgebnis) throw new Exception("Zeitüberschreitung: Die Oberfläche hat kein Ergebnis gemeldet.");
            var bericht = await win.TestErgebnis;
            using var doc = System.Text.Json.JsonDocument.Parse(bericht);
            var r = doc.RootElement;
            bool ok = r.TryGetProperty("ok", out var o) && o.ValueKind == System.Text.Json.JsonValueKind.True;
            if (!ok) throw new Exception("Durchlauf fehlgeschlagen: " + bericht);
            var vertraege = Db.AllRows("tblVertraege").Where(c => c.N("Gesperrt") == 1 && File.Exists(c.S("PdfPfad"))).ToList();
            if (vertraege.Count == 0) throw new Exception("Es wurde keine unterzeichnete PDF erzeugt.");
            var c0 = vertraege[0];
            if (new FileInfo(c0.S("PdfPfad")).Length < 5000) throw new Exception("Finale PDF ist zu klein");
            File.Copy(c0.S("PdfPfad"), Path.Combine(win.BilderOrdner, "vertrag_unterzeichnet.pdf"), true);
            var z = new List<string>();
            if (r.TryGetProperty("steps", out var steps))
                foreach (var s in steps.EnumerateArray()) z.Add($"{s.GetProperty("name").GetString()}: {s.GetProperty("ms").GetDouble():0} ms");
            var p = System.Diagnostics.Process.GetCurrentProcess();
            p.Refresh();
            var text = $"Selbsttest bestanden (Oberfläche im echten Programmfenster, WebView2): {Path.GetFileName(c0.S("PdfPfad"))} ({new FileInfo(c0.S("PdfPfad")).Length} Bytes), PDF-Prüfwert {c0.S("PdfHash")}\n"
                       + $"Dauer {start.Elapsed.TotalSeconds:0.0} s. Schritte:\n  " + string.Join("\n  ", z) + "\n"
                       + (r.TryGetProperty("perf", out var perf) ? "Reaktionszeiten: " + perf.GetRawText() + "\n" : "")
                       + $"Ressourcen: Programm {p.WorkingSet64 / 1048576} MB, Anzeige {win.AnzeigeSpeicherMb():0} MB, Prozessorzeit des Programms {p.TotalProcessorTime.TotalSeconds:0.0} s\n"
                       + "Leistungstest:\n  " + Leistung.AlsText(Leistung.Messen()).Replace("\n", "\n  ") + "\n";
            File.WriteAllText(Path.Combine(dir, "selbsttest_ok.txt"), text);
            Db.CloseDb();
            return 0;
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(dir, "selbsttest_fehler.txt"), ex + "\n");
            return 1;
        }
    }
}

/// <summary>Was die Oberfläche von Windows braucht: Dateien öffnen, Ordner/Dateien wählen, beenden, Leistungstest.</summary>
public sealed class WinHost : IUiHost
{
    private readonly Window _win;
    public WinHost(Window win) => _win = win;
    public string DataDir => App.DataDir();
    public void OpenFile(string path)
    {
        if (Environment.GetEnvironmentVariable("AVTOOL_SELBSTTEST") == "1") return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
    }
    /// <summary>PDF anzeigen und Druckdialog öffnen (Druckerauswahl durch den Benutzer).</summary>
    public void PrintFile(string path)
    {
        if (Environment.GetEnvironmentVariable("AVTOOL_SELBSTTEST") == "1") return;
        _win.Dispatcher.Invoke(() => new DruckFenster(path, _win).Show());
    }
    public string? PickFolder(string title)
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return d.ShowDialog(_win) == true ? d.FolderName : null;
    }
    public string? PickFile(string title, string filter)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter };
        return d.ShowDialog(_win) == true ? d.FileName : null;
    }
    public void Quit() => _win.Dispatcher.BeginInvoke(new Action(_win.Close));
    public string RestartRequiredNote => "";
    public IDictionary<string, string> Diagnose() => new Dictionary<string, string>
    {
        ["Windows"] = Environment.OSVersion.VersionString,
        ["Programmversion"] = Version,
        ["Datenordner"] = App.DataDir(),
    };
    public string StartFresh()
    {
        var alt = UiApi.StartFreshDefault();
        Db.SetCfg("SYS_OHNE_ANMELDUNG", "1"); Db.SetCfg("SYS_ANMELDUNG_UMGESTELLT", "1"); Db.SetCfg("SYS_BEISPIELARTIKEL_ENTFERNT", "1");
        return alt;
    }
    public IReadOnlyList<UiBefund> Befunde(bool schnell) => Leistung.Messen();
    public string ApplyFix(string fix) => Leistung.Anwenden(fix);
    public string Version => typeof(App).Assembly.GetName().Version?.ToString(3) ?? "";
}
