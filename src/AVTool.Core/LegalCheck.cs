using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Legal Validation Engine: mehrstufige, regelbasierte Vertragsprüfung vor der Freigabe.
///
/// WICHTIG: Es handelt sich um eine automatisierte Regelprüfung anhand hinterlegter Kriterien. Sie ersetzt keine
/// anwaltliche Einzelfallprüfung und begründet keine Rechtssicherheit.
///
/// Stufen: GRUEN  = keine Auffälligkeit anhand der geprüften Grundlagen
///         GELB   = rechtlicher Interpretationsspielraum
///         ORANGE = erhöhtes rechtliches Risiko
///         ROT    = potenziell unwirksam oder unzulässig
///         GRAU   = Rechtslage nicht ausreichend verifiziert</summary>
public static class LegalCheck
{
    public const string Disclaimer = "Automatisierte Regelprüfung - keine anwaltliche Einzelfallprüfung, keine Gewähr für Rechtssicherheit.";

    /// <summary>Gleichbedeutend mit <see cref="Disclaimer"/> (Schreibweise der Vorlage).</summary>
    public const string DISCLAIMER = Disclaimer;

    private static string N(object? x) => Util.NStr(x);

    public static int Rank(string? stufe) => stufe switch { "ROT" => 4, "ORANGE" => 3, "GELB" => 2, "GRAU" => 1, _ => 0 };

    public static void AddFinding(int cid, int nr, string titel, string instanz, string stufe, string begruendung, string rg, string angriff,
        string vorschlag, string alternative = "", string verif = "")
    {
        Db.Insert("tblPruefung", new Row
        {
            ["VertragID"] = cid, ["KlauselNr"] = nr, ["Titel"] = titel, ["Instanz"] = instanz, ["Stufe"] = stufe, ["Begruendung"] = begruendung,
            ["Rechtsgrundlage"] = rg, ["Angriffspunkte"] = angriff, ["Vorschlag"] = vorschlag, ["Alternative"] = alternative,
            ["Pruefdatum"] = DateTime.Today, ["Verifizierung"] = verif,
        });
    }

    public static void ClearFindings(int cid, string instanzen)
    {
        foreach (var r in Db.Find("tblPruefung", new Row { ["VertragID"] = cid }))
            if (InList(r.S("Instanz"), instanzen)) Db.Delete("tblPruefung", r["ID"]);
    }

    public static List<Row> Findings(int cid, string instanz)
        => Db.Find("tblPruefung", new Row { ["VertragID"] = cid, ["Instanz"] = instanz }, "ID");

    public static bool HasRun(int cid) => Findings(cid, "VALIDIERUNG").Count > 0;

    public static string WorstLevel(int cid)
    {
        string w = "GRUEN";
        foreach (var r in Findings(cid, "VALIDIERUNG"))
            if (Rank(r.S("Stufe")) > Rank(w)) w = r.S("Stufe");
        return w;
    }

    /// <summary>Schlechteste Stufe einer einzelnen Klausel.</summary>
    public static string ClauseLevel(int cid, int nr)
    {
        string w = "GRUEN";
        foreach (var r in Findings(cid, "VALIDIERUNG"))
            if (r.I("KlauselNr") == nr && Rank(r.S("Stufe")) > Rank(w)) w = r.S("Stufe");
        return w;
    }

    private static string VerifText(string rgIds, string key)
    {
        string st = LegalKb.StatusOfList(rgIds);
        string t = st switch
        {
            "OK" => "Rechtsgrundlagen manuell geprüft und aktuell",
            "UNVERIFIZIERT" => "Rechtsgrundlagen NICHT verifiziert",
            "VERALTET" => "Prüfung der Rechtsgrundlagen veraltet",
            "FEHLT" => "Rechtsgrundlage fehlt in der Datenbank",
            _ => "Keine Rechtsgrundlage verknüpft",
        };
        var rows = Db.Find("tblKlauseln", new Row { ["KlauselKey"] = key }, "ID");
        if (rows.Count > 0 && rows[0].S("Pruefstatus") == "ENTWURF_UNGEPRUEFT") t += "; Klauseltext nicht anwaltlich geprüft";
        return t;
    }

    private static double NumBefore(string text, string wort)
    {
        int i = text.ToLowerInvariant().IndexOf(wort.ToLowerInvariant(), StringComparison.Ordinal);
        if (i < 0) return 0.0;
        int j = i - 1;
        while (j >= 0 && text[j] == ' ') j--;
        string s = "";
        while (j >= 0 && "0123456789,".IndexOf(text[j]) >= 0)
        {
            s = text[j] + s;
            j--;
        }
        return ToNum(s);
    }

