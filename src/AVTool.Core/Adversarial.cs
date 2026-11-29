using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Adversarial Review Engine: zweistufige Gegenprüfung.
///
/// Instanz 1 (GEGENPRUEFUNG): betrachtet den Vertrag aus Sicht eines gegnerischen Rechtsanwalts.
/// Instanz 2 (VERBESSERUNG): leitet zu jedem Angriffspunkt eine rechtlich zulässige Abhilfe aus einem festen
///                           Maßnahmenkatalog ab (keine frei erfundenen Klauseltexte).
/// Regelbasiert und deterministisch - ersetzt keine anwaltliche Prüfung.</summary>
public static class Adversarial
{
    /// <summary>Staffel monoton steigend, absteigende Fristen und bis zum Veranstaltungstag abgedeckt?</summary>
    private static string StaffelProblem(string staffel)
    {
        string problem = "";
        int vorT = 100000;
        double vorP = 0.0;
        foreach (var p in staffel.Split(';'))
        {
            var q = p.Split(':');
            if (q.Length != 2) return "Die Stornostaffel ist fehlerhaft formatiert.";
            int tage = (int)ToNum(q[0]);
            double pct = ToNum(q[1]);
            if (tage >= vorT) problem = "Die Fristen der Stornostaffel sind nicht absteigend geordnet.";
            if (pct < vorP) problem = "Die Stornostaffel ist nicht monoton steigend (spätere Stornierung günstiger als frühere).";
            vorT = tage;
            vorP = pct;
        }
        if (vorT != 0)
            problem = "Die Stornostaffel deckt den Zeitraum bis zum Veranstaltungstag nicht ab (letzte Stufe muss bei 0 Tagen beginnen).";
        return problem;
    }

