using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using AVTool.Core;

namespace AVTool.Ui;

/// <summary>Argumente eines Aufrufs (JSON-Objekt) mit bequemen, fehlertoleranten Zugriffen.</summary>
public readonly struct A
{
    private readonly JsonElement _e;
    public A(JsonElement e) { _e = e; }
    public JsonElement El => _e;
    public bool IsObject => _e.ValueKind == JsonValueKind.Object;

    public bool Has(string k) => IsObject && _e.TryGetProperty(k, out var v) && v.ValueKind != JsonValueKind.Null && v.ValueKind != JsonValueKind.Undefined;
    private JsonElement? P(string k) => IsObject && _e.TryGetProperty(k, out var v) ? v : null;

    public static string Str(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.String => v.GetString() ?? "",
        JsonValueKind.Number => Util.Str(v.GetDouble()),
        JsonValueKind.True => "1",
        JsonValueKind.False => "0",
        _ => "",
    };
    public static double Num(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number => v.GetDouble(),
        JsonValueKind.String => Util.ToNum(v.GetString()),
        JsonValueKind.True => 1,
        _ => 0,
    };
    public static bool Bool(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.Number => v.GetDouble() != 0,
        JsonValueKind.String => v.GetString() is "1" or "true" or "ja",
        _ => false,
    };

    public string S(string k, string def = "") { var p = P(k); return p.HasValue && p.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) ? Str(p.Value) : def; }
    public double N(string k) { var p = P(k); return p.HasValue ? Num(p.Value) : 0; }
    public int I(string k, int def = 0) { var p = P(k); return p.HasValue && p.Value.ValueKind is JsonValueKind.Number or JsonValueKind.String ? (int)Math.Round(Num(p!.Value)) : def; }
    public bool B(string k) { var p = P(k); return p.HasValue && Bool(p.Value); }
    public A Obj(string k) { var p = P(k); return new A(p ?? default); }
    public IEnumerable<A> Arr(string k)
    {
        var p = P(k);
        if (p.HasValue && p.Value.ValueKind == JsonValueKind.Array) foreach (var x in p.Value.EnumerateArray()) yield return new A(x);
    }
    public IEnumerable<(string Name, JsonElement Value)> Props()
    {
        if (IsObject) foreach (var p in _e.EnumerateObject()) yield return (p.Name, p.Value);
    }
}

/// <summary>Schnittstelle zwischen der HTML-Oberfläche und dem Kern. Ein Aufruf = eine JSON-Nachricht hinein, eine heraus.
/// Die gesamte Darstellungslogik (was ist in welchem Modus sichtbar, Texte, formatierte Beträge) liegt hier – die Oberfläche zeigt nur an.</summary>
public static partial class UiApi
{
    /// <summary>Fensterprogramm (Dateien öffnen, Auswahldialoge, Beenden). Standard: ohne Fenster.</summary>
    public static IUiHost Host { get; set; } = new NullHost();

    private static readonly object Gate = new();
    private static readonly Dictionary<string, Func<A, object?>> M = new(StringComparer.Ordinal);
    private static readonly HashSet<string> OhneAnmeldung = new() { "app.boot", "app.start", "auth.login", "app.quit" };
    /// <summary>Im Kundenmodus erreichbare Aufrufe (alles andere ist intern).</summary>
    private static readonly string[] KundenPraefixe = { "app.", "auth.", "vorgang.", "vertrag.", "abschluss.", "mail.prepare", "mail.send" };
    private static string _kundenVid = "";