    public static bool HasAushandlung(string vid) => Db.Find("tblJournal", new Row { ["VorgangID"] = vid, ["Typ"] = "Aushandlung" }).Count > 0;

    /// <summary>Prüft eine einzelne Klausel. Liefert die Anzahl der Feststellungen.</summary>
    public static int CheckClause(int cid, Row d, Row ctx, string typ)
    {
        string t = d.S("Text");
        string lt = t.ToLowerInvariant();
        int nr = d.I("Nr");
        string titel = d.S("Titel");
        string thema = d.S("Thema");
        string vf = VerifText(d.S("Rechtsgrundlagen"), d.S("KlauselKey"));
        bool b2c = typ == "B2C";
        int n = 0;

        void F(string stufe, string begr, string rg, string angriff, string vorschlag, string alt = "")
        {
            AddFinding(cid, nr, titel, "VALIDIERUNG", stufe, begr, rg, angriff, vorschlag, alt, vf);
            n++;
        }

        // 1 Pflichtangaben / offene Platzhalter
        if (t.Contains("{{") || t.Contains(Contract.Fehlt))
            F("ROT", "Die Klausel enthält nicht befüllte Pflichtangaben. Unvollständige Regelungen sind unbestimmt und im Streitfall nicht durchsetzbar.",
                "§ 307 Abs. 1 S. 2 BGB (Transparenz); §§ 133, 157 BGB", "Gegenseite bestreitet den Regelungsinhalt wegen Unbestimmtheit.",
                "Fehlende Angaben im Vorgang bzw. in den Firmenstammdaten ergänzen und Entwurf neu erzeugen.");
        if (d.S("KlauselKey") == "ANLAGE_1") return n;

        // 2 Pauschalierter Schadensersatz / Stornopauschalen
        if (InList(thema, "Stornierung|Nichterscheinen|Schadensersatz") || (HasAny(lt, "pauschal") && HasAny(lt, "schaden|entschädigung|storn")))
        {
            if (HasAny(lt, "pauschal|staffel|% ") && !HasAny(lt, "nachweis"))
                F(b2c ? "ROT" : "ORANGE",
                    "Pauschalierter Ersatzanspruch ohne ausdrückliche Gestattung des Nachweises, dass kein oder ein wesentlich geringerer Schaden entstanden ist.",
                    b2c ? "§ 309 Nr. 5 lit. b BGB" : "§ 307 BGB i. V. m. der Wertung des § 309 Nr. 5 BGB",
                    "Gesamte Pauschalierungsklausel unwirksam; Anspruch nur bei konkretem Schadensnachweis.",
                    "Gegenbeweis ausdrücklich gestatten.",
                    "Dem Auftraggeber bleibt der Nachweis gestattet, dass ein Schaden oder Anspruch überhaupt nicht oder nur in wesentlich niedrigerer Höhe als der Pauschale entstanden ist.");
            double pct = MaxPercent(t);
            if (pct >= 100)
                F(b2c ? "ROT" : "ORANGE",
                    $"Pauschale von {FmtPct(pct)}: übersteigt regelmäßig den nach dem gewöhnlichen Lauf der Dinge zu erwartenden Schaden, da ersparte Aufwendungen (insbesondere Wareneinsatz) nicht berücksichtigt sind.",
                    (b2c ? "§ 309 Nr. 5 lit. a BGB" : "§ 307 BGB i. V. m. der Wertung des § 309 Nr. 5 lit. a BGB") + "; §§ 537, 648 BGB",
                    "Pauschale sei überhöht und die Klausel insgesamt unwirksam.", "Staffel in den Unternehmensrichtlinien absenken (ersparte Aufwendungen abbilden).");
            else if (pct > Db.CfgN("POL_STORNO_MAX_PROZENT_WARN"))
                F("ORANGE", $"Pauschale von {FmtPct(pct)} liegt über dem internen Schwellenwert; die Angemessenheit muss im Streitfall belegt werden können.",
                    b2c ? "§ 309 Nr. 5 lit. a BGB" : "§ 307 BGB", "Pauschale übersteige den typischen Schaden.",
                    "Kalkulation der ersparten Aufwendungen dokumentieren oder Staffel absenken.");
            if (HasAny(lt, "pauschal|staffel") && !HasAny(lt, "erspart|anderweitig"))
                F("GELB", "Die Klausel erwähnt weder ersparte Aufwendungen noch eine anderweitige Verwendung.", "§§ 537 Abs. 1, 648 S. 2 BGB",
                    "Anrechnung ersparter Aufwendungen werde vertraglich abgeschnitten.",
                    "Hinweis auf Berücksichtigung ersparter Aufwendungen und anderweitiger Verwendung aufnehmen.");
        }

        // 3 Vertragsstrafe
        if (HasAny(lt, "vertragsstrafe") && !HasAny(lt, "vertragsstrafe ist nicht vereinbart|keine vertragsstrafe"))
        {
            if (b2c)
                F("ROT", "Vertragsstrafe gegenüber einem Verbraucher für Nichtabnahme, Zahlungsverzug oder Lösung vom Vertrag.", "§ 309 Nr. 6 BGB",
                    "Klausel unwirksam.", "Vertragsstrafe streichen; stattdessen pauschalierten Schadensersatz mit Gegenbeweismöglichkeit verwenden.");
            else
                F("GELB", "Vertragsstrafe im unternehmerischen Verkehr: Angemessenheit von Anlass und Höhe ist einzelfallabhängig.",
                    "§§ 307, 339, 343 BGB; § 348 HGB", "Unangemessene Höhe; fehlende Obergrenze.",
                    "Höhe begrenzen und Anrechnung auf Schadensersatz regeln; anwaltlich prüfen lassen.");
        }

        // 4 Haftungsausschluss / -begrenzung
        if (HasAny(lt, "haftung") && HasAny(lt, "ausgeschlossen|haftet nicht|keine haftung|haftung ist beschränkt|der höhe nach"))
        {
            if (!(HasAll(lt, "vorsatz|grob") && HasAny(lt, "leben") && HasAny(lt, "körper|gesundheit"))
                && !HasAny(lt, "regelungen dieses vertrags zur haftung|bleibt unberührt|bleiben unberührt"))
                F("ROT", "Haftungsausschluss bzw. -begrenzung ohne die zwingenden Ausnahmen für Vorsatz, grobe Fahrlässigkeit sowie Verletzung von Leben, Körper und Gesundheit.",
                    "§ 309 Nr. 7 lit. a und b BGB; im unternehmerischen Verkehr über § 307 BGB",
                    "Gesamte Haftungsklausel unwirksam (keine geltungserhaltende Reduktion); unbeschränkte gesetzliche Haftung.",
                    "Ausnahmen ausdrücklich aufnehmen oder auf die zentrale Haftungsklausel verweisen.",
                    "Standardklausel »Haftung« der Klauselbibliothek verwenden.");
        }

        // 5 Beweislast / Fiktionen
        if (HasAny(lt, "beweislast|gilt als genehmigt|gilt als anerkannt|gilt als zugegangen|gilt als abgenommen|bestätigt der auftraggeber, dass"))
            F(b2c ? "ORANGE" : "GELB", "Beweislastregelung, Tatsachenbestätigung oder Erklärungs-/Zugangsfiktion.",
                b2c ? "§ 309 Nr. 12 BGB; § 308 Nr. 5 und 6 BGB" : "§ 307 BGB", "Unzulässige Verschiebung der Beweislast bzw. unwirksame Fiktion.",
                "Fiktion streichen oder mit angemessener Frist und ausdrücklichem Hinweis ausgestalten; anwaltlich prüfen lassen.");

        // 6 Gerichtsstand
        if (HasAny(lt, "gerichtsstand") && !HasAny(lt, "gerichtsstand gelten die gesetzlichen|keine gerichtsstandsvereinbarung"))
        {
            if (b2c)
                F("ROT", "Gerichtsstandsvereinbarung gegenüber einem Verbraucher.", "§ 38 ZPO; § 307 BGB",
                    "Vereinbarung unwirksam; Verbraucher kann am gesetzlichen Gerichtsstand klagen/verklagt werden.",
                    "Gerichtsstandsklausel entfernen (Variante für Verbraucher verwenden).", "Für den Gerichtsstand gelten die gesetzlichen Vorschriften.");
            else if (ctx.N("KAUFMANN") != 1)
                F("ORANGE", "Gerichtsstandsvereinbarung, obwohl der Vertragspartner nicht als Kaufmann, juristische Person des öffentlichen Rechts oder öffentlich-rechtliches Sondervermögen erfasst ist.",
                    "§ 38 Abs. 1 ZPO", "Prorogation unwirksam.",
                    "Kaufmannseigenschaft im Kundenstamm prüfen und dokumentieren oder Variante ohne Gerichtsstand verwenden.");
        }

        // 7 Verzugszinsen und Mahnpauschalen
        if (HasAny(lt, "prozentpunkte"))
        {
            double z = NumBefore(t, "Prozentpunkte");
            if (b2c && z > 5)
                F("ROT", $"Verzugszins von {N(z)} Prozentpunkten über dem Basiszinssatz gegenüber einem Verbraucher übersteigt den gesetzlichen Satz.",
                    "§ 288 Abs. 1 BGB; § 309 Nr. 5 lit. a BGB", "Zinsklausel unwirksam.", "Auf die gesetzlichen Verzugsfolgen verweisen.",
                    "Kommt der Auftraggeber in Zahlungsverzug, gelten die gesetzlichen Regelungen.");
            else if (!b2c && z > 9)
                F("ORANGE", "Verzugszins über dem gesetzlichen Satz für Entgeltforderungen im unternehmerischen Verkehr.", "§ 288 Abs. 2 BGB; § 307 BGB",
                    "Überhöhter Zinssatz.", "Auf die gesetzlichen Verzugsfolgen verweisen.");
        }
        if (HasAny(lt, "mahngebühr|mahnkosten|mahnpauschale") && !HasAny(lt, "nachweis"))
            F(b2c ? "ORANGE" : "GELB", "Pauschale Mahnkosten ohne Gegenbeweismöglichkeit.",
                b2c ? "§ 309 Nr. 5 lit. b BGB" : "§ 307 BGB i. V. m. der Wertung des § 309 Nr. 5 BGB; § 288 Abs. 5 BGB", "Pauschale unwirksam.",
                "Gegenbeweis gestatten und Höhe an tatsächlichen Kosten orientieren.");

        // 8 Formklauseln
        if (HasAny(lt, "schriftform") && HasAny(lt, "gilt auch für die aufhebung|gilt auch für den verzicht|schriftformerfordernis selbst|auch für diese schriftformklausel"))
            F("ORANGE", "Doppelte Schriftformklausel: erweckt den Eindruck, mündliche Individualabreden seien unwirksam.", "§ 305b BGB; § 307 BGB",
                "Klausel unwirksam, da sie den Vorrang der Individualabrede verschleiert.",
                "Textform vorsehen und Vorrang individueller Abreden ausdrücklich klarstellen.",
                "Standardklausel »Vertragsänderungen« der Klauselbibliothek verwenden.");
        if (b2c && HasAny(lt, "bedarf der schriftform|bedürfen der schriftform|schriftlich zu erklären|schriftlich erfolgen|per einschreiben")
                && !HasAny(lt, "ersetzt nicht die gesetzliche schriftform"))
            F("ROT", "Für Erklärungen des Verbrauchers wird eine strengere Form als die Textform bzw. ein besonderes Zugangserfordernis verlangt.",
                "§ 309 Nr. 13 BGB", "Formvorgabe unwirksam; Erklärung in Textform (z. B. E-Mail) genügt.", "Textform vorsehen.");

        // 9 Aufrechnungsverbot
        if (HasAny(lt, "aufrechnung|aufrechnen") && !HasAll(lt, "unbestritten|rechtskräftig"))
            F("ROT", "Aufrechnungsbeschränkung ohne Ausnahme für unbestrittene und rechtskräftig festgestellte Forderungen.",
                b2c ? "§ 309 Nr. 3 BGB" : "§ 307 BGB i. V. m. der Wertung des § 309 Nr. 3 BGB (§ 310 Abs. 1 BGB)",
                "Aufrechnungsverbot unwirksam.", "Ausnahmen aufnehmen.", "Standardklausel zur Aufrechnung der Klauselbibliothek verwenden.");

        // 10 Preisanpassung
        if (HasAny(lt, "preisanpassung|preiserhöhung|preise zu erhöhen|preisänderung|preise anzupassen"))
        {
            if (b2c && ctx.N("TAGE_BIS_EVENT") <= 122)
                F("ROT", "Preiserhöhungsklausel bei Leistungserbringung innerhalb von vier Monaten nach Vertragsschluss gegenüber einem Verbraucher.",
                    "§ 309 Nr. 1 BGB", "Klausel unwirksam.", "Klausel streichen oder nur für Verträge mit längerer Vorlaufzeit verwenden.");
            else
                F("GELB", "Preisanpassungsklausel: Voraussetzungen und Umfang müssen konkret und nachvollziehbar bestimmt sein; ggf. Lösungsrecht erforderlich.",
                    "§ 307 Abs. 1 BGB", "Intransparente, einseitige Preisanpassung.",
                    "Anpassungskriterien (z. B. Kostenelemente) und Lösungsrecht regeln; anwaltlich prüfen lassen.");
        }

        // 11 Überraschende entgeltrelevante Regelung an unerwarteter Stelle
        if (InList(thema, "Schlussbestimmungen|Datenschutz|Hausrecht|Höhere Gewalt|Vertragsänderungen"))
        {
            if (t.Contains('€') || HasAny(lt, "gebühr|zuschlag|kostenpauschale|bearbeitungspauschale"))
                F("ORANGE", $"Entgeltrelevante Regelung unter der Überschrift »{thema}«, wo der Vertragspartner sie nicht erwartet.", "§ 305c Abs. 1 BGB",
                    "Klausel sei überraschend und nicht Vertragsbestandteil geworden.",
                    "Entgeltregelung in den Abschnitt zu Preisen/Zahlung verschieben und im Leistungsverzeichnis ausweisen.");
        }

        // 12 Transparenz in preisrelevanten Klauseln
        bool preisThema = InList(thema, "Mindestumsatz|Raummiete|Anzahlungen|Zahlungsfristen|Stornierung|Nichterscheinen|Veranstaltungsverlängerung|"
                                        + "Sonderöffnungszeiten|Zusätzlicher Personalbedarf|Preise und Umsatzsteuer");
        if (preisThema && HasAny(lt, "nach billigem ermessen|nach eigenem ermessen|in angemessener höhe|angemessenen aufschlag|angemessene gebühr|nach aufwand zu den jeweils gültigen"))
            F("GELB", "Unbestimmte Formulierung in einer entgeltrelevanten Klausel; Kosten müssen für den Vertragspartner kalkulierbar sein.",
                "§ 307 Abs. 1 S. 2 BGB", "Verstoß gegen das Transparenzgebot.", "Konkreten Betrag oder nachvollziehbaren Berechnungsmaßstab nennen.");

        // 13 Salvatorische Ersetzungsklausel
        if (HasAny(lt, "wirtschaftlich") && HasAny(lt, "am nächsten kommt|nahe kommt|nahekommt"))
            F("GELB", "Ersetzungsklausel: an die Stelle unwirksamer Bestimmungen tritt kraft Gesetzes das dispositive Recht.", "§ 306 Abs. 2 BGB",
                "Ersetzungsfiktion unwirksam.", "Auf die gesetzlichen Vorschriften verweisen.");

        // 14 Einseitiges Lösungsrecht des Verwenders
        if (HasAny(lt, "auftragnehmer") && HasAny(lt, "jederzeit ohne angabe von gründen|ohne angabe von gründen zurücktreten|jederzeit vom vertrag zurücktreten|jederzeit absagen"))
            F("ORANGE", "Rücktritts-/Absagerecht des Verwenders ohne sachlich gerechtfertigten und im Vertrag angegebenen Grund.",
                "§ 308 Nr. 3 BGB; § 307 BGB", "Lösungsrecht unwirksam.", "Konkrete, sachlich gerechtfertigte Rücktrittsgründe benennen.");

        // 15 Individualvereinbarung
        if (d.N("Individuell") == 1)
        {
            string vid = Db.Get("tblVertraege", cid)!.S("VorgangID");
            if (HasAushandlung(vid))
                F("GELB", "Als individuell gekennzeichnete Regelung; eine Aushandlung ist in der Vorgangsakte dokumentiert. Die Beweislast für das Aushandeln trägt der Verwender.",
                    "§ 305 Abs. 1 S. 3 BGB; § 305b BGB", "Bestreiten des Aushandelns; Regelung sei vorformuliert gestellt worden.",
                    "Dokumentation (Verhandlungsverlauf, Änderungswünsche des Kunden, Alternativen) aufbewahren.");
            else
                F("ORANGE", "Regelung ist als individuelle Vereinbarung gekennzeichnet, ein tatsächliches Aushandeln ist aber nicht dokumentiert. Die bloße Bezeichnung als Individualvereinbarung genügt nicht; ohne Aushandeln unterliegt die Regelung der AGB-Kontrolle.",
                    "§ 305 Abs. 1 S. 3 BGB; §§ 307 ff. BGB", "Regelung sei AGB und halte der Inhaltskontrolle nicht stand.",
                    "Aushandlung in der Vorgangsakte dokumentieren (Journal-Typ »Aushandlung«) oder Inhalt an AGB-Maßstäben messen.");
        }
        return n;
    }

