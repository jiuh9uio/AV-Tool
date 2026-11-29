using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Threading;
using AVTool.App.Views;
using AVTool.Core;

namespace AVTool.App;

/// <summary>Ein Messergebnis des Leistungstests. Ampel: GUT | ACHTUNG | PROBLEM | INFO. Fix: Kennung der angebotenen Abhilfe.</summary>
public record Befund(string Ampel, string Titel, string Wert, string Text, string Fix = "", string FixText = "");

/// <summary>Leistungstest auf dem Gerät: misst, statt zu vermuten - Arbeitsspeicher, Prozessorlast, Grafik, Bildaufbau,
/// Datenträger, Speicherort, Energiesparmodus und Windows-Dienste, die das Programm mitlesen.</summary>
public static class Leistung
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus { public byte Ac, BatteryFlag, BatteryPercent, SaverFlag; public int LifeTime, FullLifeTime; }
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus s);
    [StructLayout(LayoutKind.Sequential)]
    private struct MemStatus { public uint Length, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt; }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemStatus s);

    public static string DatenZeiger => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AVTool", "datenordner.txt");
    public static bool Schnellmodus;       // wird beim Start aus der Datei schnellmodus.an gelesen
    public static bool Zeigereingabe;

    private static bool Fern(string pfad, out string grund)
    {
        grund = "";
        var p = pfad.ToLowerInvariant();
        foreach (var w in new[] { "onedrive", "dropbox", "google drive", "googledrive", "icloud", "nextcloud" })
            if (p.Contains(w)) { grund = "liegt in einem Cloud-Ordner (" + w + ")"; return true; }
        try
        {
            if (pfad.StartsWith(@"\\")) { grund = "liegt auf einem Netzlaufwerk"; return true; }
            var t = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(pfad))!).DriveType;
            if (t == DriveType.Network) { grund = "liegt auf einem Netzlaufwerk"; return true; }
            if (t == DriveType.Removable) { grund = "liegt auf einem USB-Stick oder einer Speicherkarte"; return true; }
        }
        catch { /* unbekannt */ }
        return false;
    }

    /// <summary>Prozessorlast des Programms in Prozent eines Kerns, gemessen über die angegebene Zeit im Ruhezustand.</summary>
    public static double LeerlaufCpu(int ms)
    {
        var p = Process.GetCurrentProcess();
        var c0 = p.TotalProcessorTime; var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            Application.Current.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
            Thread.Sleep(40);
        }
        p.Refresh();
        return (p.TotalProcessorTime - c0).TotalMilliseconds / sw.ElapsedMilliseconds * 100;
    }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    /// <summary>Leerlaufmessung im Einzelnen: Gesamtlast, Anteil des Oberflächen-Threads, Zahl der abgearbeiteten Oberflächenaufträge
    /// und die Threads mit der meisten Rechenzeit (zur Ursachensuche).</summary>
    public static string LeerlaufDetail(int ms)
    {
        var p = Process.GetCurrentProcess();
        p.Refresh();
        uint ui = GetCurrentThreadId();
        var vor = new Dictionary<int, TimeSpan>();
        foreach (ProcessThread t in p.Threads) { try { vor[t.Id] = t.TotalProcessorTime; } catch { /* beendet */ } }
        var c0 = p.TotalProcessorTime; var sw = Stopwatch.StartNew();
        int ops = 0; var prio = new Dictionary<string, int>();
        DispatcherHookEventHandler h = (_, e) => { ops++; var k = e.Operation.Priority.ToString(); prio[k] = prio.GetValueOrDefault(k) + 1; };
        Application.Current.Dispatcher.Hooks.OperationCompleted += h;
        while (sw.ElapsedMilliseconds < ms)
        {
            Application.Current.Dispatcher.Invoke(DispatcherPriority.Background, new Action(() => { }));
            Thread.Sleep(40);
        }
        Application.Current.Dispatcher.Hooks.OperationCompleted -= h;
        p.Refresh();
        double wall = sw.ElapsedMilliseconds;
        var teile = new List<(double Pct, string Name)>();
        foreach (ProcessThread t in p.Threads)
        {
            try
            {
                var d = (t.TotalProcessorTime - vor.GetValueOrDefault(t.Id)).TotalMilliseconds / wall * 100;
                if (d >= 1) teile.Add((d, t.Id == ui ? "Oberfläche" : "Thread " + t.Id));
            }
            catch { /* beendet */ }
        }
        return $"gesamt {(p.TotalProcessorTime - c0).TotalMilliseconds / wall * 100:0} %, {ops} Oberflächenaufträge ({string.Join(", ", prio.Select(x => x.Key + " " + x.Value))}); "
               + string.Join(", ", teile.OrderByDescending(x => x.Pct).Select(x => $"{x.Name} {x.Pct:0} %"));
    }

    /// <summary>Zeit für den vollständigen Aufbau einer typischen Seite (Erzeugen, Messen, Anordnen), bester von drei Läufen.</summary>
    public static long Bildaufbau()
    {
        long best = long.MaxValue;
        for (var i = 0; i < 3; i++)
        {
            var sw = Stopwatch.StartNew();
            var seite = new SettingsPage((MainWindow)Application.Current.MainWindow);
            seite.Measure(new Size(1280, 720));
            seite.Arrange(new Rect(0, 0, 1280, 720));
            seite.UpdateLayout();
            best = Math.Min(best, sw.ElapsedMilliseconds);
        }
        return best;
    }

    public static long Datenbank()
    {
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 30; i++) Db.SetCfg("SYS_LEISTUNG_PROBE", i);
        return sw.ElapsedMilliseconds;
    }

    public static List<Befund> Messen(bool schnell = false)
    {
        var res = new List<Befund>();
        var p = Process.GetCurrentProcess();
        p.Refresh();
        double ws = p.WorkingSet64 / 1048576.0, priv = p.PrivateMemorySize64 / 1048576.0;
        var mem = new MemStatus { Length = (uint)Marshal.SizeOf<MemStatus>() };
        GlobalMemoryStatusEx(ref mem);
        double gesamt = mem.TotalPhys / 1073741824.0, frei = mem.AvailPhys / 1073741824.0;
        string cpuName = "";
        try { cpuName = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "")?.ToString()?.Trim() ?? ""; } catch { /* ohne Namen */ }
        res.Add(new("INFO", "Gerät", $"{Environment.ProcessorCount} Kerne, {gesamt:0.#} GB RAM", $"{cpuName}. Frei sind derzeit {frei:0.#} GB Arbeitsspeicher." + (frei < 1 ? " Das ist knapp – andere Programme schließen." : "")));

        res.Add(new(priv < 450 ? "GUT" : "ACHTUNG", "Arbeitsspeicher des Programms", $"{ws:0} MB belegt",
            $"Davon {priv:0} MB eigener Speicher. Der Grundbedarf entsteht, weil das Programm seine Laufzeitumgebung selbst mitbringt (keine Installation nötig); er wächst im Betrieb kaum."));

        if (!schnell)
        {
            // Zwei Messfenster, das ruhigere zählt: direkt nach einer Bedienung arbeitet die Laufzeitumgebung kurz nach.
            var cpu = Math.Min(LeerlaufCpu(1200), LeerlaufCpu(1200));
            res.Add(new(cpu < 4 ? "GUT" : cpu < 15 ? "ACHTUNG" : "PROBLEM", "Prozessorlast im Leerlauf", $"{cpu:0.0} % eines Kerns",
                cpu < 4 ? "Das Programm rechnet nicht im Hintergrund." : "Das Programm arbeitet, obwohl nichts bedient wird – bitte dieses Ergebnis melden."));
        }

        int tier = RenderCapability.Tier >> 16;
        res.Add(new(tier == 2 ? "GUT" : tier == 1 ? "ACHTUNG" : "PROBLEM", "Grafikbeschleunigung", "Stufe " + tier + " von 2",
            tier == 2 ? "Windows zeichnet das Programm über die Grafikkarte."
            : "Windows zeichnet das Programm ganz oder teilweise per Prozessor. Das macht jede Bewegung zäh. Abhilfe: aktuellen Grafiktreiber des Geräteherstellers installieren; nicht über Remotedesktop bedienen."));

        var bild = Bildaufbau();
        res.Add(new(bild < 120 ? "GUT" : bild < 350 ? "ACHTUNG" : "PROBLEM", "Bildaufbau einer Seite", bild + " ms",
            bild < 120 ? "Seiten bauen sich ohne spürbare Wartezeit auf." : "Das Gerät braucht für den Aufbau einer Seite spürbar lange (auf dem Testrechner unter 60 ms). Mögliche Ursachen stehen in den anderen Zeilen."));

        var db = Datenbank();
        res.Add(new(db < 150 ? "GUT" : db < 700 ? "ACHTUNG" : "PROBLEM", "Speichern (30 Schreibvorgänge)", db + " ms",
            db < 150 ? "Der Datenträger ist schnell genug." : "Das Speichern ist langsam. Meist liegt der Datenordner auf einem langsamen oder synchronisierten Laufwerk."));

        var daten = App.DataDir();
        if (Fern(daten, out var grund))
            res.Add(new("PROBLEM", "Speicherort der Daten", grund, $"Der Datenordner »{daten}« {grund}. Jede Eingabe wird dann zusätzlich abgeglichen bzw. langsam geschrieben – das bremst stark und gefährdet die Datenbank.", "DATEN_LOKAL", "Daten auf dieses Gerät verschieben"));
        else res.Add(new("GUT", "Speicherort der Daten", "lokal", daten));
        var exe = Environment.ProcessPath ?? "";
        if (Fern(exe, out grund))
            res.Add(new("ACHTUNG", "Speicherort des Programms", grund, $"Die Programmdatei {grund}. Der Start dauert dadurch lange. Abhilfe: AVTool.exe in einen Ordner auf dem Gerät kopieren, z. B. C:\\AVTool."));

        if (GetSystemPowerStatus(out var ps))
        {
            if (ps.SaverFlag == 1) res.Add(new("ACHTUNG", "Energiesparmodus", "eingeschaltet", "Windows drosselt im Energiesparmodus Prozessor und Grafik. Abhilfe: Netzteil anschließen oder in den Windows-Einstellungen (System > Strom und Akku) den Energiesparmodus ausschalten und »Beste Leistung« wählen."));
            else res.Add(new("GUT", "Energiesparmodus", ps.Ac == 1 ? "aus, am Netz" : "aus, Akkubetrieb", "Im Akkubetrieb kann Windows die Leistung trotzdem begrenzen (Einstellung »Netzbetriebsmodus«)."));
        }

        bool lauscht = false;
        try { lauscht = AutomationPeer.ListenerExists(AutomationEvents.AutomationFocusChanged) || AutomationPeer.ListenerExists(AutomationEvents.PropertyChanged) || AutomationPeer.ListenerExists(AutomationEvents.StructureChanged); } catch { /* nicht feststellbar */ }
        if (Schnellmodus) res.Add(new("GUT", "Windows-Dienste, die mitlesen", "Schnellmodus ein", "Das Programm gibt Windows-Bedienhilfen keine Einzelheiten der Oberfläche mehr preis. Falls die Bildschirmtastatur nicht mehr von selbst erscheint oder eine Vorlesefunktion gebraucht wird: wieder ausschalten.", "SCHNELL_AUS", "Schnellmodus ausschalten"));
        else if (lauscht) res.Add(new("ACHTUNG", "Windows-Dienste, die mitlesen", "aktiv", "Ein Windows-Dienst (auf Tablets meist der Dienst für Bildschirmtastatur und Handschrift, sonst Vorlese- oder Fernwartungsprogramme) fragt laufend die Oberfläche ab. Das ist eine bekannte Bremse für Programme dieser Bauart auf Touch-Geräten. Der Schnellmodus schaltet das ab – auf Ihrem Gerät nicht erprobt.", "SCHNELL_EIN", "Schnellmodus einschalten"));
        else res.Add(new("GUT", "Windows-Dienste, die mitlesen", "keiner", "Derzeit fragt kein Bedienhilfe-Dienst die Oberfläche ab."));

        int touch = 0;
        try { touch = System.Windows.Input.Tablet.TabletDevices.Count; } catch { /* nicht feststellbar */ }
        res.Add(new("INFO", "Touch-Eingabe", Zeigereingabe ? "Windows-Zeigereingabe" : "Standard", $"{touch} Touch-/Stiftgerät(e) erkannt. Wenn Tippen und Wischen verzögert ankommen, die andere Verarbeitung ausprobieren – danach die Unterschrift mit Stift und Finger testen.",
            Zeigereingabe ? "ZEIGER_AUS" : "ZEIGER_EIN", Zeigereingabe ? "Zurück auf Standard" : "Windows-Zeigereingabe ausprobieren"));
        return res;
    }

    public static string AlsText(IEnumerable<Befund> b) => string.Join(Environment.NewLine, b.Select(x => $"[{x.Ampel}] {x.Titel}: {x.Wert} – {x.Text}"));

    /// <summary>Wendet eine Abhilfe an. Rückgabe: Meldung für den Benutzer (alle Abhilfen wirken nach einem Neustart).</summary>
    public static string Anwenden(string fix)
    {
        string dd = App.DataDir();
        string schalter(string datei, bool an) { var f = Path.Combine(dd, datei); if (an) File.WriteAllText(f, "1"); else if (File.Exists(f)) File.Delete(f); return "Gespeichert. Bitte das Programm beenden und neu starten."; }
        switch (fix)
        {
            case "SCHNELL_EIN": return schalter("schnellmodus.an", true);
            case "SCHNELL_AUS": return schalter("schnellmodus.an", false);
            case "ZEIGER_EIN": return schalter("zeigereingabe.an", true);
            case "ZEIGER_AUS": return schalter("zeigereingabe.an", false);
            case "DATEN_LOKAL":
                Security.Require("RICHTLINIEN");
                var ziel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AVTool-Daten");
                if (Directory.Exists(ziel) && Directory.EnumerateFileSystemEntries(ziel).Any()) throw new AppError("Im Zielordner liegen bereits Daten: " + ziel + "\nBitte diesen Ordner zuerst prüfen bzw. umbenennen.");
                try { Backup.BackupNow(); } catch { /* der bisherige Ordner bleibt ohnehin bestehen */ }
                Db.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
                foreach (var f in Directory.GetFiles(dd, "*", SearchOption.AllDirectories))
                {
                    var z = Path.Combine(ziel, Path.GetRelativePath(dd, f));
                    Directory.CreateDirectory(Path.GetDirectoryName(z)!);
                    File.Copy(f, z, true);
                }
                Directory.CreateDirectory(Path.GetDirectoryName(DatenZeiger)!);
                File.WriteAllText(DatenZeiger, ziel);
                Audit.LogEvent("DATENORDNER_VERSCHOBEN", "System", "", dd + " -> " + ziel);
                return "Die Daten wurden kopiert nach:\n" + ziel + "\n\nBitte das Programm jetzt beenden und neu starten. Der bisherige Ordner bleibt als Kopie bestehen:\n" + dd;
        }
        return "";
    }
}

/// <summary>Automationsknoten ohne Kinder: Windows-Bedienhilfen erhalten keine Einzelheiten der Oberfläche (Schnellmodus).</summary>
public sealed class LeerPeer : WindowAutomationPeer
{
    public LeerPeer(Window w) : base(w) { }
    protected override List<AutomationPeer> GetChildrenCore() => new();
}
