using AVTool.Core;

namespace AVTool.Ui;

/// <summary>Bereiche »Verträge« und »E-Mails«: alles je Vorgang gruppiert, neueste zuerst. Je Bereich ein Aufruf.</summary>
public static partial class UiApi
{
    private static string VorgangTitel(Row? v) => v == null ? "" : (v.S("Veranstaltungsart") + " " + Util.FmtDate(v["Datum"])).Trim();

    private static object VertraegeListe()
    {
        Security.Require("INTERN_SEHEN");
        var vorgaenge = Db.AllRows("tblVorgaenge").ToDictionary(v => v.S("ID"));
        var kunden = Db.AllRows("tblKunden").ToDictionary(k => k.I("ID"));
        var gruppen = new List<object>();
        foreach (var g in Db.AllRows("tblVertraege", "ID").GroupBy(c => c.S("VorgangID")).OrderByDescending(g => g.Max(c => c.I("ID"))))
        {
            vorgaenge.TryGetValue(g.Key, out var v);
            var kunde = v != null && kunden.TryGetValue(v.I("KundeID"), out var k) ? Agreement.KundenName(k) : "";
            var letzte = g.Max(c => c.I("ID"));
            var items = g.OrderByDescending(c => c.I("ID")).Select(c =>
            {
                var unterzeichnet = c.N("Gesperrt") == 1 && c.S("PdfHash").Length > 0;
                var status = unterzeichnet ? "Unterzeichnet" : c.S("Status");
                return new
                {
                    cid = c.I("ID"),
                    titel = $"{c.S("Art")} – Version {c.I("Version")}",
                    status,
                    farbe = unterzeichnet ? "gruen" : status is "Freigegeben" or "Versendet" ? "gold" : status == "Entwurf" ? "grau" : "blau",
                    unterzeichnet,
                    datum = unterzeichnet ? "abgeschlossen " + c.S("AbgeschlossenAm") : "erstellt " + Util.FmtDate(c["ErstelltAm"]),
                    von = unterzeichnet ? $"unterzeichnet von {c.S("SigKundeName")} und {c.S("SigFirmaName")}"
                        : c.S("FreigabeVon").Length > 0 ? $"freigegeben von {c.S("FreigabeVon")}" : $"erstellt von {c.S("ErstelltVon")}",
                    mail = c.I("ID") == letzte,          // E-Mail geht immer mit der jüngsten Fassung des Vorgangs
                };
            }).ToList();
            gruppen.Add(new
            {
                vid = g.Key, kunde, titel = VorgangTitel(v), items,
                unterzeichnet = items.Any(i => i.unterzeichnet), offen = items.Any(i => !i.unterzeichnet),
                such = $"{g.Key} {kunde} {VorgangTitel(v)} {string.Join(" ", items.Select(i => i.status))}".ToLowerInvariant(),
            });
        }
        return new { gruppen, leer = "Noch keine Verträge. Ein Vertrag entsteht im Vorgang im Schritt »6 Vertrag« mit »Speichern und prüfen«." };
    }

    private static object EmailsListe()
    {
        Security.Require("INTERN_SEHEN");
        var vorgaenge = Db.AllRows("tblVorgaenge").ToDictionary(v => v.S("ID"));
        var kunden = Db.AllRows("tblKunden").ToDictionary(k => k.I("ID"));
        var gruppen = new List<object>();
        foreach (var g in Db.AllRows("tblVersand", "ID").GroupBy(m => m.S("VorgangID")).OrderByDescending(g => g.Max(m => m.I("ID"))))
        {
            vorgaenge.TryGetValue(g.Key, out var v);
            var kunde = v != null && kunden.TryGetValue(v.I("KundeID"), out var k) ? Agreement.KundenName(k) : "";
            var items = g.OrderByDescending(m => m.I("ID")).Select(m =>
            {
                var st = m.S("Status");          // WARTEND | GESENDET | FEHLER – »gesendet« nur nach tatsächlich erfolgreicher Übergabe
                return new
                {
                    id = m.I("ID"), an = m.S("An"), betreff = m.S("Betreff"),
                    status = st,
                    statusText = st == "GESENDET" ? "Gesendet" : st == "FEHLER" ? "Fehlgeschlagen" : "Wartet",
                    farbe = st == "GESENDET" ? "gruen" : st == "FEHLER" ? "rot" : "gold",
                    zeit = st == "GESENDET" ? "gesendet " + m.S("GesendetAm") : "angelegt " + m.S("ErstelltAm"),
                    anhang = m.S("Anhang").Length > 0 ? Path.GetFileName(m.S("Anhang")) : "",
                    fehler = st == "FEHLER" ? m.S("Fehler") : "",
                    senden = st != "GESENDET",
                };
            }).ToList();
            gruppen.Add(new
            {
                vid = v != null ? g.Key : "", kunde,
                titel = v != null ? VorgangTitel(v) : "",
                kopf = v != null ? g.Key : "Ohne Vorgang",
                items,
                such = $"{g.Key} {kunde} {string.Join(" ", items.Select(i => i.an + " " + i.betreff + " " + i.statusText))}".ToLowerInvariant(),
            });
        }
        return new
        {
            gruppen, wartend = Mail.QueueCount(), eingerichtet = Mail.Eingerichtet(),
            leer = "Noch keine E-Mails. Sie entstehen, wenn Sie im Vorgang im Schritt »7 Unterschrift« einen Vertrag per E-Mail senden.",
        };
    }

    private static void RegListen()
    {
        M["vertraege.list"] = _ => VertraegeListe();
        M["emails.list"] = _ => EmailsListe();
        M["emails.senden"] = a =>
        {
            Security.Require("INTERN_SEHEN");
            var m = Db.Get("tblVersand", a.I("id")) ?? throw new AppError("E-Mail nicht gefunden.");
            if (m.S("Status") == "GESENDET") throw new AppError("Diese E-Mail wurde bereits gesendet.");
            var ok = Mail.SendOne(m.I("ID"));
            return new
            {
                ok,
                meldung = ok ? $"Die E-Mail an {m.S("An")} wurde übergeben ({Db.Cfg("MAIL_WEG")})." : Mail.Hinweis(Db.Get("tblVersand", m.I("ID"))!.S("Fehler")),
                data = EmailsListe(),
            };
        };
        M["emails.alleSenden"] = _ =>
        {
            Security.Require("INTERN_SEHEN");
            return new { meldung = Mail.QueueCount() == 0 ? "Die Versandwarteschlange ist leer." : Mail.SendQueued(), data = EmailsListe() };
        };
    }
}