    /// <summary>Führt Gegenprüfung und Verbesserungsinstanz aus. Rückgabe: Anzahl der Angriffspunkte.</summary>
    public static int Run(int cid)
    {
        Contract.AssertEditable(cid);
        if (!LegalCheck.HasRun(cid)) LegalCheck.Run(cid);
        LegalCheck.ClearFindings(cid, "GEGENPRUEFUNG|VERBESSERUNG");
        var c = Contract.GetContract(cid);
        string vid = c.S("VorgangID");
        string typ = Nz(c.S("Kundentyp"), "B2C");
        var col = Contract.StoredClauses(cid);
        var v = Agreement.GetVorgang(vid);
        var k = Agreement.KundeOf(vid);
        var t = Catalog.Totals(vid);
        string la = string.Join("\n", col.Select(d => d.S("Titel") + "\n" + d.S("Text"))).ToLowerInvariant();
        var journal = Db.Find("tblJournal", new Row { ["VorgangID"] = vid }, "ID");
        int anzahl = 0;

        void Angriff(int nr, string titel, string stufe, string text, string abhilfe, string rg = "")
        {
            LegalCheck.AddFinding(cid, nr, titel, "GEGENPRUEFUNG", stufe, text, rg, text, "", "", "regelbasiert");
            LegalCheck.AddFinding(cid, nr, titel, "VERBESSERUNG", stufe, "Abhilfe zu: " + titel, rg, "", abhilfe, "", "Vorschlag - keine Rechtsberatung");
            anzahl++;
        }

        string ThemaText(string thema) => string.Concat(col.Where(d => d.S("Thema") == thema).Select(d => "\n" + d.S("Text")));

        // 1 Feststellungen der Regelprüfung aufgreifen
        foreach (var r in LegalCheck.Findings(cid, "VALIDIERUNG"))
            if (LegalCheck.Rank(r.S("Stufe")) >= 2 && r.S("Titel") != "Form und Signatur")
                Angriff(r.I("KlauselNr"), r.S("Titel"), r.S("Stufe"),
                    "Unwirksamkeit/Angreifbarkeit: " + Nz(r.S("Angriffspunkte"), r.S("Begruendung")),
                    Nz(r.S("Vorschlag"), "Klausel überarbeiten.") + (r.B("Alternative") ? " Formulierung: " + r.S("Alternative") : ""),
                    r.S("Rechtsgrundlage"));

        // 2 Vertragslücken
        if (ThemaText("Verbindliche Teilnehmerzahl").Length == 0 && v.N("Personen") > 0)
            Angriff(0, "Lücke: Teilnehmerzahl", "ORANGE",
                "Der Vertrag regelt nicht, bis wann die Teilnehmerzahl verbindlich wird; bei weniger Gästen wird nur der tatsächliche Verzehr geschuldet.",
                "Klausel »Verbindliche Teilnehmerzahl« aus der Klauselbibliothek aktivieren.", "§§ 133, 157 BGB");
        if (ThemaText("Veranstaltungsverlängerung").Length == 0)
            Angriff(0, "Lücke: Verlängerung", "GELB",
                "Für eine Überschreitung der vereinbarten Endzeit fehlt eine Vergütungsregelung; Mehrkosten sind nur über gesetzliche Ansprüche durchsetzbar.",
                "Klausel »Veranstaltungsverlängerung« aufnehmen und Stundensatz im Leistungsverzeichnis ausweisen.");
        if (ThemaText("Beschädigungen").Length == 0)
            Angriff(0, "Lücke: Beschädigungen", "GELB", "Keine Regelung zur Verantwortlichkeit für Schäden durch Gäste und beauftragte Dritte.",
                "Klausel »Beschädigungen« aufnehmen.");
        if (v.N("Musik") == 1 && !HasAny(la, "gema|urheberrecht|verwertungsgesellschaft"))
            Angriff(0, "Lücke: Musiknutzung", "GELB",
                "Musikdarbietung vereinbart, aber Anmeldung und Vergütung von Urheberrechten (Verwertungsgesellschaft) sind nicht geregelt.",
                "Klausel zu Musik/Verwertungsgesellschaften aktivieren (Merkmal »Musik« im Vorgang).", "UrhG (Einzelnorm nicht hinterlegt)");
        string s = (v.S("Sonderwuensche") + " " + v.S("Dekoration") + " " + v.S("Nebenabsprachen")).ToLowerInvariant();
        foreach (var j in journal) s += " " + j.S("Inhalt").ToLowerInvariant();
        if (HasAny(s, "dj|band|fotograf|florist|caterer|musiker|künstler|alleinunterhalter") && ThemaText("Fremddienstleister").Length == 0)
            Angriff(0, "Lücke: Fremddienstleister", "ORANGE",
                "Absprachen bzw. Vorgangsakte erwähnen externe Dienstleister, der Vertrag enthält dazu keine Regelung (Zutritt, Haftung, Stromanschluss, Zeiten).",
                "Merkmal »Fremddienstleister« im Vorgang setzen; die Klausel wird automatisch aufgenommen.");
        if (v.S("AufbauAb").Trim().Length == 0 && HasAny(Agreement.EventGruppen(v.S("Veranstaltungsart")), "AUFBAU"))
            Angriff(0, "Lücke: Aufbau- und Abbauzeiten", "GELB",
                "Aufbau- und Abbauzeiten sind nicht gesondert vereinbart; der Auftraggeber kann sich auf Zutritt erst zum Veranstaltungsbeginn bzw. die Räumung nach Belieben berufen.",
                "Aufbau- und Abbauzeiten im Vorgang erfassen.");

        // 3 Zahlungsansprüche
        if (v.N("MindestPersonen") <= 0 && t.N("PauschalePPNetto") + t.N("NettoFB") > 0)
            Angriff(0, "Zahlungsanspruch: Abrechnungsbasis", "ORANGE",
                "Personenbezogene Leistungen ohne garantierte Mindestpersonenzahl: Bei geringerer Teilnehmerzahl kann der Auftraggeber die Vergütung auf die tatsächlich erschienenen Personen beschränken.",
                "Garantierte Mindestpersonenzahl erfassen; die Klausel »Mindestpersonenzahl« wird automatisch aufgenommen.");
        if (v.N("Mindestumsatz") > 0)
        {
            string mt = ThemaText("Mindestumsatz").ToLowerInvariant();
            if (!(HasAny(mt, "speisen") && HasAny(mt, "getränke")))
                Angriff(0, "Zahlungsanspruch: Mindestumsatz", "ORANGE",
                    "Es ist nicht definiert, welche Umsätze auf den Mindestumsatz angerechnet werden (brutto/netto, Raummiete, Fremdleistungen).",
                    "In der Mindestumsatzklausel anrechenbare Umsätze und Bezugsgröße eindeutig bestimmen.", "§ 307 Abs. 1 S. 2 BGB");
        }
        if (v.N("AnzahlungProzent") <= 0 && t.N("Brutto") >= Db.CfgN("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ"))
            Angriff(0, "Zahlungsanspruch: keine Sicherheit", "GELB",
                "Kein Vorschuss vereinbart: Bei Zahlungsunfähigkeit oder Streit trägt der Auftragnehmer das volle Vorleistungsrisiko.",
                "Angemessene Anzahlung vereinbaren.");

        // 4 Stornierung
        string storno = ThemaText("Stornierung").ToLowerInvariant();
        if (storno.Length == 0)
        {
            Angriff(0, "Stornierung: keine Regelung", "ORANGE",
                "Ohne Stornoregelung muss der Auftragnehmer seinen Anspruch konkret berechnen und ersparte Aufwendungen sowie anderweitige Verwendung im Einzelnen darlegen.",
                "Stornoklausel der Klauselbibliothek aktivieren.", "§§ 537, 648 BGB");
        }
        else
        {
            string sp = StaffelProblem(Agreement.StornoStaffel(typ));
            if (sp.Length > 0)
                Angriff(0, "Stornierung: Staffel", "ORANGE", sp + " Die Pauschale ist damit nicht nachvollziehbar am typischen Schaden orientiert.",
                    "Stornostaffel in den Unternehmensrichtlinien korrigieren.",
                    typ == "B2C" ? "§ 309 Nr. 5 lit. a BGB" : "§ 307 BGB i. V. m. der Wertung des § 309 Nr. 5 lit. a BGB");
            if (!HasAny(storno, "textform"))
                Angriff(0, "Stornierung: Form/Zugang", "GELB",
                    "Form und maßgeblicher Zeitpunkt der Stornierung sind nicht geregelt; der Auftraggeber kann einen früheren (mündlichen) Stornozeitpunkt behaupten.",
                    "Textform und Maßgeblichkeit des Zugangs regeln.");
            if (HasAny(storno, "gesamtvergütung|gesamtpreis") && !storno.Contains(Contract.Fehlt.ToLowerInvariant()) && t.N("Brutto") <= 0)
                Angriff(0, "Stornierung: Bezugsgröße", "ORANGE", "Die Stornopauschale bezieht sich auf eine Gesamtvergütung, die nicht beziffert ist.",
                    "Leistungen erfassen, damit die Bezugsgröße bestimmt ist.");
        }

        // 5 Widersprüche zwischen Absprachen und Vertrag
        if (cid == Contract.LatestContractId(vid))
        {
            string imp = Contract.ChangeImpactText(vid);
            if (imp.Length > 0)
                Angriff(0, "Widerspruch Absprache/Vertrag", "ORANGE", "Der aktuelle Stand der Absprachen weicht vom Vertragstext ab:\n" + imp,
                    "Neue Version bzw. Nachtrag erzeugen und unterzeichnen lassen.");
        }
        if (v.S("Nebenabsprachen").Trim().Length > 0 && !LegalCheck.HasAushandlung(vid))
            Angriff(0, "Individuelle Nebenabsprachen", "ORANGE",
                "Nebenabsprachen sind als individuell vereinbart ausgewiesen; ein Aushandeln ist nicht dokumentiert. Es wird geltend gemacht werden, die Regelung sei vorformuliert und unterliege der AGB-Kontrolle.",
                "Verhandlungsverlauf in der Vorgangsakte dokumentieren (Journal-Typ »Aushandlung«).", "§ 305 Abs. 1 S. 3 BGB");

        // 6 Beweisprobleme
        bool hatBestaetigung = journal.Any(j => InList(j.S("Typ"), "Bestätigung|E-Mail"));
        foreach (var j in journal)
        {
            if (j.S("Typ") == "Telefonat" && j.N("Vertragsrelevant") == 1 && !hatBestaetigung)
            {
                string zeit = j.S("Zeit");
                if (zeit.Length > 10) zeit = zeit.Substring(0, 10);
                Angriff(0, "Beweis: mündliche Absprache", "GELB",
                    $"Vertragsrelevante telefonische Absprache vom {zeit} (»{j.S("Betreff")}«) ist nicht in Textform bestätigt; ihr Inhalt kann bestritten werden.",
                    "Absprache per E-Mail bestätigen und Bestätigung in der Vorgangsakte ablegen.", "§ 286 ZPO");
                break;
            }
        }
        Angriff(0, "Beweis: elektronische Unterschrift", "GELB",
            "Die Unterschrift auf dem Touchscreen ist eine einfache elektronische Signatur ohne Identitätsprüfung; die Urheberschaft kann bestritten werden, der Auftragnehmer trägt die Beweislast für den Vertragsschluss.",
            "Begleitende Indizien sichern: Vertragskopie sofort an die E-Mail-Adresse des Kunden senden, Anzahlung unter Angabe der Vorgangsnummer anfordern, Ausweisname bei Unterzeichnung abgleichen, Prüfwert des Dokuments protokollieren.",
            "Art. 25 Verordnung (EU) Nr. 910/2014; § 286 ZPO");
        if (typ != "B2C" && k.S("Vertreter").Trim().Length == 0)
            Angriff(0, "Beweis: Vertretungsmacht", "ORANGE",
                "Für den Geschäftskunden ist nicht dokumentiert, wer vertretungsberechtigt ist; die Gegenseite kann die Bindung an den Vertrag mangels Vertretungsmacht bestreiten.",
                "Vertretungsberechtigte Person und Funktion erfassen; bei Zweifeln Vollmacht oder Registerauszug anfordern.", "§§ 164, 177 BGB");
        if (!v.D("AngebotGueltigBis").HasValue)
            Angriff(0, "Annahmefrist", "GELB", "Keine Bindefrist für das Angebot: unklar, bis wann der Auftraggeber annehmen kann.",
                "Gültigkeit des Angebots erfassen.", "§§ 145-148 BGB");
        if (Db.Cfg("FIRMA_NAME").Length == 0)
            Angriff(0, "Parteibezeichnung", "ROT", "Der Auftragnehmer ist nicht eindeutig bezeichnet (Firmenstammdaten fehlen).",
                "Firmenstammdaten in den Einstellungen vervollständigen.");

        Audit.LogEvent("GEGENPRUEFUNG", "Vertrag", cid, $"{anzahl} Angriffspunkte");
        return anzahl;
    }
}
