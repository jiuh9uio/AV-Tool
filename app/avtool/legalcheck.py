"""Legal Validation Engine: mehrstufige, regelbasierte Vertragspruefung vor der Freigabe.

WICHTIG: Es handelt sich um eine automatisierte Regelpruefung anhand hinterlegter Kriterien. Sie ersetzt keine
anwaltliche Einzelfallpruefung und begruendet keine Rechtssicherheit.

Stufen: GRUEN  = keine Auffaelligkeit anhand der geprueften Grundlagen
        GELB   = rechtlicher Interpretationsspielraum
        ORANGE = erhoehtes rechtliches Risiko
        ROT    = potenziell unwirksam oder unzulaessig
        GRAU   = Rechtslage nicht ausreichend verifiziert
"""
import datetime

from . import audit, db, legalkb
from .util import fmt_date, fmt_pct, has_all, has_any, in_list, max_percent, nz, to_num

DISCLAIMER = "Automatisierte Regelprüfung - keine anwaltliche Einzelfallprüfung, keine Gewähr für Rechtssicherheit."
_RANK = {"ROT": 4, "ORANGE": 3, "GELB": 2, "GRAU": 1}


def _n(x):
    from .agreement import n_str
    return n_str(x)


def rank(stufe):
    return _RANK.get(stufe, 0)


def add_finding(cid, nr, titel, instanz, stufe, begruendung, rg, angriff, vorschlag, alternative="", verif=""):
    db.insert("tblPruefung", dict(VertragID=cid, KlauselNr=nr, Titel=titel, Instanz=instanz, Stufe=stufe, Begruendung=begruendung,
                                  Rechtsgrundlage=rg, Angriffspunkte=angriff, Vorschlag=vorschlag, Alternative=alternative,
                                  Pruefdatum=datetime.date.today(), Verifizierung=verif))


def clear_findings(cid, instanzen):
    for r in db.find("tblPruefung", VertragID=cid):
        if in_list(r["Instanz"], instanzen):
            db.delete("tblPruefung", r["ID"])


def findings(cid, instanz):
    return db.find("tblPruefung", order="ID", VertragID=cid, Instanz=instanz)


def has_run(cid):
    return bool(findings(cid, "VALIDIERUNG"))


def worst_level(cid):
    w = "GRUEN"
    for r in findings(cid, "VALIDIERUNG"):
        if rank(r["Stufe"]) > rank(w):
            w = r["Stufe"]
    return w


def clause_level(cid, nr):
    """Schlechteste Stufe einer einzelnen Klausel."""
    w = "GRUEN"
    for r in findings(cid, "VALIDIERUNG"):
        if int(r["KlauselNr"]) == int(nr) and rank(r["Stufe"]) > rank(w):
            w = r["Stufe"]
    return w


def _verif_text(rg_ids, key):
    st = legalkb.status_of_list(rg_ids)
    t = {"OK": "Rechtsgrundlagen manuell geprüft und aktuell", "UNVERIFIZIERT": "Rechtsgrundlagen NICHT verifiziert",
         "VERALTET": "Prüfung der Rechtsgrundlagen veraltet", "FEHLT": "Rechtsgrundlage fehlt in der Datenbank"}.get(st, "Keine Rechtsgrundlage verknüpft")
    rows = db.find("tblKlauseln", order="ID", KlauselKey=key)
    if rows and rows[0]["Pruefstatus"] == "ENTWURF_UNGEPRUEFT":
        t += "; Klauseltext nicht anwaltlich geprüft"
    return t


def _num_before(text, wort):
    i = text.lower().find(wort.lower())
    if i < 0:
        return 0.0
    j = i - 1
    while j >= 0 and text[j] == " ":
        j -= 1
    s = ""
    while j >= 0 and text[j] in "0123456789,":
        s = text[j] + s
        j -= 1
    return to_num(s)


def has_aushandlung(vid):
    return bool(db.find("tblJournal", VorgangID=vid, Typ="Aushandlung"))


