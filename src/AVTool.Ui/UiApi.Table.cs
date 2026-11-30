using AVTool.Core;

namespace AVTool.Ui;

/// <summary>Stammdatenpflege: Liste links, Formular rechts – für Konfigurationsgruppen, Beratungsregeln, Klauseln,
/// Rechtsdatenbank, Rechtsprechung, Vorlagen, Benutzer, Veranstaltungsarten und das Audit-Protokoll (nur lesend).</summary>
public static partial class UiApi
{
    private static readonly HashSet<string> TabLang = new() { "Text", "Beschreibung", "Kurzinhalt", "Anwendungsbereich", "Erlaeuterung", "Inhalt", "Details", "Leitsatz", "Hinweis", "Stornobedingungen", "Rechtsprechung" };
    private static readonly HashSet<string> TabGesperrt = new() { "PinSalt", "PinHash", "Hash", "VorHash", "Verifiziert", "LetztePruefung", "GeprueftVon", "BruttoVK", "Version", "GueltigAb", "GeaendertVon", "Pruefstatus" };
    /// <summary>Felder, die die Oberfläche nie erhält (Zugangsdaten).</summary>
    private static readonly HashSet<string> TabGeheim = new() { "PinSalt", "PinHash" };
    private static readonly Dictionary<string, (string A, string B)> TabAnzeige = new()
    {
        ["tblKlauseln"] = ("KlauselKey", "Titel"), ["tblRecht"] = ("ID", "Verifiziert"), ["tblConfig"] = ("Schluessel", "Wert"),
        ["tblAudit"] = ("Zeit", "Aktion"), ["tblBenutzer"] = ("Name", "Rolle"), ["tblEventTypen"] = ("Art", "Vertragstyp"),
        ["tblVorlagen"] = ("Schluessel", "Betreff"), ["tblRechtsprechung"] = ("Gericht", "Aktenzeichen"), ["tblRegeln"] = ("Bereich", "Titel"),
    };
    private static readonly Dictionary<string, string> TabHinweise = new()
    {
        ["tblRecht"] = "Einträge gelten erst nach dokumentierter manueller Prüfung gegen die amtliche Quelle als verifiziert. Die Erstbefüllung ist NICHT verifiziert.",
        ["tblKlauseln"] = "Speichern erzeugt eine neue Version der Klausel; die bisherige Version bleibt erhalten. Neue Versionen sind ungeprüfte Entwürfe (anwaltliche Prüfung empfohlen).",
        ["tblBenutzer"] = "Rollen: ADMIN, GF (Geschäftsführung), MA (Mitarbeiter).",
        ["tblAudit"] = "Revisionsprotokoll (nur lesend). Die Datenbank verhindert Änderungen; jeder Eintrag ist mit dem Vorgänger verkettet.",
        ["tblRegeln"] = "Eigene Regeln für das Beratungsgespräch. Bedingung z. B. SERVICEFORM=Buffet;PERSONEN<20. Art: HINWEIS, PFLICHT oder SPERRE (verhindert die Freigabe).",
        ["tblConfig"] = "Nur das Feld »Wert« kann geändert werden. Änderungen werden protokolliert.",
        ["tblRechtsprechung"] = "Entscheidungen nur mit überprüfbarer Fundstelle erfassen.",
    };

    private static TabDef Tab(A a)
    {
        var def = Tabellen.FirstOrDefault(t => t.Id == a.S("id")) ?? throw new AppError("Unbekannte Tabelle.");
        if (def.Tbl == "tblAudit") Security.Require("RICHTLINIEN");
        return def;
    }

    private static string TabTitel(string feld) => feld switch
    {
        "Aktiv" => "Aktiv (1 = ja)", "Schluessel" => "Schlüssel", "Erlaeuterung" => "Erläuterung", "Pruefstatus" => "Prüfstatus", "GueltigAb" => "Gültig ab",
        "GeaendertVon" => "Geändert von", "LetztePruefung" => "Letzte Prüfung", "GeprueftVon" => "Geprüft von", _ => feld,
    };

    private static string TabText(string tbl, string feld, object? v) =>
        Db.FieldType(tbl, feld) == 'D' ? Util.FmtDate(v) : v is double d ? d.ToString("0.####", new System.Globalization.CultureInfo("de-DE")) : (v?.ToString() ?? "");

    private static object? TabKey(TabDef def, A a)
    {
        if (!a.Has("key")) return null;
        var s = a.S("key");
        if (s.Length == 0) return null;
        return Db.FieldType(def.Tbl, Db.Pk(def.Tbl)) == 'N' ? (int)Util.ToNum(s) : s;
    }

