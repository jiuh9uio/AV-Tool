using AVTool.Core;

namespace AVTool.Ui;

public static partial class UiApi
{
    // ================================================================ Artikel & Preise
    private static object ArtikelListe(string kat)
    {
        var alle = Db.AllRows("tblKatalog", "ID");
        var kategorien = Setup.Kategorien();
        if (kat.Length > 0 && !kategorien.Contains(kat)) kat = "";
        var bereiche = new List<object> { new { text = "Alle Artikel", tag = "", n = alle.Count } };
        foreach (var k in kategorien) bereiche.Add(new { text = k, tag = k, n = alle.Count(r => r.S("Kategorie") == k) });
        var items = new List<object>();
        foreach (var r in alle.Where(r => kat.Length == 0 || r.S("Kategorie") == kat).OrderBy(r => r.N("Aktiv") == 1 ? 0 : 1))
        {
            var aktiv = r.N("Aktiv") == 1;
            items.Add(new
            {
                id = r.I("ID"), aktiv,
                name = r.S("Bezeichnung") + (r.N("Schnellwahl") == 1 ? "  ★" : "") + (aktiv ? "" : "  (nicht aktiv)"),
                unter = string.Join(" · ", new[] { kat.Length == 0 ? r.S("Kategorie") : "", r.S("Gang"), r.S("Kost"), r.S("Beschreibung") }.Where(x => x.Length > 0)),
                brutto = Eur(Util.Round2(r.N("NettoVK") * (1 + r.N("UStSatz") / 100))),
                netto = Eur(r.N("NettoVK")) + " netto",
                einheit = "je " + r.S("Einheit"),
            });
        }
        return new
        {
            bereiche, kat, items,
            titel = kat.Length == 0 ? "Alle Artikel" : kat,
            leer = kat.Length == 0 ? "Noch keine Artikel. Tippen Sie oben rechts auf »＋ Neuer Artikel«." : "In diesem Bereich gibt es noch keine Artikel. Tippen Sie auf »＋ Neuer Artikel«.",
            pflegen = Security.Can("KATALOG_PFLEGEN"),
        };
    }

    private static Row ArtikelNeu(string kategorie, string gang) => new()
    {
        ["Kategorie"] = kategorie.Length > 0 ? kategorie : Setup.Kategorien().FirstOrDefault() ?? "Speisen", ["Gang"] = gang, ["UStSatz"] = 19.0,
        ["Einheit"] = "Person", ["Aktiv"] = 1, ["Mindestmenge"] = 1, ["Mindestmarge"] = Db.CfgN("POL_MIN_MARGE"),
    };

    // ================================================================ Einstellungen
    private sealed record TabDef(string Id, string Tbl, string Titel, string Recht, string FilterFeld = "", string FilterWert = "");

    private static readonly TabDef[] Tabellen =
    {
        new("firma", "tblConfig", "Firmenstammdaten", "RICHTLINIEN", "Gruppe", "Firma"),
        new("email", "tblConfig", "E-Mail-Einstellungen", "RICHTLINIEN", "Gruppe", "EMail"),
        new("benutzer", "tblBenutzer", "Benutzer und PIN", "BENUTZER"),
        new("regeln", "tblRegeln", "Beratungsregeln", "RICHTLINIEN"),
        new("klauseln", "tblKlauseln", "Klauselbibliothek", "KLAUSELN_PFLEGEN"),
        new("recht", "tblRecht", "Rechtsdatenbank", "RECHT_PFLEGEN"),
        new("richtlinien", "tblConfig", "Unternehmensrichtlinien", "RICHTLINIEN", "Gruppe", "Richtlinie"),
        new("kalkulation", "tblConfig", "Kalkulationsparameter", "RICHTLINIEN", "Gruppe", "Kalkulation"),
        new("eventtypen", "tblEventTypen", "Veranstaltungsarten", "RICHTLINIEN"),
        new("vorlagen", "tblVorlagen", "E-Mail-Vorlagen", "RICHTLINIEN"),
        new("pfade", "tblConfig", "Pfade und Signatur", "RICHTLINIEN", "Gruppe", "Pfade|Signatur"),
        new("rechtsprechung", "tblRechtsprechung", "Rechtsprechung", "RECHT_PFLEGEN"),
        new("audit", "tblAudit", "Audit-Protokoll", "NIE"),
    };

