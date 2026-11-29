using Microsoft.Data.Sqlite;
using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Automatische lokale Datensicherung der Datenbank (konsistente Kopie über die SQLite-Backup-Funktion)
/// sowie optionale Sicherung auf einen externen Datenträger.</summary>
public static class Backup
{
    private static void CopyDb(string ziel)
    {
        var csb = new SqliteConnectionStringBuilder { DataSource = ziel, Pooling = false };
        using var dst = new SqliteConnection(csb.ToString());
        dst.Open();
        Db.Con().BackupDatabase(dst);
    }

    /// <summary>Erstellt eine Sicherung. Rückgabe: Hinweistext mit Pfad.</summary>
    public static string BackupNow(bool mitExtern = true)
    {
        string name = $"AVTool_Sicherung_{FileStamp()}.db";
        string ziel = Path.Combine(Paths.BereichsOrdner("Datensicherungen"), name);
        CopyDb(ziel);
        Db.SetCfg("SYS_LETZTES_BACKUP", IsoStamp());
        Audit.LogEvent("BACKUP", "System", ziel);
        Prune();
        string text = ziel;
        string ext = Db.Cfg("PFAD_BACKUP_EXTERN");
        if (mitExtern && ext.Length > 0)
        {
            try
            {
                if (!Directory.Exists(ext)) throw new IOException("Externer Sicherungsordner nicht erreichbar");
                File.Copy(ziel, Path.Combine(ext, name), true);
                Audit.LogEvent("BACKUP_EXTERN", "System", Path.Combine(ext, name));
                text += "\nZusätzlich: " + Path.Combine(ext, name);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Audit.LogEvent("BACKUP_EXTERN_FEHLER", "System", ext, e.Message);
                text += $"\nACHTUNG: Externe Sicherung fehlgeschlagen ({e.Message}).";
            }
        }
        return text;
    }

    /// <summary>Sicherung der Datenbank in einen frei gewählten Ordner. Rückgabe: Pfad der Sicherungsdatei.</summary>
    public static string BackupTo(string ordner)
    {
        if (!Directory.Exists(ordner)) throw new AppError("Ordner nicht gefunden: " + ordner);
        string ziel = Path.Combine(ordner, $"AVTool_Sicherung_{FileStamp()}.db");
        if (File.Exists(ziel)) ziel = Path.Combine(ordner, $"AVTool_Sicherung_{FileStamp()}_{Guid.NewGuid().ToString("N").Substring(0, 4)}.db");
        CopyDb(ziel);
        Audit.LogEvent("BACKUP_EXTERN", "System", ziel);
        return ziel;
    }

    private static void Prune()
    {
        int behalten = Math.Max(3, (int)Db.CfgN("POL_BACKUP_ANZAHL"));
        var dateien = Directory.GetFiles(Paths.BereichsOrdner("Datensicherungen"), "AVTool_Sicherung_*.db").OrderBy(f => f, StringComparer.Ordinal).ToList();
        for (int i = 0; i < dateien.Count - behalten; i++)
        {
            try { File.Delete(dateien[i]); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Tägliche automatische Sicherung beim Start.</summary>
    public static void AutoBackupIfDue()
    {
        string letzte = Db.Cfg("SYS_LETZTES_BACKUP");
        if (letzte.Length > 10) letzte = letzte.Substring(0, 10);
        if (letzte != IsoStamp().Substring(0, 10))
        {
            try { BackupNow(true); }
            catch (Exception) { }
        }
    }
}
