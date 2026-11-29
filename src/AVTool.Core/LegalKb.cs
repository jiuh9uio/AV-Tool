using System.Text;

namespace AVTool.Core;

/// <summary>Legal Knowledge Base: lokal gespeicherte, erweiterbare Rechtsdatenbank (tblRecht, tblRechtsprechung).
///
/// Die Erstbefüllung ist NICHT verifiziert. Eine Rechtsgrundlage gilt erst als verifiziert, wenn ein Benutzer sie
/// gegen die amtliche Quelle geprüft und dies dokumentiert hat. Das System nimmt selbst keine Verifizierung vor.</summary>
public static class LegalKb
{
    public const string StUnverifiziert = "NICHT_VERIFIZIERT";
    public const string StGeprueft = "MANUELL_GEPRUEFT";
    /// <summary>Gleichbedeutend mit <see cref="StUnverifiziert"/> bzw. <see cref="StGeprueft"/> (Schreibweise der Vorlage).</summary>
    public const string ST_UNVERIFIZIERT = StUnverifiziert;
    public const string ST_GEPRUEFT = StGeprueft;
    private static readonly string[] ImportFelder = { "ID", "Gesetz", "Paragraf", "Absatz", "Rechtsgebiet", "Kurzinhalt", "Anwendungsbereich", "Quelle", "Rechtsprechung" };

    public static bool Exists(string rid) => Db.Get("tblRecht", rid) != null;

    /// <summary>Status einer Rechtsgrundlage: OK | UNVERIFIZIERT | VERALTET | FEHLT</summary>
    public static string Status(string rid)
    {
        var r = Db.Get("tblRecht", rid);
        if (r == null) return "FEHLT";
        DateTime? lp = r.D("LetztePruefung");
        if (r.S("Verifiziert") != StGeprueft || !lp.HasValue) return "UNVERIFIZIERT";
        if ((DateTime.Today - lp.Value).Days > (int)Db.CfgN("POL_RECHT_PRUEFINTERVALL_TAGE")) return "VERALTET";
        return "OK";
    }

    private static List<string> Ids(string? ids)
        => (ids ?? "").Split(';').Select(p => p.Trim()).Where(p => p.Length > 0).ToList();

    /// <summary>Schlechtester Status einer mit ; getrennten Liste von Rechtsgrundlagen.</summary>
    public static string StatusOfList(string? ids)
    {
        var lst = Ids(ids);
        if (lst.Count == 0) return "KEINE";
        string worst = "OK";
        foreach (var p in lst)
        {
            string s = Status(p);
            if (s == "FEHLT") worst = "FEHLT";
            else if (s == "UNVERIFIZIERT" && worst != "FEHLT") worst = "UNVERIFIZIERT";
            else if (s == "VERALTET" && worst == "OK") worst = "VERALTET";
        }
        return worst;
    }

    public static string Zitat(string rid)
    {
        var r = Db.Get("tblRecht", rid);
        if (r == null) return rid + " (nicht in Rechtsdatenbank)";
        return (r.S("Paragraf") + " " + r.S("Absatz")).Trim() + " " + r.S("Gesetz");
    }

    public static string ZitatListe(string? ids) => string.Join("; ", Ids(ids).Select(Zitat));

    public static int CountOutdated() => Db.AllRows("tblRecht").Count(r => Status(r.S("ID")) != "OK");

    /// <summary>Dokumentiert die manuelle Prüfung einer Rechtsgrundlage gegen die amtliche Quelle.</summary>
    public static void MarkVerified(string rid, string? stand)
    {
        Security.Require("RECHT_PFLEGEN");
        if (Db.Get("tblRecht", rid) == null) throw new AppError("Rechtsgrundlage nicht gefunden: " + rid);
        if ((stand ?? "").Trim().Length == 0)
            throw new AppError("Bitte den geprüften Gültigkeitsstand angeben (z. B. Datum der letzten Gesetzesänderung laut amtlicher Quelle).");
        Db.Update("tblRecht", rid, new Row
        {
            ["Verifiziert"] = StGeprueft, ["LetztePruefung"] = DateTime.Today, ["Stand"] = stand, ["GeprueftVon"] = Security.UserName,
        });
        Audit.LogEvent("RECHT_VERIFIZIERT", "Recht", rid, "Stand: " + stand);
    }

    /// <summary>Zerlegt Semikolon-getrennten Text mit optionalen Anführungszeichen in Datensätze.</summary>
    private static List<List<string>> ParseCsv(string text, char sep)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var feld = new StringBuilder();
        bool quote = false, etwas = false;
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            if (quote)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { feld.Append('"'); i++; }
                    else quote = false;
                }
                else feld.Append(ch);
                continue;
            }
            if (ch == '"') { quote = true; etwas = true; }
            else if (ch == sep) { row.Add(feld.ToString()); feld.Clear(); etwas = true; }
            else if (ch == '\r') { }
            else if (ch == '\n')
            {
                if (etwas || feld.Length > 0) { row.Add(feld.ToString()); rows.Add(row); }
                row = new List<string>();
                feld.Clear();
                etwas = false;
            }
            else feld.Append(ch);
        }
        if (etwas || feld.Length > 0) { row.Add(feld.ToString()); rows.Add(row); }
        return rows;
    }

    /// <summary>Manueller Import aktualisierter Rechtsinformationen (Semikolon-getrennt, Kopfzeile mit Feldnamen wie in tblRecht).
    /// Importierte Einträge sind stets NICHT_VERIFIZIERT. Rückgabe: Anzahl importierter/aktualisierter Einträge.</summary>
    public static int ImportCsv(string pfad)
    {
        Security.Require("RECHT_PFLEGEN");
        if (!File.Exists(pfad)) throw new AppError("Datei nicht gefunden: " + pfad);
        int n = 0;
        var zeilen = ParseCsv(File.ReadAllText(pfad, new UTF8Encoding(false)).TrimStart('﻿'), ';');
        if (zeilen.Count > 0)
        {
            var kopf = zeilen[0].Select(k => k.Trim()).ToList();
            foreach (var z in zeilen.Skip(1))
            {
                var d = new Row();
                for (int i = 0; i < kopf.Count && i < z.Count; i++)
                {
                    string? feld = ImportFelder.FirstOrDefault(f => f == kopf[i]);
                    if (feld != null) d[feld] = (z[i] ?? "").Trim();
                }
                if (!d.B("ID") || !d.B("Quelle")) continue;
                d["Verifiziert"] = StUnverifiziert;
                d["Stand"] = "";
                d["GeprueftVon"] = "";
                d["LetztePruefung"] = null;
                if (Db.Get("tblRecht", d.S("ID")) != null) Db.Update("tblRecht", d.S("ID"), d);
                else Db.Insert("tblRecht", d);
                n++;
            }
        }
        Audit.LogEvent("RECHT_IMPORT", "Recht", pfad, $"{n} Einträge (nicht verifiziert)");
        return n;
    }
}