def check_clause(cid, d, ctx, typ):
    """Prueft eine einzelne Klausel. Liefert die Anzahl der Feststellungen."""
    t = d["Text"]
    lt = t.lower()
    nr = int(d["Nr"])
    titel = d["Titel"]
    thema = d["Thema"]
    vf = _verif_text(d["Rechtsgrundlagen"], d["KlauselKey"])
    b2c = typ == "B2C"
    n = 0

    def f(stufe, begr, rg, angriff, vorschlag, alt=""):
        nonlocal n
        add_finding(cid, nr, titel, "VALIDIERUNG", stufe, begr, rg, angriff, vorschlag, alt, vf)
        n += 1

    # 1 Pflichtangaben / offene Platzhalter
    from .contract import FEHLT
    if "{{" in t or FEHLT in t:
        f("ROT", "Die Klausel enthält nicht befüllte Pflichtangaben. Unvollständige Regelungen sind unbestimmt und im Streitfall nicht durchsetzbar.",
          "§ 307 Abs. 1 S. 2 BGB (Transparenz); §§ 133, 157 BGB", "Gegenseite bestreitet den Regelungsinhalt wegen Unbestimmtheit.",
          "Fehlende Angaben im Vorgang bzw. in den Firmenstammdaten ergänzen und Entwurf neu erzeugen.")
    if d["KlauselKey"] == "ANLAGE_1":
        return n

    # 2 Pauschalierter Schadensersatz / Stornopauschalen
    if in_list(thema, "Stornierung|Nichterscheinen|Schadensersatz") or (has_any(lt, "pauschal") and has_any(lt, "schaden|entschädigung|storn")):
        if has_any(lt, "pauschal|staffel|% ") and not has_any(lt, "nachweis"):
            f("ROT" if b2c else "ORANGE",
              "Pauschalierter Ersatzanspruch ohne ausdrückliche Gestattung des Nachweises, dass kein oder ein wesentlich geringerer Schaden entstanden ist.",
              "§ 309 Nr. 5 lit. b BGB" if b2c else "§ 307 BGB i. V. m. der Wertung des § 309 Nr. 5 BGB",
              "Gesamte Pauschalierungsklausel unwirksam; Anspruch nur bei konkretem Schadensnachweis.",
              "Gegenbeweis ausdrücklich gestatten.",
              "Dem Auftraggeber bleibt der Nachweis gestattet, dass ein Schaden oder Anspruch überhaupt nicht oder nur in wesentlich niedrigerer Höhe als der Pauschale entstanden ist.")
        pct = max_percent(t)
        if pct >= 100:
            f("ROT" if b2c else "ORANGE",
              "Pauschale von %s: übersteigt regelmäßig den nach dem gewöhnlichen Lauf der Dinge zu erwartenden Schaden, da ersparte Aufwendungen (insbesondere Wareneinsatz) nicht berücksichtigt sind." % fmt_pct(pct),
              ("§ 309 Nr. 5 lit. a BGB" if b2c else "§ 307 BGB i. V. m. der Wertung des § 309 Nr. 5 lit. a BGB") + "; §§ 537, 648 BGB",
              "Pauschale sei überhöht und die Klausel insgesamt unwirksam.", "Staffel in den Unternehmensrichtlinien absenken (ersparte Aufwendungen abbilden).")
        elif pct > db.cfgn("POL_STORNO_MAX_PROZENT_WARN"):
            f("ORANGE", "Pauschale von %s liegt über dem internen Schwellenwert; die Angemessenheit muss im Streitfall belegt werden können." % fmt_pct(pct),
              "§ 309 Nr. 5 lit. a BGB" if b2c else "§ 307 BGB", "Pauschale übersteige den typischen Schaden.",
              "Kalkulation der ersparten Aufwendungen dokumentieren oder Staffel absenken.")
        if has_any(lt, "pauschal|staffel") and not has_any(lt, "erspart|anderweitig"):
            f("GELB", "Die Klausel erwähnt weder ersparte Aufwendungen noch eine anderweitige Verwendung.", "§§ 537 Abs. 1, 648 S. 2 BGB",
              "Anrechnung ersparter Aufwendungen werde vertraglich abgeschnitten.",
              "Hinweis auf Berücksichtigung ersparter Aufwendungen und anderweitiger Verwendung aufnehmen.")

    # 3 Vertragsstrafe
    if has_any(lt, "vertragsstrafe") and not has_any(lt, "vertragsstrafe ist nicht vereinbart|keine vertragsstrafe"):
        if b2c:
            f("ROT", "Vertragsstrafe gegenüber einem Verbraucher für Nichtabnahme, Zahlungsverzug oder Lösung vom Vertrag.", "§ 309 Nr. 6 BGB",
              "Klausel unwirksam.", "Vertragsstrafe streichen; stattdessen pauschalierten Schadensersatz mit Gegenbeweismöglichkeit verwenden.")
        else:
            f("GELB", "Vertragsstrafe im unternehmerischen Verkehr: Angemessenheit von Anlass und Höhe ist einzelfallabhängig.",
              "§§ 307, 339, 343 BGB; § 348 HGB (nicht in Datenbank verifiziert)", "Unangemessene Höhe; fehlende Obergrenze.",
              "Höhe begrenzen und Anrechnung auf Schadensersatz regeln; anwaltlich prüfen lassen.")

    # 4 Haftungsausschluss / -begrenzung
    if has_any(lt, "haftung") and has_any(lt, "ausgeschlossen|haftet nicht|keine haftung|haftung ist beschränkt|der höhe nach"):
        if not (has_all(lt, "vorsatz|grob") and has_any(lt, "leben") and has_any(lt, "körper|gesundheit")) \
                and not has_any(lt, "regelungen dieses vertrags zur haftung|bleibt unberührt|bleiben unberührt"):
            f("ROT", "Haftungsausschluss bzw. -begrenzung ohne die zwingenden Ausnahmen für Vorsatz, grobe Fahrlässigkeit sowie Verletzung von Leben, Körper und Gesundheit.",
              "§ 309 Nr. 7 lit. a und b BGB; im unternehmerischen Verkehr über § 307 BGB",
              "Gesamte Haftungsklausel unwirksam (keine geltungserhaltende Reduktion); unbeschränkte gesetzliche Haftung.",
              "Ausnahmen ausdrücklich aufnehmen oder auf die zentrale Haftungsklausel verweisen.",
              "Standardklausel »Haftung« der Klauselbibliothek verwenden.")

    # 5 Beweislast / Fiktionen
    if has_any(lt, "beweislast|gilt als genehmigt|gilt als anerkannt|gilt als zugegangen|gilt als abgenommen|bestätigt der auftraggeber, dass"):
        f("ORANGE" if b2c else "GELB", "Beweislastregelung, Tatsachenbestätigung oder Erklärungs-/Zugangsfiktion.",
          "§ 309 Nr. 12 BGB; § 308 Nr. 5 und 6 BGB" if b2c else "§ 307 BGB", "Unzulässige Verschiebung der Beweislast bzw. unwirksame Fiktion.",
          "Fiktion streichen oder mit angemessener Frist und ausdrücklichem Hinweis ausgestalten; anwaltlich prüfen lassen.")

    # 6 Gerichtsstand
    if has_any(lt, "gerichtsstand") and not has_any(lt, "gerichtsstand gelten die gesetzlichen|keine gerichtsstandsvereinbarung"):
        if b2c:
            f("ROT", "Gerichtsstandsvereinbarung gegenüber einem Verbraucher.", "§ 38 ZPO; § 307 BGB",
              "Vereinbarung unwirksam; Verbraucher kann am gesetzlichen Gerichtsstand klagen/verklagt werden.",
              "Gerichtsstandsklausel entfernen (Variante für Verbraucher verwenden).", "Für den Gerichtsstand gelten die gesetzlichen Vorschriften.")
        elif to_num(ctx.get("KAUFMANN")) != 1:
            f("ORANGE", "Gerichtsstandsvereinbarung, obwohl der Vertragspartner nicht als Kaufmann, juristische Person des öffentlichen Rechts oder öffentlich-rechtliches Sondervermögen erfasst ist.",
              "§ 38 Abs. 1 ZPO", "Prorogation unwirksam.",
              "Kaufmannseigenschaft im Kundenstamm prüfen und dokumentieren oder Variante ohne Gerichtsstand verwenden.")

    # 7 Verzugszinsen und Mahnpauschalen
    if has_any(lt, "prozentpunkte"):
        z = _num_before(t, "Prozentpunkte")
        if b2c and z > 5:
            f("ROT", "Verzugszins von %s Prozentpunkten über dem Basiszinssatz gegenüber einem Verbraucher übersteigt den gesetzlichen Satz." % _n(z),
              "§ 288 Abs. 1 BGB; § 309 Nr. 5 BGB", "Zinsklausel unwirksam.", "Auf die gesetzlichen Verzugsfolgen verweisen.",
              "Kommt der Auftraggeber in Zahlungsverzug, gelten die gesetzlichen Regelungen.")
        elif (not b2c) and z > 9:
            f("ORANGE", "Verzugszins über dem gesetzlichen Satz für Entgeltforderungen im unternehmerischen Verkehr.", "§ 288 Abs. 2 BGB; § 307 BGB",
              "Überhöhter Zinssatz.", "Auf die gesetzlichen Verzugsfolgen verweisen.")
    if has_any(lt, "mahngebühr|mahnkosten|mahnpauschale") and not has_any(lt, "nachweis"):
        f("ORANGE" if b2c else "GELB", "Pauschale Mahnkosten ohne Gegenbeweismöglichkeit.", "§ 309 Nr. 5 BGB", "Pauschale unwirksam.",
          "Gegenbeweis gestatten und Höhe an tatsächlichen Kosten orientieren.")

    # 8 Formklauseln
    if has_any(lt, "schriftform") and has_any(lt, "gilt auch für die aufhebung|gilt auch für den verzicht|schriftformerfordernis selbst|auch für diese schriftformklausel"):
        f("ORANGE", "Doppelte Schriftformklausel: erweckt den Eindruck, mündliche Individualabreden seien unwirksam.", "§ 305b BGB; § 307 BGB",
          "Klausel unwirksam, da sie den Vorrang der Individualabrede verschleiert.",
          "Textform vorsehen und Vorrang individueller Abreden ausdrücklich klarstellen.",
          "Standardklausel »Vertragsänderungen« der Klauselbibliothek verwenden.")
    if b2c and has_any(lt, "bedarf der schriftform|bedürfen der schriftform|schriftlich zu erklären|schriftlich erfolgen|per einschreiben") \
            and not has_any(lt, "ersetzt nicht die gesetzliche schriftform"):
        f("ROT", "Für Erklärungen des Verbrauchers wird eine strengere Form als die Textform bzw. ein besonderes Zugangserfordernis verlangt.",
          "§ 309 Nr. 13 BGB", "Formvorgabe unwirksam; Erklärung in Textform (z. B. E-Mail) genügt.", "Textform vorsehen.")

    # 9 Aufrechnungsverbot
    if has_any(lt, "aufrechnung|aufrechnen") and not has_all(lt, "unbestritten|rechtskräftig"):
        f("ROT", "Aufrechnungsbeschränkung ohne Ausnahme für unbestrittene und rechtskräftig festgestellte Forderungen.", "§ 309 Nr. 3 BGB",
          "Aufrechnungsverbot unwirksam.", "Ausnahmen aufnehmen.", "Standardklausel zur Aufrechnung der Klauselbibliothek verwenden.")

    # 10 Preisanpassung
    if has_any(lt, "preisanpassung|preiserhöhung|preise zu erhöhen|preisänderung|preise anzupassen"):
        if b2c and to_num(ctx.get("TAGE_BIS_EVENT")) <= 122:
            f("ROT", "Preiserhöhungsklausel bei Leistungserbringung innerhalb von vier Monaten nach Vertragsschluss gegenüber einem Verbraucher.",
              "§ 309 Nr. 1 BGB", "Klausel unwirksam.", "Klausel streichen oder nur für Verträge mit längerer Vorlaufzeit verwenden.")
        else:
            f("GELB", "Preisanpassungsklausel: Voraussetzungen und Umfang müssen konkret und nachvollziehbar bestimmt sein; ggf. Lösungsrecht erforderlich.",
              "§ 307 Abs. 1 BGB", "Intransparente, einseitige Preisanpassung.",
              "Anpassungskriterien (z. B. Kostenelemente) und Lösungsrecht regeln; anwaltlich prüfen lassen.")

    # 11 Ueberraschende entgeltrelevante Regelung an unerwarteter Stelle
    if in_list(thema, "Schlussbestimmungen|Datenschutz|Hausrecht|Höhere Gewalt|Vertragsänderungen"):
        if "€" in t or has_any(lt, "gebühr|zuschlag|kostenpauschale|bearbeitungspauschale"):
            f("ORANGE", "Entgeltrelevante Regelung unter der Überschrift »%s«, wo der Vertragspartner sie nicht erwartet." % thema, "§ 305c Abs. 1 BGB",
              "Klausel sei überraschend und nicht Vertragsbestandteil geworden.",
              "Entgeltregelung in den Abschnitt zu Preisen/Zahlung verschieben und im Leistungsverzeichnis ausweisen.")

    # 12 Transparenz in preisrelevanten Klauseln
    preis_thema = in_list(thema, "Mindestumsatz|Raummiete|Anzahlungen|Zahlungsfristen|Stornierung|Nichterscheinen|Veranstaltungsverlängerung|"
                                 "Sonderöffnungszeiten|Zusätzlicher Personalbedarf|Preise und Umsatzsteuer")
    if preis_thema and has_any(lt, "nach billigem ermessen|nach eigenem ermessen|in angemessener höhe|angemessenen aufschlag|angemessene gebühr|nach aufwand zu den jeweils gültigen"):
        f("GELB", "Unbestimmte Formulierung in einer entgeltrelevanten Klausel; Kosten müssen für den Vertragspartner kalkulierbar sein.",
          "§ 307 Abs. 1 S. 2 BGB", "Verstoß gegen das Transparenzgebot.", "Konkreten Betrag oder nachvollziehbaren Berechnungsmaßstab nennen.")

    # 13 Salvatorische Ersetzungsklausel
    if has_any(lt, "wirtschaftlich") and has_any(lt, "am nächsten kommt|nahe kommt|nahekommt"):
        f("GELB", "Ersetzungsklausel: an die Stelle unwirksamer Bestimmungen tritt kraft Gesetzes das dispositive Recht.", "§ 306 Abs. 2 BGB",
          "Ersetzungsfiktion unwirksam.", "Auf die gesetzlichen Vorschriften verweisen.")

    # 14 Einseitiges Loesungsrecht des Verwenders
    if has_any(lt, "auftragnehmer") and has_any(lt, "jederzeit ohne angabe von gründen|ohne angabe von gründen zurücktreten|jederzeit vom vertrag zurücktreten|jederzeit absagen"):
        f("ORANGE", "Rücktritts-/Absagerecht des Verwenders ohne sachlich gerechtfertigten und im Vertrag angegebenen Grund.",
          "§ 308 Nr. 3 BGB; § 307 BGB", "Lösungsrecht unwirksam.", "Konkrete, sachlich gerechtfertigte Rücktrittsgründe benennen.")

    # 15 Individualvereinbarung
    if to_num(d["Individuell"]) == 1:
        vid = db.get("tblVertraege", cid)["VorgangID"]
        if has_aushandlung(vid):
            f("GELB", "Als individuell gekennzeichnete Regelung; eine Aushandlung ist in der Vorgangsakte dokumentiert. Die Beweislast für das Aushandeln trägt der Verwender.",
              "§ 305 Abs. 1 S. 3 BGB; § 305b BGB", "Bestreiten des Aushandelns; Regelung sei vorformuliert gestellt worden.",
              "Dokumentation (Verhandlungsverlauf, Änderungswünsche des Kunden, Alternativen) aufbewahren.")
        else:
            f("ORANGE", "Regelung ist als individuelle Vereinbarung gekennzeichnet, ein tatsächliches Aushandeln ist aber nicht dokumentiert. Die bloße Bezeichnung als Individualvereinbarung genügt nicht; ohne Aushandeln unterliegt die Regelung der AGB-Kontrolle.",
              "§ 305 Abs. 1 S. 3 BGB; §§ 307 ff. BGB", "Regelung sei AGB und halte der Inhaltskontrolle nicht stand.",
              "Aushandlung in der Vorgangsakte dokumentieren (Journal-Typ »Aushandlung«) oder Inhalt an AGB-Maßstäben messen.")
    return n


