using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using AVTool.Core;
using AVTool.Ui;

namespace AVTool.App;

/// <summary>Leistungstest auf dem Gerät: Arbeitsspeicher, Datenträger, Speicherort der Daten, Energiesparmodus.</summary>
public static class Leistung
{
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus { public byte Ac, BatteryFlag, BatteryPercent, SaverFlag; public int LifeTime, FullLifeTime; }
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus s);
    [StructLayout(LayoutKind.Sequential)]
    private struct MemStatus { public uint Length, Load; public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt; }
    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemStatus s);

    public static string DatenZeiger => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AVTool", "datenordner.txt");
    public static Func<double> AnzeigeSpeicher = () => 0;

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

    public static long Datenbank()
    {
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 30; i++) Db.SetCfg("SYS_LEISTUNG_PROBE", i);
        return sw.ElapsedMilliseconds;
    }

    public static List<UiBefund> Messen()
    {
        var res = new List<UiBefund>();
        var p = Process.GetCurrentProcess();
        p.Refresh();
        double ws = p.WorkingSet64 / 1048576.0, anzeige = AnzeigeSpeicher();
        var mem = new MemStatus { Length = (uint)Marshal.SizeOf<MemStatus>() };
        GlobalMemoryStatusEx(ref mem);
        double gesamt = mem.TotalPhys / 1073741824.0, frei = mem.AvailPhys / 1073741824.0;
        string cpuName = "";
        try { cpuName = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString", "")?.ToString()?.Trim() ?? ""; } catch { /* ohne Namen */ }
        res.Add(new("INFO", "Gerät", $"{Environment.ProcessorCount} Kerne, {gesamt:0.#} GB RAM", $"{cpuName}. Frei sind derzeit {frei:0.#} GB Arbeitsspeicher." + (frei < 1 ? " Das ist knapp – andere Programme schließen." : "")));
        res.Add(new(frei < 1 ? "ACHTUNG" : "GUT", "Arbeitsspeicher des Programms", $"{ws + anzeige:0} MB",
            $"Programm {ws:0} MB, Anzeige (Chromium-Engine von Windows) {anzeige:0} MB."));
        var db = Datenbank();
        res.Add(new(db < 150 ? "GUT" : db < 700 ? "ACHTUNG" : "PROBLEM", "Speichern (30 Schreibvorgänge)", db + " ms",
            db < 150 ? "Der Datenträger ist schnell genug." : "Das Speichern ist langsam. Meist liegt der Datenordner auf einem langsamen oder synchronisierten Laufwerk."));
        var daten = App.DataDir();
        if (Fern(daten, out var grund))
            res.Add(new("PROBLEM", "Speicherort der Daten", grund, $"Der Datenordner »{daten}« {grund}. Jede Eingabe wird dann zusätzlich abgeglichen bzw. langsam geschrieben – das bremst und gefährdet die Datenbank.", "DATEN_LOKAL", "Daten auf dieses Gerät verschieben"));
        else res.Add(new("GUT", "Speicherort der Daten", "lokal", daten));
        var exe = Environment.ProcessPath ?? "";
        if (Fern(exe, out grund))
            res.Add(new("ACHTUNG", "Speicherort des Programms", grund, $"Die Programmdatei {grund}. Der Start dauert dadurch lange. Abhilfe: AVTool.exe in einen Ordner auf dem Gerät kopieren, z. B. C:\\AVTool."));
        if (GetSystemPowerStatus(out var ps))
        {
            if (ps.SaverFlag == 1) res.Add(new("ACHTUNG", "Energiesparmodus", "eingeschaltet", "Windows drosselt im Energiesparmodus Prozessor und Grafik. Abhilfe: Netzteil anschließen oder den Energiesparmodus in den Windows-Einstellungen ausschalten."));
            else res.Add(new("GUT", "Energiesparmodus", ps.Ac == 1 ? "aus, am Netz" : "aus, Akkubetrieb", ""));
        }
        return res;
    }

    public static string AlsText(IEnumerable<UiBefund> b) => string.Join("\n", b.Select(x => $"[{x.Ampel}] {x.Titel}: {x.Wert} – {x.Text}"));

    public static string Anwenden(string fix)
    {
        if (fix != "DATEN_LOKAL") return "";
        Security.Require("RICHTLINIEN");
        string dd = App.DataDir();
        var ziel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AVTool-Daten");
        if (Directory.Exists(ziel) && Directory.EnumerateFileSystemEntries(ziel).Any()) throw new AppError("Im Zielordner liegen bereits Daten: " + ziel + "\nBitte diesen Ordner zuerst prüfen bzw. umbenennen.");
        try { Backup.BackupNow(); } catch { /* der bisherige Ordner bleibt ohnehin bestehen */ }
        Db.Execute("PRAGMA wal_checkpoint(TRUNCATE)");
        foreach (var f in Directory.GetFiles(dd, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(dd, f);
            if (rel.StartsWith("webansicht")) continue;     // Zwischenspeicher der Anzeige
            var z = Path.Combine(ziel, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(z)!);
            File.Copy(f, z, true);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(DatenZeiger)!);
        File.WriteAllText(DatenZeiger, ziel);
        Audit.LogEvent("DATENORDNER_VERSCHOBEN", "System", "", dd + " -> " + ziel);
        return "Die Daten wurden kopiert nach:\n" + ziel + "\n\nBitte das Programm jetzt beenden und neu starten. Der bisherige Ordner bleibt als Kopie bestehen:\n" + dd;
    }
}