    /// <summary>Auffällig langsame Aufrufe (≥ 120 ms) seit Programmstart – Anzeige im Leistungstest.</summary>
    public static readonly List<string> LangsameAktionen = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new DatumConverter() },
    };

    private sealed class DatumConverter : JsonConverter<DateTime>
    {
        public override DateTime Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) => Util.ToDate(reader.GetString()) ?? default;
        public override void Write(Utf8JsonWriter w, DateTime v, JsonSerializerOptions o) => w.WriteStringValue(v.ToString("yyyy-MM-dd"));
    }

    static UiApi()
    {
        RegApp();
        RegMail();
        RegListen();
        RegVorgang();
        RegVertrag();
        RegStamm();
        RegSetup();
        RegTable();
    }

    /// <summary>Alle bekannten Aufrufe (für Tests und Dokumentation).</summary>
    public static IReadOnlyCollection<string> Methods => M.Keys;

    /// <summary>Führt einen Aufruf aus. Liefert immer JSON: {"ok":true,"result":…} oder {"ok":false,"error":"…","kind":"app|auth|bug"}; wirft nie.</summary>
    public static string Call(string method, string argsJson)
    {
        var sw = Stopwatch.StartNew();
        string res;
        lock (Gate)
        {
            try
            {
                if (!M.TryGetValue(method ?? "", out var f)) return Fehler("Unbekannter Aufruf: " + method, "bug");
                if (!Db.IsOpen) return Fehler("Die Datenbank ist nicht geöffnet.", "bug");
                if (!OhneAnmeldung.Contains(method!) && Security.UserName.Length == 0) return Fehler("Bitte zuerst anmelden.", "auth");
                if (Security.Kundenmodus && !KundenPraefixe.Any(p => method!.StartsWith(p, StringComparison.Ordinal)))
                    return Fehler("Im Kundenmodus nicht verfügbar. Bitte zuerst den Kundenmodus mit der PIN verlassen.", "app");
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson);
                var a = new A(doc.RootElement);
                if (Security.Kundenmodus && _kundenVid.Length > 0 && a.Has("vid") && a.S("vid") != _kundenVid)
                    return Fehler("Im Kundenmodus ist nur der geöffnete Vorgang erreichbar.", "app");
                var r = f(a);
                res = JsonSerializer.Serialize(new Dictionary<string, object?> { ["ok"] = true, ["result"] = r }, Json);
            }
            catch (AppError e) { res = Fehler(e.Message, "app"); }
            catch (JsonException e) { res = Fehler("Ungültige Anfrage: " + e.Message, "bug"); }
            catch (Exception e)
            {
                try { Audit.LogEvent("FEHLER", "UI", method ?? "", e.ToString()); } catch { /* Protokoll nicht verfügbar */ }
                res = Fehler("Unerwarteter Fehler: " + e.Message, "bug");
            }
        }
        if (sw.ElapsedMilliseconds >= 120) Langsam(method ?? "", sw.ElapsedMilliseconds);
        return res;
    }

    /// <summary>Bequemer Einstieg für das Fensterprogramm: nimmt die Nachricht der Oberfläche als JSON
    /// ({"id":1,"method":"…","args":{…}}) entgegen und liefert die Antwort ({"id":1,"ok":true,"result":…} bzw.
    /// {"id":1,"ok":false,"error":"…","kind":"…"}). Für Nachrichten ohne "method" (z. B. Selbsttest) wird null geliefert.</summary>
    public static string? HandleMessage(string messageJson)
    {
        string method, args, id;
        try
        {
            using var doc = JsonDocument.Parse(messageJson);
            var e = doc.RootElement;
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty("method", out var m) || m.ValueKind != JsonValueKind.String) return null;
            method = m.GetString() ?? "";
            args = e.TryGetProperty("args", out var a) && a.ValueKind == JsonValueKind.Object ? a.GetRawText() : "{}";
            id = e.TryGetProperty("id", out var i) ? i.GetRawText() : "null";
        }
        catch (JsonException) { return null; }
        var res = Call(method, args);
        return "{\"id\":" + id + "," + res[1..];
    }

    private static string Fehler(string text, string kind) =>
        JsonSerializer.Serialize(new Dictionary<string, object?> { ["ok"] = false, ["error"] = text, ["kind"] = kind }, Json);

    private static void Langsam(string name, long ms)
    {
        var z = $"{DateTime.Now:HH:mm:ss}  {ms,5} ms  {name}";
        lock (LangsameAktionen)
        {
            LangsameAktionen.Add(z);
            if (LangsameAktionen.Count > 200) LangsameAktionen.RemoveAt(0);
        }
        try { File.AppendAllText(Path.Combine(Host.DataDir, "leistung.log"), z + Environment.NewLine); } catch { /* Diagnose ist optional */ }
    }

    // ---------------------------------------------------------------- Helfer
    private static string Eur(double d) => Util.FmtEuro(d);
    private static bool Intern => Security.Can("INTERN_SEHEN");
    private static string StufeText(string s) => s switch { "ROT" => "Rot", "ORANGE" => "Orange", "GELB" => "Gelb", "GRAU" => "Grau", "GRUEN" => "Grün", _ => s };
    private static string Iso(DateTime? d) => d.HasValue ? d.Value.ToString("yyyy-MM-dd") : "";

    private static void Open(string pfad)
    {
        if (string.IsNullOrEmpty(pfad) || !File.Exists(pfad)) throw new AppError("Datei nicht gefunden: " + pfad);
        Host.OpenFile(pfad);
    }

    /// <summary>Komplett neu beginnen (Standardablauf für <see cref="IUiHost.StartFresh"/>): Sicherung, bisherige Datenbank umbenennen
    /// (bleibt erhalten), leere Datenbank anlegen, als Administrator anmelden. Rückgabe: Pfad der bisherigen Datenbank.</summary>
    public static string StartFreshDefault()
    {
        Security.Require("RICHTLINIEN");
        try { Backup.BackupNow(); } catch { /* die alte Datei bleibt ohnehin erhalten */ }
        var pfad = Db.Path!;
        string alt;
        if (pfad == ":memory:")
        {
            Db.CloseDb();
            Db.OpenDb(pfad);
            alt = "(Arbeitsspeicher)";
        }
        else
        {
            alt = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(pfad))!, $"avtool_bis_{DateTime.Now:yyyy-MM-dd_HHmmss}.db");
            Db.CloseDb();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            foreach (var ext in new[] { "-wal", "-shm" }) if (File.Exists(pfad + ext)) File.Delete(pfad + ext);
            File.Move(pfad, alt);
            Db.OpenDb(pfad);
        }
        Paths.EnsureFolders();
        Setup.BeispieleEntfernen(true);
        try { LegalKb.SyncFromData(); } catch (Exception ex) { Audit.LogEvent("FEHLER", "Rechtsdatenbank", "", ex.Message); }
        Security.Login("Administrator", "0000");
        return alt;
    }

    // ================================================================ Anmeldung, Rahmen, Übersicht
    private static Dictionary<string, object?> Session() => new()
    {
        ["loggedIn"] = Security.UserName.Length > 0,
        ["user"] = Security.UserName,
        ["role"] = Security.UserRole,
        ["kundenmodus"] = Security.Kundenmodus,
        ["intern"] = Intern,
        ["rechte"] = new { richtlinien = Security.Can("RICHTLINIEN"), katalog = Security.Can("KATALOG_PFLEGEN"), benutzer = Security.Can("BENUTZER") },
        ["eingerichtet"] = Setup.Eingerichtet,
        ["users"] = Db.AllRows("tblBenutzer").Where(u => u.N("Aktiv") == 1).Select(u => u.S("Name")).ToList(),
        ["version"] = Host.Version,
    };

    private static string Erinnerungen()
    {
        var z = new List<string>();
        foreach (var (code, text) in new[] { ("ANGEBOT_LAEUFT_AB", "Angebot(e) laufen in den nächsten 7 Tagen ab oder sind abgelaufen"), ("UNTERSCHRIFT_OFFEN", "Vertrag/Verträge warten auf die Unterschrift"),
                     ("ANZAHLUNG_OFFEN", "Anzahlung(en) sind offen"), ("RISIKO", "Vertrags-/Stornorisiko(en)") })
        {
            var n = Agreement.KpiList(code).Count;
            if (n > 0) z.Add($"•  {n} {text}");
        }
        if (Mail.QueueCount() > 0) z.Add($"•  {Mail.QueueCount()} E-Mail(s) in der Versandwarteschlange");
        return z.Count > 0 ? "Erinnerungen\n\n" + string.Join("\n", z) + "\n\nDetails in der Übersicht." : "";
    }

    private static readonly (string Code, string Titel, bool Kritisch)[] Kpis =
    {
        ("OFFENE_ABSPRACHEN", "Offene Absprachen", false), ("UNBESTAETIGT", "Unbestätigte Veranstaltungen", false),
        ("UNTERSCHRIFT_OFFEN", "Ausstehende Unterschriften", false), ("ANSTEHEND", "Anstehend in 30 Tagen", false),
        ("ANZAHLUNG_OFFEN", "Offene Anzahlungen", false), ("ANGEBOT_LAEUFT_AB", "Auslaufende Angebotsfristen", true),
        ("RECHT_WARNUNG", "Rechtliche Warnmeldungen", true), ("UNRENTABEL", "Unrentable Veranstaltungen", true),
        ("UMSATZ", "Erwarteter Umsatz netto", false), ("RISIKO", "Vertrags- und Stornorisiken", true),
    };

    private static void RegApp()
    {
        M["app.boot"] = _ => Session();
        // Programmstart: Im Einzelplatzbetrieb (SYS_OHNE_ANMELDUNG = 1) ohne Anmeldebildschirm direkt als Administrator.
        M["app.start"] = _ =>
        {
            var meldungen = new List<string>();
            bool einrichtung = false, auto = false;
            if (Security.UserName.Length == 0 && Db.Cfg("SYS_OHNE_ANMELDUNG") == "1")
            {
                var u = Db.AllRows("tblBenutzer", "ID").FirstOrDefault(x => x.N("Aktiv") == 1 && x.S("Rolle") == "ADMIN");
                if (u != null)
                {
                    Security.SetSession(u.S("Name"), "ADMIN", false);
                    _kundenVid = "";
                    auto = true;
                    Audit.LogEvent("ANMELDUNG", "Benutzer", u.S("Name"), "ohne PIN (Einzelplatz)");
                    try { Backup.AutoBackupIfDue(); } catch { /* Sicherung ist für den Start nicht kritisch */ }
                    einrichtung = !Setup.Eingerichtet;
                    if (!einrichtung) { var e = Erinnerungen(); if (e.Length > 0) meldungen.Add(e); }
                }
            }
            var s = Session();
            s["ohneAnmeldung"] = Db.Cfg("SYS_OHNE_ANMELDUNG") == "1";
            return new { session = s, meldungen, einrichtung, auto };
        };

        M["settings.anmeldung"] = a =>
        {
            Security.Require("BENUTZER");
            if (a.Has("an")) { Db.SetCfg("SYS_OHNE_ANMELDUNG", a.B("an") ? "0" : "1"); Audit.LogEvent("ANMELDUNG_EINSTELLUNG", "System", "", a.B("an") ? "mit PIN" : "ohne PIN"); }
            bool mitPin = Db.Cfg("SYS_OHNE_ANMELDUNG") != "1";
            return new { mitPin, text = mitPin ? "Beim Start wird nach Benutzer und PIN gefragt." : "Das Programm startet ohne Anmeldung direkt in der Übersicht." };
        };

        // Zugriff vom iPad/Handy im eigenen WLAN (eingebauter Server des Fensterprogramms)
        M["lan.get"] = a =>
        {
            Security.Require("RICHTLINIEN");
            return Host.Lan(a.Has("an") ? a.B("an") : null, a.B("neu"));
        };

        M["app.quit"] = _ => { Host.Quit(); return true; };

        M["auth.login"] = a =>
        {
            if (!Security.Login(a.S("name"), a.S("pin"))) throw new AppError("Anmeldung fehlgeschlagen. Bitte Benutzer und PIN prüfen.");
            _kundenVid = "";
            try { Backup.AutoBackupIfDue(); } catch { /* Sicherung ist für die Anmeldung nicht kritisch */ }
            var meldungen = new List<string>();
            if (Security.IsDefaultPin(Security.UserName)) meldungen.Add("Sie verwenden noch die Start-PIN 0000. Bitte ändern Sie die PIN unter »Einstellungen > Benutzer und PIN«.");
            var einrichtung = !Setup.Eingerichtet && Security.Can("RICHTLINIEN");
            if (!einrichtung) { var e = Erinnerungen(); if (e.Length > 0) meldungen.Add(e); }
            return new { session = Session(), meldungen, einrichtung };
        };

        M["auth.logout"] = _ => { Security.SetSession("", ""); _kundenVid = ""; return Session(); };

        // Kundenmodus: Einschalten jederzeit, Verlassen nur mit der PIN des angemeldeten Benutzers.
        M["auth.kundenmodus"] = a =>
        {
            if (a.B("an"))
            {
                Security.SetSession(Security.UserName, Security.UserRole, true);
                _kundenVid = a.S("vid");
            }
            else if (Security.Kundenmodus)
            {
                if (!Security.CheckPin(Security.UserName, a.S("pin"))) throw new AppError("PIN falsch.");
                Security.SetSession(Security.UserName, Security.UserRole, false);
                _kundenVid = "";
            }
            return Session();
        };

        M["dashboard.get"] = _ =>
        {
            var kpis = new List<object>();
            foreach (var (code, titel, kritisch) in Kpis)
            {
                if (code == "UMSATZ")
                {
                    kpis.Add(new { code, titel, wert = Eur(Agreement.ErwarteterUmsatz()), kritisch = false, n = 0, liste = Agreement.KpiList(code).Take(300).Select(e => new { vid = e.Vid, text = e.Text }).ToList() });
                    continue;
                }
                var l = Agreement.KpiList(code);
                kpis.Add(new { code, titel, wert = l.Count.ToString(), kritisch = kritisch && l.Count > 0, n = l.Count, liste = l.Take(300).Select(e => new { vid = e.Vid, text = e.Text }).ToList() });
            }
            var de = new System.Globalization.CultureInfo("de-DE");
            var kunden = Db.AllRows("tblKunden").ToDictionary(k => k.I("ID"));
            var naechste = Db.AllRows("tblVorgaenge")
                .Where(v => v.D("Datum") >= DateTime.Today && !v.S("Status").StartsWith("Storn", StringComparison.OrdinalIgnoreCase))
                .OrderBy(v => v.D("Datum")).ThenBy(v => v.S("Beginn")).Take(12).Select(v =>
                {
                    var d = v.D("Datum")!.Value;
                    var tage = (int)(d - DateTime.Today).TotalDays;
                    return new
                    {
                        vid = v.S("ID"), tag = d.Day.ToString("00"), monat = d.ToString("MMM", de).TrimEnd('.'), wochentag = d.ToString("dddd", de),
                        titel = v.S("Veranstaltungsart"), kunde = Agreement.KundenName(kunden.TryGetValue(v.I("KundeID"), out var k) ? k : new Row()),
                        zeit = v.S("Beginn").Length > 0 ? v.S("Beginn") + " Uhr" : "", personen = v.I("Personen") > 0 ? v.I("Personen") + " Personen" : "",
                        status = v.S("Status"), bald = tage <= 7,
                        @in = tage == 0 ? "heute" : tage == 1 ? "morgen" : $"in {tage} Tagen",
                    };
                }).ToList();
            var wichtig = new List<object>();
            foreach (var (code, text) in new[] { ("UNTERSCHRIFT_OFFEN", "Vertrag wartet auf die Unterschrift|Verträge warten auf die Unterschrift"), ("ANZAHLUNG_OFFEN", "Anzahlung ist offen|Anzahlungen sind offen"),
                         ("ANGEBOT_LAEUFT_AB", "Angebot läuft bald ab oder ist abgelaufen|Angebote laufen bald ab oder sind abgelaufen"), ("UNBESTAETIGT", "Veranstaltung ist noch nicht bestätigt|Veranstaltungen sind noch nicht bestätigt"),
                         ("RISIKO", "Vertrags- oder Stornorisiko|Vertrags- oder Stornorisiken") })
            {
                var n = Agreement.KpiList(code).Count;
                if (n > 0) wichtig.Add(new { code, n, text = text.Split('|')[n == 1 ? 0 : 1] });
            }
            var stunde = DateTime.Now.Hour;
            return new
            {
                datum = DateTime.Today.ToString("dddd, d. MMMM yyyy", de),
                gruss = stunde < 11 ? "Guten Morgen" : stunde < 18 ? "Guten Tag" : "Guten Abend",
                naechste, wichtig,
                kpis,
                queue = Mail.QueueCount(),
                offen = Security.Can("RICHTLINIEN") ? Setup.Offen() : new List<string>(),
            };
        };
        M["dashboard.backup"] = _ => new { meldung = "Datensicherung erstellt:\n" + Backup.BackupNow(true) };
        M["dashboard.erinnerungen"] = _ => new { meldung = Erinnerungen() };

        M["mail.queue"] = a =>
        {
            var n = Mail.QueueCount();
            if (!a.B("senden"))
                return new { n, meldung = n == 0 ? "Die Versandwarteschlange ist leer." : $"{n} E-Mail(s) warten auf den Versand. Jetzt senden? (Internetverbindung erforderlich)" };
            return new { n, meldung = Mail.SendQueued() };
        };

        M["vorgaenge.list"] = _ =>
        {
            var kunden = Db.AllRows("tblKunden").ToDictionary(k => k.I("ID"));
            var rows = new List<object>();
            foreach (var v in Enumerable.Reverse(Db.AllRows("tblVorgaenge")))
            {
                var kunde = Agreement.KundenName(kunden.TryGetValue(v.I("KundeID"), out var k) ? k : new Row());
                rows.Add(new
                {
                    vid = v.S("ID"), datum = Util.FmtDate(v["Datum"]), art = v.S("Veranstaltungsart"), kunde, status = v.S("Status"),
                    pers = v.I("Personen") > 0 ? v.I("Personen") + " Pers." : "",
                    such = $"{v.S("ID")} {kunde} {v.S("Veranstaltungsart")} {v.S("Status")}".ToLowerInvariant(),
                });
            }
            return new { rows };
        };

        M["vorgang.neuInfo"] = _ => new
        {
            arten = Db.AllRows("tblEventTypen").Select(r => r.S("Art")).ToList(),
            kunden = Enumerable.Reverse(Db.AllRows("tblKunden")).Where(k => k.N("Anonymisiert") != 1)
                .Select(k => new { id = k.I("ID"), name = Agreement.KundenName(k) }).Where(k => k.name.Trim().Length > 0).ToList(),
        };
        M["vorgang.neu"] = a =>
        {
            var typ = a.S("typ", "B2C");
            if (typ is not ("B2C" or "B2B" or "OEFF")) typ = "B2C";
            var kid = a.I("kundeId");
            if (kid == 0) kid = Agreement.NewKunde(new Row { ["Typ"] = typ, ["Kaufmann"] = typ == "OEFF" ? 1 : 0 });
            return new { vid = Agreement.NewVorgang(kid, a.S("art")) };
        };
    }
}