    private static bool HasThema(List<Row> col, string thema) => col.Any(d => d.S("Thema") == thema);

    /// <summary>Prüfungen auf Vertragsebene (KlauselNr 0): Vollständigkeit, Widersprüche, Verbraucherschutz, Form.</summary>
    public static void CheckContract(int cid, List<Row> col, Row ctx, string typ, string vid)
    {
        var v = Agreement.GetVorgang(vid);
        var k = Agreement.KundeOf(vid);
        var t = Catalog.Totals(vid);
        bool b2c = typ == "B2C";

        void F(string titel, string stufe, string begr, string rg, string angriff, string vorschlag)
            => AddFinding(cid, 0, titel, "VALIDIERUNG", stufe, begr, rg, angriff, vorschlag);

        foreach (var p in "Präambel und Parteien|Vertragsgegenstand|Leistungsumfang|Zahlungsfristen|Stornierung|Haftung|Schlussbestimmungen".Split('|'))
            if (!HasThema(col, p))
                F("Vollständigkeit", "ORANGE", $"Wesentlicher Vertragsbestandteil fehlt: {p}.", "§§ 145 ff., 154 BGB",
                    "Regelungslücke; es gilt dispositives Gesetzesrecht.",
                    "Klauselbibliothek prüfen (aktive Klausel zum Thema vorhanden?) und Entwurf neu erzeugen.");
        if (!HasThema(col, "Datenschutz"))
            F("Vollständigkeit", "GELB", "Kein Datenschutzhinweis im Vertrag.", "Art. 13 DSGVO", "Verletzung von Informationspflichten.",
                "Datenschutzklausel aufnehmen und Datenschutzinformation aushändigen.");
        foreach (var p in Catalog.ForcedThemes(vid))
            if (!HasThema(col, p))
                F("Leistungsbezogene Regelung", "ORANGE",
                    $"Eine gewählte Leistung erfordert eine Regelung zum Thema »{p}«, die im Vertrag fehlt (Voraussetzung im Vorgang nicht gesetzt).",
                    "§ 307 Abs. 1 S. 2 BGB", "Leistung ohne vertragliche Rahmenbedingungen.",
                    "Zugehörige Angaben im Vorgang ergänzen (z. B. Exklusivnutzung, Mindestumsatz, Sonderöffnung).");
        if (t.I("Anzahl") == 0)
            F("Leistungen", "ROT", "Es sind keine Leistungen ausgewählt; das Leistungsverzeichnis ist leer.", "§§ 145 ff. BGB (Bestimmtheit)",
                "Kein bestimmbarer Vertragsinhalt, kein bezifferbarer Vergütungsanspruch.", "Leistungen im Beratungskatalog auswählen.");
        DateTime? datum = v.D("Datum");
        if (!datum.HasValue)
            F("Termin", "ROT", "Veranstaltungsdatum fehlt.", "§§ 145 ff. BGB", "Leistungszeit unbestimmt.", "Datum erfassen.");
        else if (datum.Value < DateTime.Today)
            F("Termin", "ORANGE", "Das Veranstaltungsdatum liegt in der Vergangenheit.", "", "Widerspruch zwischen Vertragsdatum und Leistungszeit.", "Datum prüfen.");
        if (v.N("MindestPersonen") > v.N("Personen") && v.N("Personen") > 0)
            F("Widerspruch", "ROT", $"Die garantierte Mindestpersonenzahl ({N(v.N("MindestPersonen"))}) übersteigt die Personenzahl ({N(v.N("Personen"))}).",
                "§ 305c Abs. 2 BGB (Unklarheitenregel)", "Widersprüchliche Angaben gehen zulasten des Verwenders.", "Personenzahlen korrigieren.");
        Row? raum = v.B("RaumID") ? Db.Get("tblRaeume", v["RaumID"]) : null;
        if (raum != null && raum.N("KapazitaetMax") > 0 && v.N("Personen") > raum.N("KapazitaetMax"))
            F("Widerspruch", "ORANGE", "Die Personenzahl übersteigt die hinterlegte Raumkapazität.",
                "§ 275 BGB; öffentlich-rechtliche Vorgaben (Versammlungsstätten, Brandschutz) im Einzelfall prüfen",
                "Leistung in vereinbarter Form nicht erbringbar; Schadensersatzrisiko.", "Raum oder Personenzahl anpassen.");
        if (v.N("AnzahlungProzent") > 0)
        {
            DateTime? faellig = v.D("AnzahlungFaellig");
            if (!faellig.HasValue)
                F("Zahlungsbedingungen", "ORANGE", "Anzahlung vereinbart, aber kein Fälligkeitstermin erfasst.", "§ 271 BGB; § 307 Abs. 1 S. 2 BGB",
                    "Fälligkeit unklar; Verzug nicht ohne Weiteres begründbar.", "Fälligkeitsdatum der Anzahlung erfassen.");
            else if (datum.HasValue && faellig.Value > datum.Value)
                F("Widerspruch", "ORANGE", "Die Anzahlung wird erst nach dem Veranstaltungstermin fällig.", "", "Widersprüchliche Zahlungsregelung.",
                    "Fälligkeit vor den Veranstaltungstermin legen.");
            if (b2c && v.N("AnzahlungProzent") > Db.CfgN("POL_ANZAHLUNG_MAX_B2C"))
                F("Zahlungsbedingungen", "GELB", $"Hohe Vorleistung des Verbrauchers ({FmtPct(v.N("AnzahlungProzent"))}).", "§ 307 Abs. 1 BGB; § 320 BGB",
                    "Unangemessene Vorleistungspflicht ohne Sicherheit.", "Anzahlung reduzieren oder sachlich begründen (z. B. hoher Fremdleistungsanteil).");
        }
        if (v.N("ZahlungszielTage") <= 0)
            F("Zahlungsbedingungen", "ORANGE", "Kein Zahlungsziel erfasst.", "§§ 271, 286 BGB", "Fälligkeit und Verzugseintritt unklar.", "Zahlungsziel in Tagen erfassen.");
        if (v.N("Anrechnung") == 1 && (ctx.N("RAUMMIETE") <= 0 || ctx.N("MINDESTUMSATZ") <= 0))
            F("Widerspruch", "ORANGE", "Anrechnung der Raummiete ist aktiviert, es fehlt aber Raummiete oder Umsatzschwelle.", "§ 307 Abs. 1 S. 2 BGB",
                "Abrechnungsmodell unbestimmt.", "Raummiete und Schwellenwert erfassen oder Anrechnung deaktivieren.");
        if (v.N("Abrechnungsmodell") == 2 && ctx.N("RAUMMIETE") > 0)
            F("Widerspruch", "GELB", "Abrechnungsmodell »Mindestumsatz ohne Raummiete«, das Leistungsverzeichnis enthält aber eine Raummiete.", "",
                "Widerspruch zwischen Absprache und Vertrag.", "Modell oder Positionen angleichen.");
        if (v.N("Exklusiv") == 1 && !HasThema(col, "Exklusivnutzung"))
            F("Vollständigkeit", "ORANGE", "Exklusive Raumnutzung vereinbart, aber keine Klausel zur Exklusivnutzung enthalten.", "",
                "Umfang der Exklusivität unklar.", "Klauselbibliothek prüfen.");
        if (b2c)
        {
            if (ctx.S("ABSCHLUSSORT") != "GESCHAEFTSRAUM")
                F("Verbraucherschutz", HasThema(col, "Widerrufsrecht") ? "GELB" : "ORANGE",
                    "Vertragsschluss außerhalb von Geschäftsräumen bzw. im Fernabsatz: Widerrufsrecht und vorvertragliche Informationspflichten sind zu prüfen. Für termingebundene Bewirtungs- und Freizeitleistungen kann eine gesetzliche Ausnahme vom Widerrufsrecht bestehen; ihre Voraussetzungen sind im Einzelfall festzustellen.",
                    "§§ 312b, 312c, 312d, 312g Abs. 2 Nr. 9, 355, 356 Abs. 3 BGB; Art. 246a § 1 EGBGB", "Widerruf des Vertrags; verlängerte Widerrufsfrist bei fehlender Belehrung.",
                    "Vertrag möglichst in den Geschäftsräumen schließen; andernfalls Informationspflichten erfüllen und Ausnahme anwaltlich bestätigen lassen.");
            if (!ctx.S("P_GESAMTPREIS").Contains("inkl. USt"))
                F("Preisangaben", "ROT", "Gegenüber Verbrauchern ist der Gesamtpreis einschließlich Umsatzsteuer anzugeben.", "§ 3 Abs. 1 i. V. m. § 2 Nr. 3 PAngV",
                    "Verstoß gegen Preisangabenrecht; Abmahnrisiko.", "Bruttopreise ausweisen.");
        }
        else if (k.S("Vertreter").Trim().Length == 0)
        {
            F("Vertretung", "GELB", "Für den Geschäftskunden ist keine vertretungsberechtigte Person erfasst.", "§§ 164 ff. BGB",
                "Bestreiten der Vertretungsmacht des Unterzeichners.", "Vertretungsberechtigte Person und Funktion erfassen; ggf. Vollmacht vorlegen lassen.");
        }
        if (cid == Contract.LatestContractId(vid))
        {
            string impact = Contract.ChangeImpactText(vid);
            if (impact.Length > 0)
                F("Aktualität", "ORANGE", "Absprachen oder Leistungen wurden nach Erstellung dieser Version geändert. Betroffene Vertragsbestandteile:\n" + impact,
                    "", "Widerspruch zwischen dokumentierter Absprache und Vertragsinhalt.", "Neue Vertragsversion bzw. Nachtrag erzeugen.");
        }
        F("Form und Signatur", "GELB",
            "Für diesen Vertragstyp ist nach den hinterlegten Regeln keine gesetzliche Schriftform bekannt. Die Unterschrift auf dem Touchscreen ist eine einfache elektronische Signatur; sie ist keine qualifizierte elektronische Signatur und ersetzt nicht die gesetzliche Schriftform. Ihr Beweiswert unterliegt der freien richterlichen Beweiswürdigung.",
            "§§ 126, 126a, 126b, 127 BGB; Art. 3 Nr. 10-12, Art. 25 Verordnung (EU) Nr. 910/2014; § 286 ZPO",
            "Bestreiten der Urheberschaft der Unterschrift.",
            "Vertragskopie unmittelbar per E-Mail an den Kunden senden (Versandprotokoll), Anzahlung als Bestätigungshandlung anfordern, bei hohem Auftragswert zusätzlich Papierunterschrift oder qualifizierte Signatur erwägen.");
    }

