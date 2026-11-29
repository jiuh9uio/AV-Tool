"""Adversarial Review Engine: zweistufige Gegenpruefung.

Instanz 1 (GEGENPRUEFUNG): betrachtet den Vertrag aus Sicht eines gegnerischen Rechtsanwalts.
Instanz 2 (VERBESSERUNG): leitet zu jedem Angriffspunkt eine rechtlich zulaessige Abhilfe aus einem festen
                          Massnahmenkatalog ab (keine frei erfundenen Klauseltexte).
Regelbasiert und deterministisch - ersetzt keine anwaltliche Pruefung.
"""
from . import audit, db, legalcheck
from .util import has_any, in_list, nz, to_num


def _staffel_problem(staffel):
    """Staffel monoton steigend, absteigende Fristen und bis zum Veranstaltungstag abgedeckt?"""
    problem = ""
    vor_t, vor_p = 100000, 0.0
    for p in staffel.split(";"):
        q = p.split(":")
        if len(q) != 2:
            return "Die Stornostaffel ist fehlerhaft formatiert."
        tage, pct = int(to_num(q[0])), to_num(q[1])
        if tage >= vor_t:
            problem = "Die Fristen der Stornostaffel sind nicht absteigend geordnet."
        if pct < vor_p:
            problem = "Die Stornostaffel ist nicht monoton steigend (spätere Stornierung günstiger als frühere)."
        vor_t, vor_p = tage, pct
    if vor_t != 0:
        problem = "Die Stornostaffel deckt den Zeitraum bis zum Veranstaltungstag nicht ab (letzte Stufe muss bei 0 Tagen beginnen)."
    return problem