    private static object SettingsData()
    {
        static object T(string id, string titel, string text, string typ, object? arg = null) => new { id, titel, text, typ, arg };
        return new
        {
            gruppen = new object[]
            {
                new
                {
                    titel = "Das Wichtigste", hinweis = "Diese Angaben richten Sie einmal ein.",
                    kacheln = new[]
                    {
                        T("einrichtung", "Einrichtung / Zurücksetzen", "Schritt für Schritt einrichten, Beispielwerte entfernen oder komplett neu beginnen", "reset"),
                        T("firma", "Firma und Briefpapier", "Name, Anschrift, Vertreter, Register, Bank für Verträge", "tabelle"),
                        T("raeume", "Räume", "Name und höchste Personenzahl", "einrichtung", 2),
                        T("angebot", "Was rechne ich ab?", "Angebot ein- und ausschalten: Raummiete, Mindestumsatz, Stunden, Hotel, Kalkulation …", "einrichtung", 1),
                        T("zahlung", "Zahlung und Absage", "Zahlungsziel, Anzahlung, Personenmeldung, Stornostaffel", "einrichtung", 3),
                        T("email", "E-Mail", "Versandweg, Absender, Kopie-Adresse, SMTP-Server", "tabelle"),
                        T("smtp", "SMTP-Passwort", "Sicher in der Windows-Anmeldeinformationsverwaltung speichern", "smtp"),
                        T("benutzer", "Benutzer und PIN", "Rollen und Zugangs-PIN", "tabelle"),
                        T("backupExtern", "Externe Sicherung", "Datenbank auf einen externen Datenträger sichern", "backupExtern"),
                        T("diagnose", "Leistungstest", "Läuft das Programm zäh? Prüft das Gerät und zeigt langsame Aktionen", "diagnose"),
                    },
                },
                new
                {
                    titel = "Für Fortgeschrittene", hinweis = "Regeln, Vertragstexte und Kalkulation – nur ändern, wenn nötig.",
                    kacheln = new[]
                    {
                        T("regeln", "Beratungsregeln", "Eigene Regeln und Hinweise für Menü, Buffet und Gästezahlen", "tabelle"),
                        T("klauseln", "Klauselbibliothek", "Vertragsbausteine (versioniert)", "tabelle"),
                        T("recht", "Rechtsdatenbank", "Rechtsgrundlagen und ihr Prüfstatus", "tabelle"),
                        T("richtlinien", "Unternehmensrichtlinien", "Mindest-Deckungsbeitrag, Anzahlung, Stornostaffeln, Kinderregel, No-Show", "tabelle"),
                        T("kalkulation", "Kalkulation", "Löhne, Öffnungszeiten, Saisonfaktoren, Steuersätze", "tabelle"),
                        T("eventtypen", "Veranstaltungsarten", "Vertragstyp und Feldgruppen der Maske", "tabelle"),
                        T("vorlagen", "E-Mail-Vorlagen", "Texte für Vertrag, Erinnerung, Anzahlung", "tabelle"),
                        T("pfade", "Pfade und Signatur", "Ablageordner, externer Sicherungsordner", "tabelle"),
                        T("rechtsprechung", "Rechtsprechung", "Entscheidungen mit Fundstelle erfassen", "tabelle"),
                        T("audit", "Audit-Protokoll", "Lückenloses Änderungsprotokoll", "tabelle"),
                        T("loeschkonzept", "Löschkonzept", "Kundendaten nach Ablauf der Aufbewahrungsfrist anonymisieren", "loeschkonzept"),
                        T("pruefliste", "Prüfliste Recht (PDF)", "Alle Rechtsgrundlagen und Vertragsbausteine zum Abhaken – für Sie oder Ihre Anwältin/Ihren Anwalt", "pruefliste"),
                    },
                },
            },
            fuss = "Datenbank: " + Db.Path,
        };
    }