def _has_thema(col, thema):
    return any(d["Thema"] == thema for d in col)


def check_contract(cid, col, ctx, typ, vid):
    """Pruefungen auf Vertragsebene (KlauselNr 0): Vollstaendigkeit, Widersprueche, Verbraucherschutz, Form."""
    from . import agreement, catalog, contract
    v = agreement.get_vorgang(vid)
    k = agreement.kunde_of(vid)
    t = catalog.totals(vid)
    b2c = typ == "B2C"

    def f(titel, stufe, begr, rg, angriff, vorschlag):
        add_finding(cid, 0, titel, "VALIDIERUNG", stufe, begr, rg, angriff, vorschlag)

    for p in "Präambel und Parteien|Vertragsgegenstand|Leistungsumfang|Zahlungsfristen|Stornierung|Haftung|Schlussbestimmungen".split("|"):
        if not _has_thema(col, p):
            f("Vollständigkeit", "ORANGE", "Wesentlicher Vertragsbestandteil fehlt: %s." % p, "§§ 145 ff., 154 BGB",
              "Regelungslücke; es gilt dispositives Gesetzesrecht.",
              "Klauselbibliothek prüfen (aktive Klausel zum Thema vorhanden?) und Entwurf neu erzeugen.")
    if not _has_thema(col, "Datenschutz"):
        f("Vollständigkeit", "GELB", "Kein Datenschutzhinweis im Vertrag.", "Art. 13 DSGVO", "Verletzung von Informationspflichten.",
          "Datenschutzklausel aufnehmen und Datenschutzinformation aushändigen.")
    for p in catalog.forced_themes(vid):
        if not _has_thema(col, p):
            f("Leistungsbezogene Regelung", "ORANGE",
              "Eine gewählte Leistung erfordert eine Regelung zum Thema »%s«, die im Vertrag fehlt (Voraussetzung im Vorgang nicht gesetzt)." % p,
              "§ 307 Abs. 1 S. 2 BGB", "Leistung ohne vertragliche Rahmenbedingungen.",
              "Zugehörige Angaben im Vorgang ergänzen (z. B. Exklusivnutzung, Mindestumsatz, Sonderöffnung).")
    if t["Anzahl"] == 0:
        f("Leistungen", "ROT", "Es sind keine Leistungen ausgewählt; das Leistungsverzeichnis ist leer.", "§§ 145 ff. BGB (Bestimmtheit)",
          "Kein bestimmbarer Vertragsinhalt, kein bezifferbarer Vergütungsanspruch.", "Leistungen im Beratungskatalog auswählen.")
    if not v["Datum"]:
        f("Termin", "ROT", "Veranstaltungsdatum fehlt.", "§§ 145 ff. BGB", "Leistungszeit unbestimmt.", "Datum erfassen.")
    elif v["Datum"] < datetime.date.today():
        f("Termin", "ORANGE", "Das Veranstaltungsdatum liegt in der Vergangenheit.", "", "Widerspruch zwischen Vertragsdatum und Leistungszeit.", "Datum prüfen.")
    if v["MindestPersonen"] > v["Personen"] > 0:
        f("Widerspruch", "ROT", "Die garantierte Mindestpersonenzahl (%s) übersteigt die Personenzahl (%s)." % (_n(v["MindestPersonen"]), _n(v["Personen"])),
          "§ 305c Abs. 2 BGB (Unklarheitenregel)", "Widersprüchliche Angaben gehen zulasten des Verwenders.", "Personenzahlen korrigieren.")
    raum = db.get("tblRaeume", v["RaumID"]) if v["RaumID"] else None
    if raum and raum["KapazitaetMax"] > 0 and v["Personen"] > raum["KapazitaetMax"]:
        f("Widerspruch", "ORANGE", "Die Personenzahl übersteigt die hinterlegte Raumkapazität.",
          "§ 275 BGB; öffentlich-rechtliche Vorgaben (Versammlungsstätten, Brandschutz) im Einzelfall prüfen",
          "Leistung in vereinbarter Form nicht erbringbar; Schadensersatzrisiko.", "Raum oder Personenzahl anpassen.")
    if v["AnzahlungProzent"] > 0:
        if not v["AnzahlungFaellig"]:
            f("Zahlungsbedingungen", "ORANGE", "Anzahlung vereinbart, aber kein Fälligkeitstermin erfasst.", "§ 271 BGB; § 307 Abs. 1 S. 2 BGB",
              "Fälligkeit unklar; Verzug nicht ohne Weiteres begründbar.", "Fälligkeitsdatum der Anzahlung erfassen.")
        elif v["Datum"] and v["AnzahlungFaellig"] > v["Datum"]:
            f("Widerspruch", "ORANGE", "Die Anzahlung wird erst nach dem Veranstaltungstermin fällig.", "", "Widersprüchliche Zahlungsregelung.",
              "Fälligkeit vor den Veranstaltungstermin legen.")
        if b2c and v["AnzahlungProzent"] > db.cfgn("POL_ANZAHLUNG_MAX_B2C"):
            f("Zahlungsbedingungen", "GELB", "Hohe Vorleistung des Verbrauchers (%s)." % fmt_pct(v["AnzahlungProzent"]), "§ 307 Abs. 1 BGB; § 320 BGB",
              "Unangemessene Vorleistungspflicht ohne Sicherheit.", "Anzahlung reduzieren oder sachlich begründen (z. B. hoher Fremdleistungsanteil).")
    if v["ZahlungszielTage"] <= 0:
        f("Zahlungsbedingungen", "ORANGE", "Kein Zahlungsziel erfasst.", "§§ 271, 286 BGB", "Fälligkeit und Verzugseintritt unklar.", "Zahlungsziel in Tagen erfassen.")
    if v["Anrechnung"] == 1 and (to_num(ctx.get("RAUMMIETE")) <= 0 or to_num(ctx.get("MINDESTUMSATZ")) <= 0):
        f("Widerspruch", "ORANGE", "Anrechnung der Raummiete ist aktiviert, es fehlt aber Raummiete oder Umsatzschwelle.", "§ 307 Abs. 1 S. 2 BGB",
          "Abrechnungsmodell unbestimmt.", "Raummiete und Schwellenwert erfassen oder Anrechnung deaktivieren.")
    if v["Abrechnungsmodell"] == 2 and to_num(ctx.get("RAUMMIETE")) > 0:
        f("Widerspruch", "GELB", "Abrechnungsmodell »Mindestumsatz ohne Raummiete«, das Leistungsverzeichnis enthält aber eine Raummiete.", "",
          "Widerspruch zwischen Absprache und Vertrag.", "Modell oder Positionen angleichen.")
    if v["Exklusiv"] == 1 and not _has_thema(col, "Exklusivnutzung"):
        f("Vollständigkeit", "ORANGE", "Exklusive Raumnutzung vereinbart, aber keine Klausel zur Exklusivnutzung enthalten.", "",
          "Umfang der Exklusivität unklar.", "Klauselbibliothek prüfen.")
    if b2c:
        if ctx.get("ABSCHLUSSORT") != "GESCHAEFTSRAUM":
            f("Verbraucherschutz", "GELB" if _has_thema(col, "Widerrufsrecht") else "ORANGE",
              "Vertragsschluss außerhalb von Geschäftsräumen bzw. im Fernabsatz: Widerrufsrecht und vorvertragliche Informationspflichten sind zu prüfen. Für termingebundene Bewirtungs- und Freizeitleistungen kann eine gesetzliche Ausnahme vom Widerrufsrecht bestehen; ihre Voraussetzungen sind im Einzelfall festzustellen.",
              "§§ 312b, 312c, 312g Abs. 2 Nr. 9, 355 BGB; Art. 246a EGBGB", "Widerruf des Vertrags; verlängerte Widerrufsfrist bei fehlender Belehrung.",
              "Vertrag möglichst in den Geschäftsräumen schließen; andernfalls Informationspflichten erfüllen und Ausnahme anwaltlich bestätigen lassen.")
        if "inkl. USt" not in nz(ctx.get("P_GESAMTPREIS")):
            f("Preisangaben", "ROT", "Gegenüber Verbrauchern ist der Gesamtpreis einschließlich Umsatzsteuer anzugeben.", "§ 3 PAngV",
              "Verstoß gegen Preisangabenrecht; Abmahnrisiko.", "Bruttopreise ausweisen.")
    elif not nz(k.get("Vertreter")).strip():
        f("Vertretung", "GELB", "Für den Geschäftskunden ist keine vertretungsberechtigte Person erfasst.", "§§ 164 ff. BGB",
          "Bestreiten der Vertretungsmacht des Unterzeichners.", "Vertretungsberechtigte Person und Funktion erfassen; ggf. Vollmacht vorlegen lassen.")
    if cid == contract.latest_contract_id(vid):
        impact = contract.change_impact_text(vid)
        if impact:
            f("Aktualität", "ORANGE", "Absprachen oder Leistungen wurden nach Erstellung dieser Version geändert. Betroffene Vertragsbestandteile:\n" + impact,
              "", "Widerspruch zwischen dokumentierter Absprache und Vertragsinhalt.", "Neue Vertragsversion bzw. Nachtrag erzeugen.")
    f("Form und Signatur", "GELB",
      "Für diesen Vertragstyp ist nach den hinterlegten Regeln keine gesetzliche Schriftform bekannt. Die Unterschrift auf dem Touchscreen ist eine einfache elektronische Signatur; sie ist keine qualifizierte elektronische Signatur und ersetzt nicht die gesetzliche Schriftform. Ihr Beweiswert unterliegt der freien richterlichen Beweiswürdigung.",
      "§§ 126, 126a, 126b, 127 BGB; Art. 3 Nr. 10-12, Art. 25 Verordnung (EU) Nr. 910/2014; § 286 ZPO",
      "Bestreiten der Urheberschaft der Unterschrift.",
      "Vertragskopie unmittelbar per E-Mail an den Kunden senden (Versandprotokoll), Anzahlung als Bestätigungshandlung anfordern, bei hohem Auftragswert zusätzlich Papierunterschrift oder qualifizierte Signatur erwägen.")