def run(cid):
    """Fuehrt Gegenpruefung und Verbesserungsinstanz aus. Rueckgabe: Anzahl der Angriffspunkte."""
    from . import agreement, catalog, contract
    contract.assert_editable(cid)
    if not legalcheck.has_run(cid):
        legalcheck.run(cid)
    legalcheck.clear_findings(cid, "GEGENPRUEFUNG|VERBESSERUNG")
    c = contract.get_contract(cid)
    vid = c["VorgangID"]
    typ = nz(c["Kundentyp"], "B2C")
    col = contract.stored_clauses(cid)
    v = agreement.get_vorgang(vid)
    k = agreement.kunde_of(vid)
    t = catalog.totals(vid)
    la = "\n".join(d["Titel"] + "\n" + d["Text"] for d in col).lower()
    journal = db.find("tblJournal", order="ID", VorgangID=vid)
    anzahl = 0

    def angriff(nr, titel, stufe, text, abhilfe, rg=""):
        nonlocal anzahl
        legalcheck.add_finding(cid, nr, titel, "GEGENPRUEFUNG", stufe, text, rg, text, "", "", "regelbasiert")
        legalcheck.add_finding(cid, nr, titel, "VERBESSERUNG", stufe, "Abhilfe zu: " + titel, rg, "", abhilfe, "", "Vorschlag - keine Rechtsberatung")
        anzahl += 1

    def thema_text(thema):
        return "".join("\n" + d["Text"] for d in col if d["Thema"] == thema)

    # 1 Feststellungen der Regelpruefung aufgreifen
    for r in legalcheck.findings(cid, "VALIDIERUNG"):
        if legalcheck.rank(r["Stufe"]) >= 2 and r["Titel"] != "Form und Signatur":
            angriff(int(r["KlauselNr"]), r["Titel"], r["Stufe"],
                    "Unwirksamkeit/Angreifbarkeit: " + nz(r["Angriffspunkte"], r["Begruendung"]),
                    nz(r["Vorschlag"], "Klausel überarbeiten.") + (" Formulierung: " + r["Alternative"] if r["Alternative"] else ""),
                    r["Rechtsgrundlage"])

    # 2 Vertragsluecken
    if not thema_text("Verbindliche Teilnehmerzahl") and v["Personen"] > 0:
        angriff(0, "Lücke: Teilnehmerzahl", "ORANGE",
                "Der Vertrag regelt nicht, bis wann die Teilnehmerzahl verbindlich wird; bei weniger Gästen wird nur der tatsächliche Verzehr geschuldet.",
                "Klausel »Verbindliche Teilnehmerzahl« aus der Klauselbibliothek aktivieren.", "§§ 133, 157 BGB")
    if not thema_text("Veranstaltungsverlängerung"):
        angriff(0, "Lücke: Verlängerung", "GELB",
                "Für eine Überschreitung der vereinbarten Endzeit fehlt eine Vergütungsregelung; Mehrkosten sind nur über gesetzliche Ansprüche durchsetzbar.",
                "Klausel »Veranstaltungsverlängerung« aufnehmen und Stundensatz im Leistungsverzeichnis ausweisen.")
    if not thema_text("Beschädigungen"):
        angriff(0, "Lücke: Beschädigungen", "GELB", "Keine Regelung zur Verantwortlichkeit für Schäden durch Gäste und beauftragte Dritte.",
                "Klausel »Beschädigungen« aufnehmen.")
    if v["Musik"] == 1 and not has_any(la, "gema|urheberrecht|verwertungsgesellschaft"):
        angriff(0, "Lücke: Musiknutzung", "GELB",
                "Musikdarbietung vereinbart, aber Anmeldung und Vergütung von Urheberrechten (Verwertungsgesellschaft) sind nicht geregelt.",
                "Klausel zu Musik/Verwertungsgesellschaften aktivieren (Merkmal »Musik« im Vorgang).", "UrhG")
    s = (v["Sonderwuensche"] + " " + v["Dekoration"] + " " + v["Nebenabsprachen"]).lower()
    for j in journal:
        s += " " + j["Inhalt"].lower()
    if has_any(s, "dj|band|fotograf|florist|caterer|musiker|künstler|alleinunterhalter") and not thema_text("Fremddienstleister"):
        angriff(0, "Lücke: Fremddienstleister", "ORANGE",
                "Absprachen bzw. Vorgangsakte erwähnen externe Dienstleister, der Vertrag enthält dazu keine Regelung (Zutritt, Haftung, Stromanschluss, Zeiten).",
                "Merkmal »Fremddienstleister« im Vorgang setzen; die Klausel wird automatisch aufgenommen.")
    if not v["AufbauAb"].strip() and has_any(agreement.event_gruppen(v["Veranstaltungsart"]), "AUFBAU"):
        angriff(0, "Lücke: Aufbau- und Abbauzeiten", "GELB",
                "Aufbau- und Abbauzeiten sind nicht gesondert vereinbart; der Auftraggeber kann sich auf Zutritt erst zum Veranstaltungsbeginn bzw. die Räumung nach Belieben berufen.",
                "Aufbau- und Abbauzeiten im Vorgang erfassen.")

    # 3 Zahlungsansprueche
    if v["MindestPersonen"] <= 0 and t["PauschalePPNetto"] + t["NettoFB"] > 0:
        angriff(0, "Zahlungsanspruch: Abrechnungsbasis", "ORANGE",
                "Personenbezogene Leistungen ohne garantierte Mindestpersonenzahl: Bei geringerer Teilnehmerzahl kann der Auftraggeber die Vergütung auf die tatsächlich erschienenen Personen beschränken.",
                "Garantierte Mindestpersonenzahl erfassen; die Klausel »Mindestpersonenzahl« wird automatisch aufgenommen.")
    if v["Mindestumsatz"] > 0:
        mt = thema_text("Mindestumsatz").lower()
        if not (has_any(mt, "speisen") and has_any(mt, "getränke")):
            angriff(0, "Zahlungsanspruch: Mindestumsatz", "ORANGE",
                    "Es ist nicht definiert, welche Umsätze auf den Mindestumsatz angerechnet werden (brutto/netto, Raummiete, Fremdleistungen).",
                    "In der Mindestumsatzklausel anrechenbare Umsätze und Bezugsgröße eindeutig bestimmen.", "§ 307 Abs. 1 S. 2 BGB")
    if v["AnzahlungProzent"] <= 0 and t["Brutto"] >= db.cfgn("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ"):
        angriff(0, "Zahlungsanspruch: keine Sicherheit", "GELB",
                "Kein Vorschuss vereinbart: Bei Zahlungsunfähigkeit oder Streit trägt der Auftragnehmer das volle Vorleistungsrisiko.",
                "Angemessene Anzahlung vereinbaren.")

    # 4 Stornierung
    storno = thema_text("Stornierung").lower()
    if not storno:
        angriff(0, "Stornierung: keine Regelung", "ORANGE",
                "Ohne Stornoregelung muss der Auftragnehmer seinen Anspruch konkret berechnen und ersparte Aufwendungen sowie anderweitige Verwendung im Einzelnen darlegen.",
                "Stornoklausel der Klauselbibliothek aktivieren.", "§§ 537, 648 BGB")
    else:
        sp = _staffel_problem(agreement.storno_staffel(typ))
        if sp:
            angriff(0, "Stornierung: Staffel", "ORANGE", sp + " Die Pauschale ist damit nicht nachvollziehbar am typischen Schaden orientiert.",
                    "Stornostaffel in den Unternehmensrichtlinien korrigieren.", "§ 309 Nr. 5 BGB")
        if not has_any(storno, "textform"):
            angriff(0, "Stornierung: Form/Zugang", "GELB",
                    "Form und maßgeblicher Zeitpunkt der Stornierung sind nicht geregelt; der Auftraggeber kann einen früheren (mündlichen) Stornozeitpunkt behaupten.",
                    "Textform und Maßgeblichkeit des Zugangs regeln.")
        if has_any(storno, "gesamtvergütung|gesamtpreis") and contract.FEHLT.lower() not in storno and t["Brutto"] <= 0:
            angriff(0, "Stornierung: Bezugsgröße", "ORANGE", "Die Stornopauschale bezieht sich auf eine Gesamtvergütung, die nicht beziffert ist.",
                    "Leistungen erfassen, damit die Bezugsgröße bestimmt ist.")

    # 5 Widersprueche zwischen Absprachen und Vertrag
    if cid == contract.latest_contract_id(vid):
        imp = contract.change_impact_text(vid)
        if imp:
            angriff(0, "Widerspruch Absprache/Vertrag", "ORANGE", "Der aktuelle Stand der Absprachen weicht vom Vertragstext ab:\n" + imp,
                    "Neue Version bzw. Nachtrag erzeugen und unterzeichnen lassen.")
    if v["Nebenabsprachen"].strip() and not legalcheck.has_aushandlung(vid):
        angriff(0, "Individuelle Nebenabsprachen", "ORANGE",
                "Nebenabsprachen sind als individuell vereinbart ausgewiesen; ein Aushandeln ist nicht dokumentiert. Es wird geltend gemacht werden, die Regelung sei vorformuliert und unterliege der AGB-Kontrolle.",
                "Verhandlungsverlauf in der Vorgangsakte dokumentieren (Journal-Typ »Aushandlung«).", "§ 305 Abs. 1 S. 3 BGB")

    # 6 Beweisprobleme
    hat_bestaetigung = any(in_list(j["Typ"], "Bestätigung|E-Mail") for j in journal)
    for j in journal:
        if j["Typ"] == "Telefonat" and j["Vertragsrelevant"] == 1 and not hat_bestaetigung:
            angriff(0, "Beweis: mündliche Absprache", "GELB",
                    "Vertragsrelevante telefonische Absprache vom %s (»%s«) ist nicht in Textform bestätigt; ihr Inhalt kann bestritten werden."
                    % (j["Zeit"][:10], j["Betreff"]),
                    "Absprache per E-Mail bestätigen und Bestätigung in der Vorgangsakte ablegen.", "§ 286 ZPO")
            break
    angriff(0, "Beweis: elektronische Unterschrift", "GELB",
            "Die Unterschrift auf dem Touchscreen ist eine einfache elektronische Signatur ohne Identitätsprüfung; die Urheberschaft kann bestritten werden, der Auftragnehmer trägt die Beweislast für den Vertragsschluss.",
            "Begleitende Indizien sichern: Vertragskopie sofort an die E-Mail-Adresse des Kunden senden, Anzahlung unter Angabe der Vorgangsnummer anfordern, Ausweisname bei Unterzeichnung abgleichen, Prüfwert des Dokuments protokollieren.",
            "Art. 25 Verordnung (EU) Nr. 910/2014; § 286 ZPO")
    if typ != "B2C" and not nz(k.get("Vertreter")).strip():
        angriff(0, "Beweis: Vertretungsmacht", "ORANGE",
                "Für den Geschäftskunden ist nicht dokumentiert, wer vertretungsberechtigt ist; die Gegenseite kann die Bindung an den Vertrag mangels Vertretungsmacht bestreiten.",
                "Vertretungsberechtigte Person und Funktion erfassen; bei Zweifeln Vollmacht oder Registerauszug anfordern.", "§§ 164, 177 BGB")
    if not v["AngebotGueltigBis"]:
        angriff(0, "Annahmefrist", "GELB", "Keine Bindefrist für das Angebot: unklar, bis wann der Auftraggeber annehmen kann.",
                "Gültigkeit des Angebots erfassen.", "§§ 145-148 BGB")
    if not db.cfg("FIRMA_NAME"):
        angriff(0, "Parteibezeichnung", "ROT", "Der Auftragnehmer ist nicht eindeutig bezeichnet (Firmenstammdaten fehlen).",
                "Firmenstammdaten in den Einstellungen vervollständigen.")

    audit.log_event("GEGENPRUEFUNG", "Vertrag", cid, "%d Angriffspunkte" % anzahl)
    return anzahl
