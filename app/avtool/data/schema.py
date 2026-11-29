"""Datenmodell (relationale Tabellen als Excel-Blaetter, Zeile 1 = Feldnamen).

Typen: T = Text, N = Zahl, D = Datum. Erste Spalte ist immer der Primaerschluessel.
Fremdschluessel sind per Namenskonvention erkennbar (KundeID, VorgangID, VertragID ...).
"""

TABLES = {
    "tblConfig": [("Schluessel", "T"), ("Wert", "T"), ("Gruppe", "T"), ("Beschreibung", "T")],
    "tblBenutzer": [("ID", "N"), ("Name", "T"), ("Rolle", "T"), ("PinSalt", "T"), ("PinHash", "T"), ("Aktiv", "N")],
    "tblKunden": [
        ("ID", "N"), ("Typ", "T"), ("Kaufmann", "N"), ("Firma", "T"), ("Anrede", "T"), ("Vorname", "T"),
        ("Nachname", "T"), ("Vertreter", "T"), ("Strasse", "T"), ("PLZ", "T"), ("Ort", "T"), ("Email", "T"),
        ("Telefon", "T"), ("UStID", "T"), ("AngelegtAm", "D"), ("LetzteAktivitaet", "D"), ("Anonymisiert", "N"),
    ],
    "tblVorgaenge": [
        ("ID", "T"), ("KundeID", "N"), ("Status", "T"), ("Veranstaltungsart", "T"), ("Vertragstyp", "T"),
        ("Datum", "D"), ("Beginn", "T"), ("Ende", "T"), ("Personen", "N"), ("MindestPersonen", "N"),
        ("RaumID", "N"), ("Exklusiv", "N"), ("Serviceform", "T"), ("AufbauAb", "T"), ("AbbauBis", "T"),
        ("Technik", "T"), ("Personalbedarf", "T"), ("Sonderwuensche", "T"), ("Dekoration", "T"),
        ("Nebenabsprachen", "T"), ("Budget", "N"), ("ZahlungszielTage", "N"), ("AnzahlungProzent", "N"),
        ("AnzahlungFaellig", "D"), ("Abrechnungsmodell", "N"), ("Mindestumsatz", "N"), ("Anrechnung", "N"),
        ("RabattProzent", "N"), ("RabattGenehmigtVon", "T"), ("Sonderoeffnung", "N"), ("Fremddienstleister", "N"),
        ("EigeneSpeisen", "N"), ("Musik", "N"), ("Abschlussort", "T"), ("AngebotGueltigBis", "D"),
        ("Ansprechpartner", "T"), ("RechnungName", "T"), ("RechnungStrasse", "T"), ("RechnungPLZ", "T"),
        ("RechnungOrt", "T"), ("AngelegtVon", "T"), ("AngelegtAm", "D"), ("GeaendertAm", "D"),
    ],
    "tblPositionen": [
        ("ID", "N"), ("VorgangID", "T"), ("LeistungID", "N"), ("Kategorie", "T"), ("Bezeichnung", "T"),
        ("Menge", "N"), ("Einheit", "T"), ("EinzelNetto", "N"), ("UStSatz", "N"), ("SelbstkostenEinheit", "N"),
        ("Hinweis", "T"),
    ],
    "tblKatalog": [
        ("ID", "N"), ("Kategorie", "T"), ("Bezeichnung", "T"), ("Beschreibung", "T"), ("Einkaufskosten", "N"),
        ("Selbstkosten", "N"), ("NettoVK", "N"), ("UStSatz", "N"), ("BruttoVK", "N"), ("Einheit", "T"),
        ("Mindestmenge", "N"), ("Zeitabhaengig", "N"), ("Mindestmarge", "N"), ("Klauseln", "T"),
        ("Stornobedingungen", "T"), ("Kombinationsregeln", "T"), ("Ausschlussregeln", "T"), ("Bild", "T"),
        ("Schnellwahl", "N"), ("Aktiv", "N"),
    ],
    "tblRaeume": [
        ("ID", "N"), ("Name", "T"), ("KapazitaetMax", "N"), ("AltUmsatzMoDo", "N"), ("AltUmsatzFrSa", "N"),
        ("AltUmsatzSo", "N"), ("GrundmieteStunde", "N"), ("Beschreibung", "T"), ("Aktiv", "N"),
    ],
    "tblEventTypen": [("Art", "T"), ("Vertragstyp", "T"), ("Serviceform", "T"), ("Gruppen", "T"), ("Hinweis", "T")],
    "tblKlauseln": [
        ("ID", "N"), ("KlauselKey", "T"), ("Version", "N"), ("Thema", "T"), ("Titel", "T"), ("Text", "T"),
        ("Bedingung", "T"), ("Ausschluss", "T"), ("Zielgruppe", "T"), ("Rechtsgrundlagen", "T"), ("Sort", "N"),
        ("Pruefstatus", "T"), ("Erlaeuterung", "T"), ("GueltigAb", "D"), ("Aktiv", "N"), ("GeaendertVon", "T"),
    ],
    "tblRecht": [
        ("ID", "T"), ("Gesetz", "T"), ("Paragraf", "T"), ("Absatz", "T"), ("Rechtsgebiet", "T"),
        ("Kurzinhalt", "T"), ("Anwendungsbereich", "T"), ("Quelle", "T"), ("Stand", "T"),
        ("LetztePruefung", "D"), ("Verifiziert", "T"), ("Rechtsprechung", "T"), ("GeprueftVon", "T"),
    ],
    "tblRechtsprechung": [
        ("ID", "N"), ("Gericht", "T"), ("Datum", "D"), ("Aktenzeichen", "T"), ("Fundstelle", "T"),
        ("Leitsatz", "T"), ("Quelle", "T"), ("Verifiziert", "T"), ("RechtIDs", "T"),
    ],
    "tblVertraege": [
        ("ID", "N"), ("VorgangID", "T"), ("Version", "N"), ("Art", "T"), ("Status", "T"), ("ErstelltAm", "D"),
        ("ErstelltVon", "T"), ("TextHash", "T"), ("PdfPfad", "T"), ("PdfHash", "T"), ("Gesperrt", "N"),
        ("FreigabeVon", "T"), ("FreigabeAm", "D"), ("FreigabeHinweis", "T"), ("Bestaetigt", "N"),
        ("SigKundeName", "T"), ("SigKundeAm", "T"), ("SigFirmaName", "T"), ("SigFirmaAm", "T"),
        ("Signaturart", "T"), ("AbgeschlossenAm", "T"), ("BasisVertragID", "N"), ("Kundentyp", "T"),
    ],
    "tblVertragsklauseln": [
        ("ID", "N"), ("VertragID", "N"), ("Nr", "N"), ("KlauselKey", "T"), ("KlauselVersion", "N"),
        ("Thema", "T"), ("Titel", "T"), ("Text", "T"), ("Individuell", "N"), ("Rechtsgrundlagen", "T"),
    ],
    "tblPruefung": [
        ("ID", "N"), ("VertragID", "N"), ("KlauselNr", "N"), ("Titel", "T"), ("Instanz", "T"), ("Stufe", "T"),
        ("Begruendung", "T"), ("Rechtsgrundlage", "T"), ("Angriffspunkte", "T"), ("Vorschlag", "T"),
        ("Alternative", "T"), ("Pruefdatum", "D"), ("Verifizierung", "T"),
    ],
    "tblJournal": [
        ("ID", "N"), ("VorgangID", "T"), ("Zeit", "T"), ("Typ", "T"), ("Betreff", "T"), ("Inhalt", "T"),
        ("Benutzer", "T"), ("Vertragsrelevant", "N"),
    ],
    "tblZahlungen": [
        ("ID", "N"), ("VorgangID", "T"), ("Art", "T"), ("Betrag", "N"), ("FaelligAm", "D"), ("ErhaltenAm", "D"),
        ("Status", "T"), ("Hinweis", "T"),
    ],
    "tblVersand": [
        ("ID", "N"), ("VorgangID", "T"), ("VertragID", "N"), ("An", "T"), ("Kopie", "T"), ("Betreff", "T"),
        ("Text", "T"), ("Anhang", "T"), ("Status", "T"), ("ErstelltAm", "T"), ("GesendetAm", "T"),
        ("Fehler", "T"), ("Versuche", "N"), ("Weg", "T"),
    ],
    "tblSignaturen": [
        ("ID", "N"), ("VertragID", "N"), ("Rolle", "T"), ("Name", "T"), ("Zeit", "T"), ("Breite", "N"),
        ("Hoehe", "N"), ("Benutzer", "T"),
    ],
    "tblSigStriche": [("ID", "N"), ("SignaturID", "N"), ("Nr", "N"), ("Punkte", "T")],
    "tblVorlagen": [("Schluessel", "T"), ("Betreff", "T"), ("Text", "T"), ("Beschreibung", "T")],
    "tblAudit": [
        ("ID", "N"), ("Zeit", "T"), ("Benutzer", "T"), ("Aktion", "T"), ("Objekt", "T"), ("ObjektID", "T"),
        ("Details", "T"), ("VorHash", "T"), ("Hash", "T"),
    ],
}