    private static bool TabPasst(TabDef def, Row r) => def.FilterFeld.Length == 0 || def.FilterWert.Split('|').Contains(r.S(def.FilterFeld));

    private static object TabData(TabDef def)
    {
        var tbl = def.Tbl;
        var (fa, fb) = TabAnzeige.TryGetValue(tbl, out var x) ? x : (Db.Fields(tbl)[0], Db.Fields(tbl)[1]);
        IEnumerable<Row> daten = Db.AllRows(tbl);
        if (tbl == "tblAudit") daten = daten.Reverse().Take(1000);
        var pk = Db.Pk(tbl);
        var rows = new List<object>();
        foreach (var r in daten)
        {
            if (!TabPasst(def, r)) continue;
            var zeile = r.S(fa) + " " + r.S(fb);
            if (tbl == "tblRecht") zeile += $" {r.S("Kurzinhalt")} {r.S("Rechtsgebiet")} {r.S("Paragraf")} {r.S("Gesetz")}";
            if (tbl == "tblKlauseln") zeile += " " + r.S("Thema");
            if (tbl == "tblConfig") zeile += " " + r.S("Beschreibung");
            var zweite = r.S(fb);
            if (tbl == "tblKlauseln") zweite += $"  (v{r.I("Version")}{(r.N("Aktiv") == 1 ? "" : ", inaktiv")})";
            if (tbl == "tblConfig" && r.S("Beschreibung").Length > 0) zweite = (zweite.Length > 0 ? zweite : "–") + "  ·  " + r.S("Beschreibung");
            rows.Add(new { key = Util.Str(r[pk]), a = r.S(fa), b = zweite, such = zeile.ToLowerInvariant(), nurSuche = tbl == "tblKlauseln" && r.N("Aktiv") != 1 });
        }
        var nie = def.Recht == "NIE";
        return new
        {
            id = def.Id, titel = def.Titel,
            hinweis = TabHinweise.GetValueOrDefault(tbl, ""),
            felder = Db.Fields(tbl).Where(f => !TabGeheim.Contains(f)).Select(f => new
            {
                name = f, label = TabTitel(f),
                lang = TabLang.Contains(f) || (tbl == "tblVorlagen" && f == "Text"),
                gross = tbl == "tblKlauseln" && f == "Text",
                ro = nie || TabGesperrt.Contains(f) || (tbl == "tblConfig" && f != "Wert"),
            }).ToList(),
            rows,
            knoepfe = new
            {
                neu = !nie && tbl != "tblConfig", speichern = !nie,
                pruefen = tbl == "tblRecht", csv = tbl == "tblRecht", pin = tbl == "tblBenutzer", kette = tbl == "tblAudit",
            },
        };
    }

