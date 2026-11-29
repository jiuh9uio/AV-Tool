using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace AVTool.Core;

/// <summary>Datenzugriffsschicht: lokale SQLite-Datenbank (eine Datei, kein Server).
///
/// Tabellen und Felder entsprechen <see cref="Schema"/>. Datensätze sind <see cref="Row"/>-Objekte mit den Feldnamen.
/// Datenbank-Trigger erzwingen, dass unterzeichnete Vertragsversionen und das Audit-Protokoll
/// nicht verändert oder gelöscht werden können - unabhängig vom Programmcode.</summary>
public static class Db
{
    private static SqliteConnection? _con;
    private static string? _path;

    private static string SqlType(char typ) => typ == 'N' ? "REAL" : "TEXT";

    public static SqliteConnection Con()
    {
        if (_con == null) throw new AppError("Datenbank ist nicht geöffnet.");
        return _con;
    }

    /// <summary>Pfad der geöffneten Datenbank (":memory:" bzw. null, wenn keine geöffnet ist).</summary>
    public static string? Path => _path;

    public static bool IsOpen => _con != null;

    private static List<(string Name, char Typ)> Cols(string tbl)
    {
        if (!Schema.Tables.TryGetValue(tbl, out var cols)) throw new AppError($"Unbekannte Tabelle '{tbl}'");
        return cols;
    }

    private static char TypeOf(string tbl, string feld)
    {
        foreach (var (name, typ) in Cols(tbl))
            if (string.Equals(name, feld, StringComparison.OrdinalIgnoreCase)) return typ;
        throw new AppError($"Unbekanntes Feld '{feld}' in Tabelle '{tbl}'");
    }

    private static string ColName(string tbl, string feld)
    {
        foreach (var (name, _) in Cols(tbl))
            if (string.Equals(name, feld, StringComparison.OrdinalIgnoreCase)) return name;
        throw new AppError($"Unbekanntes Feld '{feld}' in Tabelle '{tbl}'");
    }

    public static string Pk(string tbl) => Cols(tbl)[0].Name;