    private static object DiagnoseData(bool schnell)
    {
        var befunde = new List<UiBefund>(Host.Befunde(schnell));
        foreach (var (k, v) in Host.Diagnose()) befunde.Add(new UiBefund("INFO", k, v, ""));
        int probleme = befunde.Count(b => b.Ampel == "PROBLEM"), achtung = befunde.Count(b => b.Ampel == "ACHTUNG");
        List<string> langsamListe;
        lock (LangsameAktionen) langsamListe = Enumerable.Reverse(LangsameAktionen).Take(25).ToList();
        var langsam = langsamListe.Count == 0 ? "Seit Programmstart hat kein Aufruf des Programmkerns länger als 0,12 Sekunden gerechnet."
            : $"Aufrufe über 0,12 Sekunden seit Programmstart ({LangsameAktionen.Count}):\n" + string.Join("\n", langsamListe);
        var liste = befunde.OrderBy(b => b.Ampel switch { "PROBLEM" => 0, "ACHTUNG" => 1, "GUT" => 2, _ => 3 }).ToList();
        return new
        {
            kopf = probleme > 0 ? $"{probleme} Ursache(n) gefunden, die das Programm auf diesem Gerät bremsen."
                : achtung > 0 ? $"{achtung} Punkt(e) können das Programm auf diesem Gerät bremsen."
                : "Auf diesem Gerät wurde nichts gefunden, was das Programm bremst.",
            befunde = liste.Select(b => new
            {
                ampel = b.Ampel,
                label = b.Ampel switch { "PROBLEM" => "Problem", "ACHTUNG" => "Achtung", "GUT" => "Gut", _ => "Info" },
                stufe = b.Ampel switch { "PROBLEM" => "ROT", "ACHTUNG" => "ORANGE", "GUT" => "GRUEN", _ => "GRAU" },
                titel = b.Titel, wert = b.Wert, text = b.Text, fix = b.Fix, fixText = b.FixText,
            }).ToList(),
            langsam,
            text = string.Join(Environment.NewLine, liste.Select(x => $"[{x.Ampel}] {x.Titel}: {x.Wert} – {x.Text}")) + Environment.NewLine + langsam,
        };
    }