def run(cid):
    """Fuehrt die vollstaendige Pruefung einer Vertragsversion durch. Rueckgabe: schlechteste Stufe."""
    from . import contract
    contract.assert_editable(cid)
    c = contract.get_contract(cid)
    vid = c["VorgangID"]
    typ = nz(c["Kundentyp"], "B2C")
    ctx = contract.build_context(vid)
    col = contract.stored_clauses(cid)
    clear_findings(cid, "VALIDIERUNG")
    for d in col:
        n = check_clause(cid, d, ctx, typ)
        if n == 0 and d["KlauselKey"] != "ANLAGE_1":
            st = legalkb.status_of_list(d["Rechtsgrundlagen"])
            vf = _verif_text(d["Rechtsgrundlagen"], d["KlauselKey"])
            if st == "OK":
                add_finding(cid, int(d["Nr"]), d["Titel"], "VALIDIERUNG", "GRUEN", "Keine Auffälligkeit anhand der geprüften Grundlagen.",
                            legalkb.zitat_liste(d["Rechtsgrundlagen"]), "", "", "", vf)
            else:
                add_finding(cid, int(d["Nr"]), d["Titel"], "VALIDIERUNG", "GRAU",
                            "Die Regelprüfung ergab keine Auffälligkeit; die zugeordneten Rechtsgrundlagen sind jedoch nicht (aktuell) verifiziert. Eine Aussage zur Rechtslage ist daher nicht möglich.",
                            legalkb.zitat_liste(d["Rechtsgrundlagen"]), "",
                            "Rechtsgrundlagen in der Rechtsdatenbank gegen die amtliche Quelle prüfen und als geprüft dokumentieren.", "", vf)
    check_contract(cid, col, ctx, typ, vid)
    if c["Status"] == "Entwurf":
        db.update("tblVertraege", cid, {"Status": "Geprüft"})
    w = worst_level(cid)
    audit.log_event("VERTRAGSPRUEFUNG", "Vertrag", cid, "Ergebnis " + w)
    return w


def report(cid, instanz, nur_nr=-1):
    """Textdarstellung der Feststellungen einer Instanz (nur interner Modus)."""
    s = ""
    for r in findings(cid, instanz):
        nr = int(r["KlauselNr"])
        if nur_nr >= 0 and nr != nur_nr:
            continue
        s += "[%s] %s%s\n" % (r["Stufe"], "§ %d " % nr if 0 < nr < 900 else "", r["Titel"])
        s += "Begründung: " + r["Begruendung"] + "\n"
        if r["Rechtsgrundlage"]:
            s += "Rechtsgrundlage: " + r["Rechtsgrundlage"] + "\n"
        if r["Angriffspunkte"]:
            s += "Angriffspunkte: " + r["Angriffspunkte"] + "\n"
        if r["Vorschlag"]:
            s += "Verbesserung: " + r["Vorschlag"] + "\n"
        if r["Alternative"]:
            s += "Alternative Formulierung: " + r["Alternative"] + "\n"
        s += "Prüfdatum: " + fmt_date(r["Pruefdatum"])
        if r["Verifizierung"]:
            s += " | Verifizierung: " + r["Verifizierung"]
        s += "\n\n"
    if s:
        s += DISCLAIMER
    return s
