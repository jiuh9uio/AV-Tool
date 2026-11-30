using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Beratungsregeln (tblRegeln): betriebliche Regeln für das Beratungsgespräch.
/// Art: PFLICHT (muss geklärt werden), HINWEIS (Empfehlung), SPERRE (verhindert die Standardfreigabe, siehe <see cref="Policy.Check"/>).
/// Bedingungen verwenden die Syntax der Klauselbedingungen (<see cref="Contract.EvalCond"/>) auf dem Kontext des Vorgangs.</summary>
public static class Rules
{
    public static readonly string[] Arten = { "PFLICHT", "HINWEIS", "SPERRE" };

    private static Row Sys(int sort, string titel, string art, string text)
        => new Row { ["ID"] = 0.0, ["Bereich"] = "System", ["Titel"] = titel, ["Bedingung"] = "", ["Art"] = art, ["Text"] = text, ["Aktiv"] = 1.0, ["Sort"] = (double)sort };

    /// <summary>Alle aktiven Regeln, deren Bedingung für den Vorgang erfüllt ist (sortiert nach Sort), einschließlich der
    /// eingebauten Prüfungen (Bereich "System", ID 0).</summary>
    public static List<Row> Evaluate(string vid)
    {
        var v = Agreement.GetVorgang(vid);
        var ctx = Contract.BuildContext(vid);
        var res = new List<Row>();

        // Eingebaute Prüfungen
        // À la carte und ohne Speisen: die Gäste wählen selbst bzw. es gibt nichts zu wählen - keine Pflicht zur Alternative im Vertrag.
        bool speisenwahl = !Catalog.IstAlaCarte(v.S("Serviceform")) && !string.Equals(v.S("Serviceform"), "Ohne", StringComparison.OrdinalIgnoreCase);
        if (speisenwahl && v.N("Vegetarier") > 0 && !Catalog.HasKost(vid, "vegetarisch"))
            res.Add(Sys(1, "Vegetarische Gäste ohne passende Speise", "PFLICHT",
                $"Angegeben: {NStr(v.N("Vegetarier"))} vegetarische Person(en), aber keine vegetarische Speise gewählt. Vegetarische Alternative aufnehmen."));
        if (speisenwahl && v.N("Veganer") > 0 && !Catalog.HasKost(vid, "vegan"))
            res.Add(Sys(2, "Vegane Gäste ohne passende Speise", "PFLICHT",
                $"Angegeben: {NStr(v.N("Veganer"))} vegane Person(en), aber keine vegane Speise gewählt. Vegane Alternative aufnehmen."));
        if (v.N("Kinder") > 0 && v.N("MindestPersonen") > v.N("Personen") - v.N("Kinder"))
            res.Add(Sys(3, "Mindestpersonenzahl und Kinder", "HINWEIS",
                $"Die garantierte Mindestpersonenzahl ({NStr(v.N("MindestPersonen"))}) übersteigt die Zahl der Gäste ohne Kinder "
                + $"({NStr(v.N("Personen") - v.N("Kinder"))}). Bitte prüfen, ob Kinder bei der Mindestpersonenzahl mitzählen sollen."));
        if (v.N("HotelBenoetigt") == 1 && v.N("HotelZimmer") <= 0)
            res.Add(Sys(4, "Hotelzimmer ohne Zimmerzahl", "PFLICHT",
                "Hotelzimmer werden benötigt, die Zimmerzahl ist aber nicht erfasst. Zimmerzahl und Nächte eintragen."));

        foreach (var r in Db.AllRows("tblRegeln", "Sort, ID"))
        {
            if (r.N("Aktiv") != 1) continue;
            if (!Contract.EvalCond(r.S("Bedingung"), ctx)) continue;
            res.Add(r);
        }
        return res.OrderBy(r => r.N("Sort")).ToList();
    }

    /// <summary>Textdarstellung der zutreffenden Regeln (eine Zeile je Regel).</summary>
    public static string AsText(string vid)
    {
        string s = "";
        foreach (var r in Evaluate(vid))
        {
            string marke = r.S("Art") == "SPERRE" ? "[SPERRE]" : r.S("Art") == "PFLICHT" ? "[Pflicht]" : "[Hinweis]";
            s += $"{marke} {r.S("Bereich")} - {r.S("Titel")}: {r.S("Text")}\n";
        }
        return s.Length > 0 ? s : "Keine Beratungsregeln für diesen Vorgang einschlägig.";
    }

    public static bool HasSperre(string vid) => Evaluate(vid).Any(r => r.S("Art") == "SPERRE");

    /// <summary>Speichert eine Regel (ID 0/fehlend = neu). Rückgabe: ID.</summary>
    public static int SaveRule(Row daten)
    {
        Security.Require("RICHTLINIEN");
        var d = new Row(daten);
        if (!d.B("Titel")) throw new AppError("Titel fehlt");
        string art = d.S("Art").ToUpperInvariant();
        if (!Arten.Contains(art)) throw new AppError("Unbekannte Regelart: " + d.S("Art") + " (zulässig: PFLICHT, HINWEIS, SPERRE)");
        d["Art"] = art;
        if (d.N("ID") == 0)
        {
            d["ID"] = Db.NextId("tblRegeln");
            if (d.Get("Aktiv") == null || (d.Get("Aktiv") is string s && s.Length == 0)) d["Aktiv"] = 1;
            if (d.N("Sort") == 0) d["Sort"] = d.N("ID") * 10;
            Db.Insert("tblRegeln", d);
            Audit.LogEvent("REGEL_NEU", "Regel", d.I("ID"), d.S("Titel"));
        }
        else
        {
            if (Db.Get("tblRegeln", d["ID"]) == null) throw new AppError("Regel nicht gefunden");
            Db.Update("tblRegeln", d["ID"], d);
            Audit.LogEvent("REGEL_GEAENDERT", "Regel", d.I("ID"), d.S("Titel"));
        }
        return d.I("ID");
    }

    public static void DeleteRule(int id)
    {
        Security.Require("RICHTLINIEN");
        var r = Db.Get("tblRegeln", id);
        if (r == null) return;
        Db.Delete("tblRegeln", id);
        Audit.LogEvent("REGEL_GELOESCHT", "Regel", id, r.S("Titel"));
    }
}