    private static void RegStamm()
    {
        M["artikel.list"] = a => ArtikelListe(a.S("kat"));
        M["artikel.form"] = a =>
        {
            Security.Require("KATALOG_PFLEGEN");
            var id = a.I("id");
            var kategorien = Setup.Kategorien();
            if (id == 0 && kategorien.Count == 0) throw new AppError("Bitte zuerst unter Einstellungen > »Was rechne ich ab?« antippen, was Sie anbieten.");
            var r = id == 0 ? ArtikelNeu(a.S("kat"), a.S("gang")) : Catalog.GetItem(id);
            if (!kategorien.Contains(r.S("Kategorie"))) kategorien.Add(r.S("Kategorie"));
            var ust = r.N("UStSatz");
            var einheiten = Setup.Hat("STUNDEN") ? new[] { "Person", "Stück", "Stunde", "Pauschal" } : new[] { "Person", "Stück", "Pauschal" };
            var einheit = Util.Nz(r.S("Einheit"), "Person");
            return new
            {
                id,
                titel = id == 0 ? "Neuer Artikel" : "Artikel ändern",
                kategorien,
                gaenge = new[] { "" }.Concat(Catalog.Gaenge).ToList(),
                einheiten = einheiten.Contains(einheit) ? einheiten : einheiten.Append(einheit).ToArray(),
                hatKalkulation = Setup.Hat("KALKULATION"),
                werte = new
                {
                    name = r.S("Bezeichnung"), beschr = r.S("Beschreibung"), kat = r.S("Kategorie"), gang = r.S("Gang"),
                    ust = ust == 7 ? "7" : ust == 0 ? "0" : "19",
                    netto = r.N("NettoVK"), einheit, kost = r.S("Kost"),
                    schnell = r.N("Schnellwahl") == 1, aktiv = r.N("Aktiv") == 1, kosten = r.N("Selbstkosten"), mind = Math.Max(1, r.I("Mindestmenge")),
                },
            };
        };
        M["artikel.save"] = a =>
        {
            Security.Require("KATALOG_PFLEGEN");
            var id = a.I("id");
            var r = id == 0 ? ArtikelNeu(a.S("kat"), "") : Catalog.GetItem(id);
            if (a.S("name").Trim().Length == 0) throw new AppError("Bitte eine Bezeichnung eingeben.");
            var kat = a.S("kat");
            if (kat.Length == 0) throw new AppError("Bitte einen Bereich wählen.");
            var speise = kat == "Speisen";
            var netto = a.N("netto");
            r["Bezeichnung"] = a.S("name").Trim();
            r["Beschreibung"] = a.S("beschr").Trim();
            r["Kategorie"] = kat;
            r["UStSatz"] = Util.ToNum(a.S("ust"));
            r["NettoVK"] = netto;
            r["UVP"] = netto;
            r["Einheit"] = a.S("einheit").Length > 0 ? a.S("einheit") : "Pauschal";
            r["Gang"] = speise ? a.S("gang") : "";
            r["Kost"] = speise ? a.S("kost") : "";
            r["Schnellwahl"] = a.B("schnell") ? 1 : 0;
            r["Aktiv"] = a.B("aktiv") ? 1 : 0;
            r["Selbstkosten"] = a.N("kosten");
            r["Mindestmenge"] = Math.Max(1, a.I("mind", 1));
            var warn = Catalog.SaveItem(r);
            return new { meldung = warn.Length > 0 ? "Gespeichert. Hinweis: " + warn : "" };
        };

        M["settings.get"] = _ => SettingsData();
        M["settings.smtp"] = a =>
        {
            Security.Require("RICHTLINIEN");
            if (!a.Has("pw"))
                return new { frage = $"Das Passwort wird ausschließlich in der Windows-Anmeldeinformationsverwaltung gespeichert – nicht in der Datenbank. Passwort für »{Db.Cfg("SMTP_BENUTZER")}«:", meldung = "" };
            var pw = a.S("pw");
            if (pw.Length == 0) return new { frage = "", meldung = "" };
            Mail.SetSmtpPassword(pw);
            Audit.LogEvent("SMTP_PASSWORT_GESETZT", "System", Db.Cfg("SMTP_BENUTZER"));
            return new { frage = "", meldung = "Passwort sicher gespeichert." };
        };
        M["settings.backupExtern"] = _ =>
        {
            var ordner = Host.PickFolder("Zielordner auf dem externen Datenträger");
            return new { meldung = string.IsNullOrEmpty(ordner) ? "" : "Sicherung erstellt:\n" + Backup.BackupTo(ordner) };
        };
        M["settings.loeschkonzept"] = a =>
        {
            if (a.B("ausfuehren"))
                return new { frage = "", meldung = $"{Agreement.AnonymisiereAbgelaufene(true)} Datensätze anonymisiert. Zugehörige Dokumente bitte gesondert löschen." };
            var n = Agreement.AnonymisiereAbgelaufene(false);
            return n == 0
                ? new { frage = "", meldung = $"Keine Kundendatensätze mit abgelaufener Aufbewahrungsfrist ({Db.Cfg("POL_AUFBEWAHRUNG_JAHRE")} Jahre)." }
                : new { frage = $"{n} Kundendatensatz/-sätze mit abgelaufener Aufbewahrungsfrist gefunden. Personenbezogene Daten jetzt unwiderruflich anonymisieren?", meldung = "" };
        };
        M["settings.pruefliste"] = _ =>
        {
            var pfad = LegalPruefliste.Export(Path.Combine(Host.DataDir, $"Pruefliste_Recht_{DateTime.Today:yyyy-MM-dd}.pdf"));
            try { Host.OpenFile(pfad); } catch { /* kein PDF-Programm */ }
            return new { meldung = "Prüfliste erstellt:\n" + pfad };
        };

        M["diagnose.get"] = a => DiagnoseData(a.B("schnell"));
        M["diagnose.fix"] = a =>
        {
            var m = Host.ApplyFix(a.S("fix"));
            var n = Host.RestartRequiredNote;
            return new { meldung = (m + (n.Length > 0 ? "\n\n" + n : "")).Trim() };
        };
        // Die Oberfläche meldet auffällig langsame Bildwechsel (Antippen bis fertig gezeichnet ≥ 120 ms).
        M["diagnose.langsam"] = a => { Langsam("Oberfläche: " + a.S("name"), (long)a.N("ms")); return true; };
    }
}