    private static void RegTable()
    {
        M["table.get"] = a => TabData(Tab(a));
        M["table.row"] = a =>
        {
            var def = Tab(a);
            var r = Db.Get(def.Tbl, TabKey(def, a)) ?? throw new AppError("Eintrag nicht gefunden.");
            if (!TabPasst(def, r)) throw new AppError("Eintrag nicht gefunden.");
            return new { key = a.S("key"), werte = Db.Fields(def.Tbl).Where(f => !TabGeheim.Contains(f)).ToDictionary(f => f, f => TabText(def.Tbl, f, r[f])) };
        };
        M["table.save"] = a =>
        {
            var def = Tab(a);
            Security.Require(def.Recht);
            var tbl = def.Tbl;
            var key = TabKey(def, a);
            var alt = key != null ? Db.Get(tbl, key) : null;
            if (key != null && (alt == null || !TabPasst(def, alt))) throw new AppError("Eintrag nicht gefunden.");
            var w = a.Obj("werte");
            var d = new Row();
            foreach (var feld in Db.Fields(tbl))
            {
                if (TabGeheim.Contains(feld)) continue;
                // Gesperrte Felder behalten ihren gespeicherten Wert – unabhängig davon, was die Oberfläche sendet.
                var gesperrt = TabGesperrt.Contains(feld) || (tbl == "tblConfig" && feld != "Wert");
                var t = gesperrt ? (alt != null ? TabText(tbl, feld, alt[feld]) : "") : w.S(feld).Replace("\r\n", "\n").Trim();
                d[feld] = Db.FieldType(tbl, feld) == 'D' ? Util.ToDate(t) : t;
            }
            var pk = Db.Pk(tbl);
            var meldung = "";
            switch (tbl)
            {
                case "tblKlauseln":
                    if (key != null && !a.B("bestaetigt"))
                        return new { frage = $"Es wird eine neue Version der Klausel »{d.S("KlauselKey")}« angelegt. Bestehende Verträge bleiben unverändert. Fortfahren?", meldung, key = a.S("key"), data = (object?)null };
                    key = Contract.NewClauseVersion(d);
                    break;
                case "tblConfig":
                    if (key == null) return new { frage = "", meldung, key = "", data = (object?)null };
                    Audit.LogEvent("EINSTELLUNG", "Konfiguration", key.ToString()!, $"alt: {Db.Cfg(key.ToString()!)} | neu: {d.S("Wert")}");
                    Db.SetCfg(key.ToString()!, d.S("Wert"));
                    break;
                default:
                    if (tbl == "tblRecht")
                    {
                        if (d.S("ID").Length == 0) throw new AppError("Bitte eine eindeutige ID vergeben (z. B. BGB-309-5).");
                        if (d.S("Quelle").Length == 0) throw new AppError("Ohne überprüfbare Quellenangabe kann keine Rechtsgrundlage gespeichert werden.");
                        d["Verifiziert"] = LegalKb.ST_UNVERIFIZIERT; d["LetztePruefung"] = null; d["GeprueftVon"] = "";
                    }
                    if (key != null) { d.Remove(pk); Db.Update(tbl, key, d); }
                    else
                    {
                        if (Db.FieldType(tbl, pk) == 'N') d[pk] = "";
                        else if (d.S(pk).Length == 0) throw new AppError($"Bitte das Feld »{pk}« ausfüllen.");
                        if (tbl == "tblBenutzer") { d["PinSalt"] = "neu"; d["PinHash"] = ""; }
                        key = Db.Insert(tbl, d);
                        if (tbl == "tblBenutzer") meldung = "Benutzer angelegt. Bitte jetzt mit »PIN setzen« eine PIN vergeben – vorher ist keine Anmeldung möglich.";
                    }
                    Audit.LogEvent("STAMMDATEN", tbl, key?.ToString() ?? "", "gespeichert");
                    break;
            }
            return new { frage = "", meldung, key = Util.Str(key), data = (object?)TabData(def) };
        };
        M["table.verify"] = a =>
        {
            var def = Tab(a);
            if (def.Tbl != "tblRecht") throw new AppError("Nur für die Rechtsdatenbank.");
            Security.Require(def.Recht);
            var key = TabKey(def, a)?.ToString() ?? throw new AppError("Bitte zuerst eine Rechtsgrundlage auswählen.");
            var r = Db.Get("tblRecht", key) ?? throw new AppError("Bitte zuerst eine Rechtsgrundlage auswählen.");
            var stand = a.S("stand").Trim();
            if (stand.Length == 0)
                return new { frage = $"Ich habe »{LegalKb.Zitat(key)}« gegen die amtliche Quelle ({r.S("Quelle")}) geprüft. Geprüfter Rechtsstand (z. B. »zuletzt geändert durch Gesetz vom …«):", data = (object?)null };
            LegalKb.MarkVerified(key, stand);
            return new { frage = "", data = (object?)TabData(def) };
        };
        M["table.csv"] = a =>
        {
            var def = Tab(a);
            if (def.Tbl != "tblRecht") throw new AppError("Nur für die Rechtsdatenbank.");
            Security.Require(def.Recht);
            var datei = Host.PickFile("Rechtsgrundlagen importieren", "CSV (*.csv)|*.csv");
            if (string.IsNullOrEmpty(datei)) return new { meldung = "", data = (object?)null };
            return new { meldung = $"{LegalKb.ImportCsv(datei)} Einträge importiert (Status: nicht verifiziert).", data = (object?)TabData(def) };
        };
        M["table.pin"] = a =>
        {
            var def = Tab(a);
            if (def.Tbl != "tblBenutzer") throw new AppError("Nur für Benutzer.");
            var u = Db.Get("tblBenutzer", TabKey(def, a)) ?? throw new AppError("Bitte zuerst einen Benutzer auswählen.");
            var name = u.S("Name");
            if (name != Security.UserName) Security.Require("BENUTZER");
            if (!a.Has("pin")) return new { frage = $"Neue PIN für »{name}« (mindestens 4 Ziffern)", meldung = "" };
            Security.SetPin(name, a.S("pin"));
            return new { frage = "", meldung = "PIN geändert." };
        };
        M["table.kette"] = a =>
        {
            Tab(a);
            var n = Audit.VerifyChain();
            return new { meldung = n == 0 ? "Die Protokollkette ist unversehrt." : $"ACHTUNG: Die Protokollkette ist ab Eintrag {n} verändert worden." };
        };
    }
}