    /// <summary>Führt die vollständige Prüfung einer Vertragsversion durch. Rückgabe: schlechteste Stufe.</summary>
    public static string Run(int cid)
    {
        Contract.AssertEditable(cid);
        var c = Contract.GetContract(cid);
        string vid = c.S("VorgangID");
        string typ = Nz(c.S("Kundentyp"), "B2C");
        var ctx = Contract.BuildContext(vid);
        var col = Contract.StoredClauses(cid);
        ClearFindings(cid, "VALIDIERUNG");
        foreach (var d in col)
        {
            int n = CheckClause(cid, d, ctx, typ);
            if (n == 0 && d.S("KlauselKey") != "ANLAGE_1")
            {
                string st = LegalKb.StatusOfList(d.S("Rechtsgrundlagen"));
                string vf = VerifText(d.S("Rechtsgrundlagen"), d.S("KlauselKey"));
                if (st == "OK")
                    AddFinding(cid, d.I("Nr"), d.S("Titel"), "VALIDIERUNG", "GRUEN", "Keine Auffälligkeit anhand der geprüften Grundlagen.",
                        LegalKb.ZitatListe(d.S("Rechtsgrundlagen")), "", "", "", vf);
                else
                    AddFinding(cid, d.I("Nr"), d.S("Titel"), "VALIDIERUNG", "GRAU",
                        "Die Regelprüfung ergab keine Auffälligkeit; die zugeordneten Rechtsgrundlagen sind jedoch nicht (aktuell) verifiziert. Eine Aussage zur Rechtslage ist daher nicht möglich.",
                        LegalKb.ZitatListe(d.S("Rechtsgrundlagen")), "",
                        "Rechtsgrundlagen in der Rechtsdatenbank gegen die amtliche Quelle prüfen und als geprüft dokumentieren.", "", vf);
            }
        }
        CheckContract(cid, col, ctx, typ, vid);
        if (c.S("Status") == "Entwurf") Db.Update("tblVertraege", cid, new Row { ["Status"] = "Geprüft" });
        string w = WorstLevel(cid);
        Audit.LogEvent("VERTRAGSPRUEFUNG", "Vertrag", cid, "Ergebnis " + w);
        return w;
    }

