using AVTool.Core;

namespace AVTool.Ui;

/// <summary>Ein Messergebnis des Leistungstests des Geräts. Ampel: GUT | ACHTUNG | PROBLEM | INFO.
/// Fix: Kennung einer angebotenen Abhilfe (leer = keine), FixText: Beschriftung der Schaltfläche.</summary>
public sealed record UiBefund(string Ampel, string Titel, string Wert, string Text, string Fix = "", string FixText = "");

/// <summary>Alles, was die Oberfläche vom Fensterprogramm (Windows) braucht. Die Oberfläche selbst ist plattformunabhängig.</summary>
public interface IUiHost
{
    /// <summary>Datenordner (Datenbank, Protokolle, Prüfliste).</summary>
    string DataDir { get; }
    /// <summary>Datei mit dem zugeordneten Programm öffnen (PDF, Ordner).</summary>
    void OpenFile(string path);
    /// <summary>Datei drucken (PDF): Druckdialog des Systems zeigen. Standard: wie <see cref="OpenFile"/> (dort lässt sich drucken).</summary>
    void PrintFile(string path) => OpenFile(path);
    /// <summary>Ordnerauswahl; null = abgebrochen.</summary>
    string? PickFolder(string title);
    /// <summary>Dateiauswahl (filter im Windows-Format, z. B. "CSV (*.csv)|*.csv"); null = abgebrochen.</summary>
    string? PickFile(string title, string filter);
    /// <summary>Programm beenden.</summary>
    void Quit();
    /// <summary>Hinweistext, falls eine Abhilfe des Leistungstests erst nach einem Neustart wirkt ("" = keiner).</summary>
    string RestartRequiredNote { get; }
    /// <summary>Einfache Gerätediagnose als Name → Wert (wird als Info-Zeilen angezeigt).</summary>
    IDictionary<string, string> Diagnose();
    /// <summary>Komplett neu beginnen: bisherige Datenbank umbenennen, leere anlegen, als Administrator anmelden.
    /// Rückgabe: Pfad der bisherigen Datenbank. Standard: <see cref="UiApi.StartFreshDefault"/>.</summary>
    string StartFresh();

    /// <summary>Ausführlicher Leistungstest mit Ampel und Abhilfe (optional).</summary>
    IReadOnlyList<UiBefund> Befunde(bool schnell) => Array.Empty<UiBefund>();
    /// <summary>Wendet eine Abhilfe des Leistungstests an; Rückgabe: Meldung für den Benutzer.</summary>
    string ApplyFix(string fix) => "";
    /// <summary>Zugriff im eigenen Netzwerk (iPad/Handy im WLAN): Zustand lesen, ein-/ausschalten, neuen Zugangscode erzeugen.
    /// Rückgabe: verfuegbar, an, url (mit Zugangscode), adresse, qr (SVG), hinweis.</summary>
    IDictionary<string, object?> Lan(bool? an = null, bool neuerCode = false) => new Dictionary<string, object?> { ["verfuegbar"] = false };
    /// <summary>Programmversion für die Anzeige.</summary>
    string Version => typeof(UiApi).Assembly.GetName().Version?.ToString() ?? "";
}

/// <summary>Host ohne Fenster (Tests, Entwicklung): merkt sich geöffnete Dateien, Dialoge liefern vorgegebene Antworten.</summary>
public class NullHost : IUiHost
{
    public string DataDir { get; set; } = Path.GetTempPath();
    public List<string> Opened { get; } = new();
    public string? FolderAnswer { get; set; }
    public string? FileAnswer { get; set; }
    public bool QuitCalled { get; private set; }
    public List<string> Printed { get; } = new();
    public virtual void OpenFile(string path) => Opened.Add(path);
    public virtual void PrintFile(string path) => Printed.Add(path);
    public virtual string? PickFolder(string title) => FolderAnswer;
    public virtual string? PickFile(string title, string filter) => FileAnswer;
    public virtual void Quit() => QuitCalled = true;
    public virtual string RestartRequiredNote => "";
    public virtual IDictionary<string, string> Diagnose() => new Dictionary<string, string>
    {
        ["Betriebssystem"] = Environment.OSVersion.ToString(),
        ["Prozessorkerne"] = Environment.ProcessorCount.ToString(),
        ["Datenbank"] = Db.Path ?? "",
    };
    public virtual string StartFresh() => UiApi.StartFreshDefault();
}