    private static Row Out(string tbl, SqliteDataReader r)
    {
        var d = new Row();
        for (int i = 0; i < r.FieldCount; i++)
        {
            string k = r.GetName(i);
            object? v = r.IsDBNull(i) ? null : r.GetValue(i);
            char t = TypeOf(tbl, k);
            if (t == 'D') d[k] = Util.ToDate(v);
            else if (t == 'N') d[k] = v == null ? 0.0 : Convert.ToDouble(v, System.Globalization.CultureInfo.InvariantCulture);
            else d[k] = v == null ? "" : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) ?? "";
        }
        return d;
    }

    private static object In(string tbl, string feld, object? v)
    {
        char t = TypeOf(tbl, feld);
        if (t == 'D')
        {
            var d = Util.ToDate(v);
            return d.HasValue ? d.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : DBNull.Value;
        }
        if (t == 'N')
        {
            if (v == null || (v is string s && s.Length == 0)) return DBNull.Value;
            return Util.ToNum(v);
        }
        return v == null ? "" : Util.Str(v);
    }

    // ---------------------------------------------------------------- SQL-Hilfen (Parameter als ?-Platzhalter)
    private static SqliteCommand Cmd(string sql, IReadOnlyList<object?> args)
    {
        var c = Con().CreateCommand();
        var sb = new StringBuilder();
        int n = 0;
        foreach (char ch in sql)
        {
            if (ch == '?') sb.Append("@p").Append(n++);
            else sb.Append(ch);
        }
        c.CommandText = sb.ToString();
        for (int i = 0; i < args.Count; i++) c.Parameters.AddWithValue("@p" + i, args[i] ?? DBNull.Value);
        return c;
    }

    /// <summary>Führt eine SQL-Anweisung aus (Parameter als ?). Liefert die Zahl der betroffenen Zeilen.</summary>
    public static int Execute(string sql, params object?[] args)
    {
        if (sql.Contains("tblConfig", StringComparison.OrdinalIgnoreCase) || sql.StartsWith("ROLLBACK", StringComparison.OrdinalIgnoreCase)) _cfg = null;
        using var c = Cmd(sql, args);
        return c.ExecuteNonQuery();
    }

    /// <summary>Erster Wert der ersten Zeile oder null.</summary>
    public static object? Scalar(string sql, params object?[] args)
    {
        using var c = Cmd(sql, args);
        var v = c.ExecuteScalar();
        return v is DBNull ? null : v;
    }

    private static string Meldung(SqliteException e)
    {
        string m = e.Message;
        int a = m.IndexOf('\''), b = m.LastIndexOf('\'');
        return a >= 0 && b > a ? m.Substring(a + 1, b - a - 1) : m;
    }

    private static bool IsConstraint(SqliteException e) => e.SqliteErrorCode == 19;

    // ---------------------------------------------------------------- Öffnen / Anlegen
    /// <summary>Öffnet die Datenbank; legt sie mit Schema und Stammdaten an, falls sie nicht existiert.</summary>
    public static SqliteConnection OpenDb(string dbPath)
    {
        CloseDb();
        bool mem = dbPath == ":memory:";
        bool neu = mem || !File.Exists(dbPath);
        if (!mem)
        {
            string? dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(dbPath));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        }
        var csb = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false };
        _con = new SqliteConnection(csb.ToString());
        _con.Open();
        _path = dbPath;
        Execute("PRAGMA foreign_keys = ON");
        Scalar(mem ? "PRAGMA journal_mode = MEMORY" : "PRAGMA journal_mode = WAL");
        if (!mem) Execute("PRAGMA synchronous = NORMAL");   // mit WAL sicher gegen Programmabsturz, deutlich schnelleres Schreiben
        if (neu)
        {
            Create();
            SeedAll();
        }
        else
        {
            Migrate();
        }
        return _con;
    }

    public static void CloseDb()
    {
        if (_con != null)
        {
            _con.Close();
            _con.Dispose();
        }
        _con = null;
        _path = null;
        _cfg = null;
    }

    private static void CreateTable(string tbl)
    {
        var defs = new List<string>();
        var cols = Cols(tbl);
        for (int i = 0; i < cols.Count; i++)
            defs.Add($"\"{cols[i].Name}\" {SqlType(cols[i].Typ)}" + (i == 0 ? " PRIMARY KEY" : ""));
        Execute($"CREATE TABLE \"{tbl}\" ({string.Join(", ", defs)})");
    }

    private static void Create()
    {
        foreach (var tbl in Schema.Tables.Keys) CreateTable(tbl);
        foreach (var (tbl, feld) in new[] { ("tblVorgaenge", "KundeID"), ("tblPositionen", "VorgangID"), ("tblVertraege", "VorgangID"),
                     ("tblVertragsklauseln", "VertragID"), ("tblPruefung", "VertragID"), ("tblJournal", "VorgangID"),
                     ("tblZahlungen", "VorgangID"), ("tblVersand", "VorgangID"), ("tblSignaturen", "VertragID"), ("tblKlauseln", "KlauselKey") })
            Execute($"CREATE INDEX \"ix_{tbl}_{feld}\" ON \"{tbl}\" (\"{feld}\")");
        // Unveränderlichkeit unterzeichneter Vertragsversionen
        Execute(@"
    CREATE TRIGGER trg_vertrag_gesperrt_upd BEFORE UPDATE ON tblVertraege WHEN OLD.Gesperrt = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_vertrag_gesperrt_del BEFORE DELETE ON tblVertraege WHEN OLD.Gesperrt = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_klausel_gesperrt_upd BEFORE UPDATE ON tblVertragsklauseln
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = OLD.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_klausel_gesperrt_del BEFORE DELETE ON tblVertragsklauseln
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = OLD.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_klausel_gesperrt_ins BEFORE INSERT ON tblVertragsklauseln
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = NEW.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_sig_gesperrt_upd BEFORE UPDATE ON tblSignaturen
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = OLD.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_sig_gesperrt_del BEFORE DELETE ON tblSignaturen
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = OLD.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_audit_upd BEFORE UPDATE ON tblAudit
    BEGIN SELECT RAISE(ABORT, 'Das Audit-Protokoll ist nicht aenderbar'); END;
    CREATE TRIGGER trg_audit_del BEFORE DELETE ON tblAudit
    BEGIN SELECT RAISE(ABORT, 'Das Audit-Protokoll ist nicht aenderbar'); END;
    ");
    }

    /// <summary>Ergänzt in einer vorhandenen Datenbank fehlende Tabellen, Spalten und Konfigurationswerte (Schemaerweiterungen).</summary>
    private static void Migrate()
    {
        foreach (var tbl in Schema.Tables.Keys)
        {
            if (Scalar("SELECT name FROM sqlite_master WHERE type = 'table' AND name = ?", tbl) == null)
            {
                CreateTable(tbl);
                if (tbl == "tblRegeln") Put(tbl, Seed.Rules);
                continue;
            }
            var vorhanden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var c = Cmd($"PRAGMA table_info(\"{tbl}\")", Array.Empty<object?>()))
            using (var r = c.ExecuteReader())
                while (r.Read()) vorhanden.Add(r.GetString(1));
            foreach (var (name, typ) in Cols(tbl))
                if (!vorhanden.Contains(name))
                {
                    Execute($"ALTER TABLE \"{tbl}\" ADD COLUMN \"{name}\" {SqlType(typ)}");
                    if (tbl == "tblKatalog" && name == "UVP") Execute("UPDATE tblKatalog SET UVP = NettoVK");
                }
        }
        foreach (var r in Seed.Config)
            if (Scalar("SELECT 1 FROM tblConfig WHERE Schluessel = ?", r[0]) == null)
                Execute("INSERT INTO tblConfig (Schluessel, Wert, Gruppe, Beschreibung) VALUES (?, ?, ?, ?)", r[0], r[1], r[2], r[3]);
    }

    private static void Put(string tbl, IEnumerable<object?[]> rows)
    {
        var cols = Cols(tbl);
        foreach (var r in rows)
        {
            var d = new Row();
            for (int i = 0; i < cols.Count && i < r.Length; i++) d[cols[i].Name] = r[i];
            Insert(tbl, d);
        }
    }

    internal static string Resource(string endung)
    {
        var asm = typeof(Db).Assembly;
        string name = asm.GetManifestResourceNames().First(n => n.EndsWith(endung, StringComparison.OrdinalIgnoreCase));
        using var s = asm.GetManifestResourceStream(name)!;
        using var rd = new StreamReader(s, Encoding.UTF8);
        return rd.ReadToEnd();
    }

    internal static byte[] ResourceBytes(string endung)
    {
        var asm = typeof(Db).Assembly;
        string name = asm.GetManifestResourceNames().First(n => n.EndsWith(endung, StringComparison.OrdinalIgnoreCase));
        using var s = asm.GetManifestResourceStream(name)!;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    private static string J(JsonElement e, string name, string ersatz = "")
    {
        if (!e.TryGetProperty(name, out var p)) return ersatz;
        return p.ValueKind switch
        {
            JsonValueKind.String => p.GetString() ?? ersatz,
            JsonValueKind.Number => Util.Str(p.GetDouble()),
            JsonValueKind.Null or JsonValueKind.Undefined => ersatz,
            _ => p.ToString(),
        };
    }

    private static void SeedAll()
    {
        Execute("BEGIN");
        Put("tblConfig", Seed.Config);
        Put("tblBenutzer", Seed.Users);
        Put("tblRaeume", Seed.Rooms);
        Put("tblEventTypen", Seed.EventTypes);
        Put("tblVorlagen", Seed.MailTemplates);
        Put("tblRegeln", Seed.Rules);
        foreach (var k in Seed.Catalog)
            Insert("tblKatalog", new Row
            {
                ["ID"] = k.Id, ["Kategorie"] = k.Kategorie, ["Bezeichnung"] = k.Bezeichnung, ["Beschreibung"] = k.Beschreibung,
                ["Einkaufskosten"] = k.EK, ["Selbstkosten"] = k.SK, ["NettoVK"] = k.NettoVK, ["UStSatz"] = k.USt,
                ["BruttoVK"] = Math.Round(k.NettoVK * (1 + k.USt / 100.0), 2), ["Einheit"] = k.Einheit, ["Mindestmenge"] = k.Mindestmenge,
                ["Zeitabhaengig"] = k.Zeitabhaengig, ["Mindestmarge"] = k.Mindestmarge, ["Klauseln"] = k.Klauseln,
                ["Stornobedingungen"] = k.Storno, ["Kombinationsregeln"] = k.Kombination, ["Ausschlussregeln"] = k.Ausschluss, ["Bild"] = "",
                ["Schnellwahl"] = k.Schnellwahl, ["Aktiv"] = 1, ["UVP"] = k.NettoVK, ["Gang"] = k.Gang, ["Kost"] = k.Kost,
            });
        var heute = DateTime.Today;
        using (var doc = JsonDocument.Parse(Resource("klauseln.json")))
        {
            var klauseln = doc.RootElement.EnumerateArray().OrderBy(e => e.GetProperty("sort").GetDouble()).ToList();
            int i = 0;
            foreach (var k in klauseln)
            {
                i++;
                string rg = k.TryGetProperty("rechtsgrundlagen", out var a) && a.ValueKind == JsonValueKind.Array
                    ? string.Join(";", a.EnumerateArray().Select(x => x.GetString()))
                    : "";
                Insert("tblKlauseln", new Row
                {
                    ["ID"] = i, ["KlauselKey"] = J(k, "key"), ["Version"] = Util.ToNum(J(k, "version", "1")), ["Thema"] = J(k, "thema"),
                    ["Titel"] = J(k, "titel"), ["Text"] = J(k, "text"), ["Bedingung"] = J(k, "bedingung"), ["Ausschluss"] = J(k, "ausschluss"),
                    ["Zielgruppe"] = J(k, "zielgruppe", "ALLE"), ["Rechtsgrundlagen"] = rg, ["Sort"] = k.GetProperty("sort").GetDouble(),
                    ["Pruefstatus"] = J(k, "pruefstatus", "ENTWURF_UNGEPRUEFT"), ["Erlaeuterung"] = J(k, "erlaeuterung"), ["GueltigAb"] = heute,
                    ["Aktiv"] = 1, ["GeaendertVon"] = "Erstbefüllung",
                });
            }
        }
        using (var doc = JsonDocument.Parse(Resource("recht.json")))
        {
            foreach (var r in doc.RootElement.EnumerateArray())
                Insert("tblRecht", new Row
                {
                    ["ID"] = J(r, "id"), ["Gesetz"] = J(r, "gesetz"), ["Paragraf"] = J(r, "paragraf"), ["Absatz"] = J(r, "absatz"),
                    ["Rechtsgebiet"] = J(r, "rechtsgebiet"), ["Kurzinhalt"] = J(r, "kurzinhalt"), ["Anwendungsbereich"] = J(r, "anwendungsbereich"),
                    ["Quelle"] = J(r, "quelle"), ["Stand"] = "", ["LetztePruefung"] = null, ["Verifiziert"] = "NICHT_VERIFIZIERT",
                    ["Rechtsprechung"] = "", ["GeprueftVon"] = "",
                });
        }
        Execute("COMMIT");
    }

    // ---------------------------------------------------------------- CRUD
    public static int NextId(string tbl)
    {
        var v = Scalar($"SELECT COALESCE(MAX(\"{Pk(tbl)}\"), 0) + 1 FROM \"{tbl}\"");
        return (int)Util.ToNum(v);
    }

    /// <summary>Fügt einen Datensatz ein; vergibt bei fehlendem Primärschlüssel eine laufende Nummer. Liefert den Schlüssel
    /// (int bei Zahlenschlüsseln, sonst string).</summary>
    public static object Insert(string tbl, Row daten)
    {
        var d = new Row(daten);
        string p = Pk(tbl);
        bool num = TypeOf(tbl, p) == 'N';
        if (num && !d.B(p)) d[p] = NextId(tbl);
        var cols = d.Keys.ToList();
        var vals = cols.Select(k => (object?)In(tbl, k, d[k])).ToArray();
        Execute($"INSERT INTO \"{tbl}\" ({string.Join(", ", cols.Select(k => "\"" + ColName(tbl, k) + "\""))}) VALUES ({string.Join(", ", cols.Select(_ => "?"))})", vals);
        return num ? (int)Util.ToNum(d[p]) : d.S(p);
    }

    /// <summary>Wie <see cref="Insert"/>, liefert den Zahlenschlüssel als int.</summary>
    public static int InsertId(string tbl, Row daten) => (int)Insert(tbl, daten);

    private static object Key(string tbl, object? key) => In(tbl, Pk(tbl), key);

    public static void Update(string tbl, object? key, Row? d)
    {
        if (d == null || d.Count == 0) return;
        string p = Pk(tbl);
        var cols = d.Keys.Where(k => !string.Equals(k, p, StringComparison.OrdinalIgnoreCase)).ToList();
        if (cols.Count == 0) return;
        var vals = cols.Select(k => (object?)In(tbl, k, d[k])).ToList();
        vals.Add(Key(tbl, key));
        try
        {
            Execute($"UPDATE \"{tbl}\" SET {string.Join(", ", cols.Select(k => "\"" + ColName(tbl, k) + "\" = ?"))} WHERE \"{p}\" = ?", vals.ToArray());
        }
        catch (SqliteException e) when (IsConstraint(e))
        {
            throw new AppError(Meldung(e) + ". Änderungen sind nur über einen Nachtrag möglich.");
        }
    }

    public static Row? Get(string tbl, object? key)
    {
        if (key == null) return null;
        using var c = Cmd($"SELECT * FROM \"{tbl}\" WHERE \"{Pk(tbl)}\" = ?", new[] { (object?)Key(tbl, key) });
        using var r = c.ExecuteReader();
        return r.Read() ? Out(tbl, r) : null;
    }

    /// <summary>Alle Datensätze mit feld = wert (UND-verknüpft), sortiert nach order (Standard: Einfügereihenfolge).</summary>
    public static List<Row> Find(string tbl, Row? where = null, string? order = null)
    {
        string sql = $"SELECT * FROM \"{tbl}\"";
        var vals = new List<object?>();
        if (where != null && where.Count > 0)
        {
            sql += " WHERE " + string.Join(" AND ", where.Keys.Select(k => "\"" + ColName(tbl, k) + "\" = ?"));
            vals.AddRange(where.Select(kv => (object?)In(tbl, kv.Key, kv.Value)));
        }
        sql += !string.IsNullOrEmpty(order) ? " ORDER BY " + order : " ORDER BY rowid";
        var res = new List<Row>();
        using var c = Cmd(sql, vals);
        using var r = c.ExecuteReader();
        while (r.Read()) res.Add(Out(tbl, r));
        return res;
    }

    public static List<Row> AllRows(string tbl, string? order = null) => Find(tbl, null, order);

    public static void Delete(string tbl, object? key)
    {
        try
        {
            Execute($"DELETE FROM \"{tbl}\" WHERE \"{Pk(tbl)}\" = ?", Key(tbl, key));
        }
        catch (SqliteException e) when (IsConstraint(e))
        {
            throw new AppError(Meldung(e));
        }
    }

    public static void DeleteWhere(string tbl, Row where)
    {
        if (where == null || where.Count == 0) throw new AppError("Löschen ohne Bedingung ist nicht zulässig.");
        try
        {
            Execute($"DELETE FROM \"{tbl}\" WHERE " + string.Join(" AND ", where.Keys.Select(k => "\"" + ColName(tbl, k) + "\" = ?")),
                where.Select(kv => (object?)In(tbl, kv.Key, kv.Value)).ToArray());
        }
        catch (SqliteException e) when (IsConstraint(e))
        {
            throw new AppError(Meldung(e));
        }
    }

    public static List<string> Fields(string tbl) => Cols(tbl).Select(c => c.Name).ToList();

    public static char FieldType(string tbl, string feld) => TypeOf(tbl, feld);

    public static bool HasField(string tbl, string feld) => Cols(tbl).Any(c => string.Equals(c.Name, feld, StringComparison.OrdinalIgnoreCase));

    // ---------------------------------------------------------------- Konfiguration
    private static Dictionary<string, string>? _cfg;

    /// <summary>Konfigurationswert; die Werte werden im Arbeitsspeicher gehalten und bei jeder Änderung an tblConfig neu gelesen.</summary>
    public static string Cfg(string key)
    {
        if (_cfg == null)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            using var c = Cmd("SELECT Schluessel, Wert FROM tblConfig", Array.Empty<object?>());
            using var r = c.ExecuteReader();
            while (r.Read())
                d[r.GetString(0)] = r.IsDBNull(1) ? "" : Convert.ToString(r.GetValue(1), System.Globalization.CultureInfo.InvariantCulture) ?? "";
            _cfg = d;
        }
        return _cfg.TryGetValue(key, out var w) ? w : "";
    }

    public static double CfgN(string key) => Util.ToNum(Cfg(key));

    public static void SetCfg(string key, object? wert)
    {
        string w = wert is double d ? d.ToString("R", System.Globalization.CultureInfo.InvariantCulture) : Util.Str(wert);
        if (wert is double d2 && Math.Abs(d2 - Math.Round(d2)) < 1e-9) w = Util.Str(d2);
        if (Scalar("SELECT 1 FROM tblConfig WHERE Schluessel = ?", key) != null)
            Execute("UPDATE tblConfig SET Wert = ? WHERE Schluessel = ?", w, key);
        else
            Execute("INSERT INTO tblConfig (Schluessel, Wert, Gruppe, Beschreibung) VALUES (?, ?, ?, ?)", key, w, "System", "");
    }
}