    /// <summary>Textdarstellung der Feststellungen einer Instanz (nur interner Modus).</summary>
    public static string Report(int cid, string instanz, int nurNr = -1)
    {
        string s = "";
        foreach (var r in Findings(cid, instanz))
        {
            int nr = r.I("KlauselNr");
            if (nurNr >= 0 && nr != nurNr) continue;
            s += $"[{r.S("Stufe")}] {(nr > 0 && nr < 900 ? $"§ {nr} " : "")}{r.S("Titel")}\n";
            s += "Begründung: " + r.S("Begruendung") + "\n";
            if (r.B("Rechtsgrundlage")) s += "Rechtsgrundlage: " + r.S("Rechtsgrundlage") + "\n";
            if (r.B("Angriffspunkte")) s += "Angriffspunkte: " + r.S("Angriffspunkte") + "\n";
            if (r.B("Vorschlag")) s += "Verbesserung: " + r.S("Vorschlag") + "\n";
            if (r.B("Alternative")) s += "Alternative Formulierung: " + r.S("Alternative") + "\n";
            s += "Prüfdatum: " + FmtDate(r.D("Pruefdatum"));
            if (r.B("Verifizierung")) s += " | Verifizierung: " + r.S("Verifizierung");
            s += "\n\n";
        }
        if (s.Length > 0) s += Disclaimer;
        return s;
    }
}
