"""Stammdaten der Erstbefuellung (Beispielwerte - vor Produktivnutzung anpassen)."""
import hashlib

# ---------------------------------------------------------------- Konfiguration
CONFIG = [
    # Firma
    ("FIRMA_NAME", "", "Firma", "Vollstaendiger Firmenname inkl. Rechtsform"),
    ("FIRMA_ANSCHRIFT", "", "Firma", "Strasse, PLZ Ort"),
    ("FIRMA_VERTRETER", "", "Firma", "Vertretungsberechtigte Person(en)"),
    ("FIRMA_EMAIL", "", "Firma", "Geschaeftliche E-Mail-Adresse"),
    ("FIRMA_TELEFON", "", "Firma", "Telefon"),
    ("FIRMA_UST_ID", "", "Firma", "USt-IdNr. / Steuernummer"),
    ("FIRMA_REGISTER", "", "Firma", "Registergericht und -nummer"),
    ("FIRMA_BANK", "", "Firma", "Bankverbindung (IBAN, BIC, Institut)"),
    ("FIRMA_LOGO", "", "Firma", "Pfad zu einer Logo-Bilddatei fuer das Briefpapier (optional)"),
    ("GERICHTSSTAND_ORT", "", "Firma", "Ort des Gerichtsstands (nur B2B mit Kaufleuten)"),
    # Richtlinien
    ("POL_VERTRAGSPFLICHT_AB_PERSONEN", "20", "Richtlinie", "Schriftlicher Vertrag verpflichtend ab Personenzahl"),
    ("POL_MINDESTUMSATZ_EXKLUSIV", "2500", "Richtlinie", "Mindestumsatz netto bei exklusiver Raumnutzung"),
    ("POL_ANZAHLUNG_PFLICHT_AB_PERSONEN", "50", "Richtlinie", "Anzahlung verpflichtend ab Personenzahl"),
    ("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ", "3000", "Richtlinie", "Anzahlung verpflichtend ab Bruttoauftragswert"),
    ("POL_ANZAHLUNG_STANDARD_PROZENT", "30", "Richtlinie", "Standard-Anzahlung in Prozent"),
    ("POL_ANZAHLUNG_MAX_B2C", "50", "Richtlinie", "Obergrenze Anzahlung Verbraucher in Prozent (darueber Warnung)"),
    ("POL_SONDEROEFFNUNG_ZUSCHLAG_STUNDE", "150", "Richtlinie", "Zuschlag netto je Stunde ausserhalb der Oeffnungszeit"),
    ("POL_MIN_DB_PROZENT", "25", "Richtlinie", "Mindestdeckungsbeitrag in Prozent vom Nettoumsatz"),
    ("POL_KULANZ_MAX_PROZENT", "5", "Richtlinie", "Maximaler Rabatt/Kulanz ohne Genehmigung (Mitarbeiter)"),
    ("POL_RABATT_GENEHMIGUNG_AB", "5", "Richtlinie", "Rabatt in Prozent, ab dem die Geschaeftsfuehrung genehmigen muss"),
    ("POL_STORNO_B2C", "90:10;60:30;30:50;14:70;3:80;0:90", "Richtlinie", "Stornostaffel Verbraucher: Tage vor Veranstaltung:Prozent"),
    ("POL_STORNO_B2B", "120:10;60:40;30:60;14:80;0:90", "Richtlinie", "Stornostaffel Geschaeftskunden/oeffentliche Einrichtungen"),
    ("POL_STORNO_MAX_PROZENT_WARN", "90", "Richtlinie", "Stornopauschalen oberhalb dieses Werts werden als erhoehtes Risiko markiert"),
    ("POL_MELDEFRIST_TAGE", "7", "Richtlinie", "Meldung der verbindlichen Teilnehmerzahl (Tage vor Veranstaltung)"),
    ("POL_TOLERANZ_PROZENT", "5", "Richtlinie", "Kostenfreie Abweichung der Teilnehmerzahl nach unten in Prozent"),
    ("POL_ZAHLUNGSZIEL_B2C", "7", "Richtlinie", "Zahlungsziel Verbraucher in Tagen"),
    ("POL_ZAHLUNGSZIEL_B2B", "14", "Richtlinie", "Zahlungsziel Geschaeftskunden in Tagen"),
    ("POL_ZAHLUNGSZIEL_OEFF", "30", "Richtlinie", "Zahlungsziel oeffentliche Einrichtungen in Tagen"),
    ("POL_ANGEBOT_GUELTIG_TAGE", "14", "Richtlinie", "Bindefrist des Angebots in Tagen"),
    ("POL_KORKGELD", "15", "Richtlinie", "Korkgeld brutto je Flasche (0,75 l)"),
    ("POL_VERLAENGERUNG_BIS", "02:00", "Richtlinie", "Spaeteste Uhrzeit einer Veranstaltungsverlaengerung"),
    ("POL_RECHT_PRUEFINTERVALL_TAGE", "180", "Richtlinie", "Rechtsgrundlagen gelten nach so vielen Tagen ohne Pruefung als veraltet"),
    ("POL_AUFBEWAHRUNG_JAHRE", "10", "Richtlinie", "Aufbewahrungsfrist in Jahren vor Anonymisierung (mit Steuerberater abstimmen)"),
    ("POL_BACKUP_ANZAHL", "30", "Richtlinie", "Anzahl aufbewahrter lokaler Sicherungen"),
    # Kalkulation
    ("KALK_LOHN_SERVICE", "24", "Kalkulation", "Vollkosten je Servicestunde"),
    ("KALK_LOHN_KUECHE", "28", "Kalkulation", "Vollkosten je Kuechenstunde"),
    ("KALK_GAESTE_PRO_SERVICE_MENUE", "12", "Kalkulation", "Gaeste je Servicekraft (Menue)"),
    ("KALK_GAESTE_PRO_SERVICE_BUFFET", "25", "Kalkulation", "Gaeste je Servicekraft (Buffet)"),
    ("KALK_GAESTE_PRO_SERVICE_ALACARTE", "10", "Kalkulation", "Gaeste je Servicekraft (A-la-carte)"),
    ("KALK_GAESTE_PRO_SERVICE_TAGUNG", "30", "Kalkulation", "Gaeste je Servicekraft (Tagung)"),
    ("KALK_GAESTE_PRO_KOCH", "40", "Kalkulation", "Gaeste je Kuechenkraft"),
    ("KALK_VORBEREITUNG_STD", "2", "Kalkulation", "Vor- und Nachbereitungsstunden je eingesetzter Kraft"),
    ("KALK_REINIGUNG_PAUSCHAL", "80", "Kalkulation", "Reinigungskosten pauschal"),
    ("KALK_REINIGUNG_PRO_PERSON", "1,5", "Kalkulation", "Reinigungskosten je Person"),
    ("KALK_ENERGIE_STUNDE", "12", "Kalkulation", "Energie-/Betriebskosten je Belegungsstunde"),
    ("KALK_ALT_DB_QUOTE", "35", "Kalkulation", "Deckungsbeitragsquote des entgangenen Alternativumsatzes in Prozent"),
    ("KALK_SAISON", "1:0,7;2:0,7;3:0,85;4:0,95;5:1,2;6:1,2;7:1;8:1;9:1,15;10:1;11:1;12:1,4", "Kalkulation", "Saisonfaktor je Monat"),
    ("KALK_STORNO_RISIKO_B2C", "4", "Kalkulation", "Stornowahrscheinlichkeit Verbraucher in Prozent"),
    ("KALK_STORNO_RISIKO_B2B", "6", "Kalkulation", "Stornowahrscheinlichkeit Geschaeftskunden in Prozent"),
    ("KALK_OEFFNUNG_VON", "11:00", "Kalkulation", "Regulaere Oeffnungszeit von"),
    ("KALK_OEFFNUNG_BIS", "23:00", "Kalkulation", "Regulaere Oeffnungszeit bis"),
    ("KALK_SONDEROEFFNUNG_KOSTEN_STD", "60", "Kalkulation", "Zusatzkosten je Stunde ausserhalb der Oeffnungszeit"),
    ("KALK_UST_STANDARD", "19", "Kalkulation", "Regelsteuersatz in Prozent"),
    ("KALK_UST_SPEISEN", "7", "Kalkulation", "Steuersatz Speisen in Prozent - Rechtsstand mit Steuerberater pruefen"),
    # E-Mail / Pfade / Signatur
    ("MAIL_WEG", "OUTLOOK", "EMail", "Versandweg: OUTLOOK oder SMTP"),
    ("MAIL_ABSENDER", "", "EMail", "Absenderadresse (SMTP)"),
    ("MAIL_KOPIE_AN", "", "EMail", "Vertragskopie an diese Unternehmensadresse"),
    ("SMTP_HOST", "", "EMail", "SMTP-Server"),
    ("SMTP_PORT", "465", "EMail", "SMTP-Port (465 = SSL/TLS)"),
    ("SMTP_BENUTZER", "", "EMail", "SMTP-Benutzername (Passwort liegt in der Windows-Anmeldeinformationsverwaltung)"),
    ("PFAD_BASIS", "", "Pfade", "Basisordner der Dokumentenablage (leer = Ordner der Excel-Datei)"),
    ("PFAD_BACKUP_EXTERN", "", "Pfade", "Zusaetzlicher Sicherungsordner auf externem Datentraeger (optional)"),
    ("SIGNATUR_STUFE", "EES", "Signatur", "EES = einfache elektronische Signatur (Touchscreen). FES/QES nicht implementiert."),
    ("SYS_LETZTES_BACKUP", "", "System", "Zeitpunkt der letzten Datensicherung"),
    ("SYS_SCHEMA_VERSION", "1", "System", "Version des Datenmodells"),
]


def _pin(salt, pin):
    return hashlib.sha256((salt + pin).encode("utf-8")).hexdigest()


# Start-PIN 0000 - muss nach der Installation geaendert werden (Installationsanleitung).
USERS = [
    (1, "Administrator", "ADMIN", "a1f3", _pin("a1f3", "0000"), 1),
    (2, "Geschaeftsfuehrung", "GF", "b7c2", _pin("b7c2", "0000"), 1),
    (3, "Mitarbeiter", "MA", "c9d4", _pin("c9d4", "0000"), 1),
]

ROOMS = [
    (1, "Restaurant", 80, 900, 2200, 1400, 60, "Hauptrestaurant", 1),
    (2, "Saal", 150, 300, 1500, 600, 90, "Veranstaltungssaal mit Tanzflaeche", 1),
    (3, "Tagungsraum", 30, 150, 150, 0, 35, "Tagungsraum mit Tageslicht", 1),
    (4, "Wintergarten", 40, 350, 800, 600, 45, "Wintergarten / Nebenraum", 1),
]

# Gruppen steuern die dynamische Eingabemaske (sichtbare Feldgruppen).
EVENT_TYPES = [
    ("Veranstaltung", "Veranstaltungsvertrag", "Buffet", "AUFBAU;TECHNIK;DEKO;MUSIK;PERSONAL", ""),
    ("Bewirtung", "Bewirtungsvertrag", "Menue", "", "Reine Bewirtung ohne Raumanmietung"),
    ("Raumnutzung", "Raumnutzungsvertrag", "Ohne", "AUFBAU;TECHNIK", "Raumueberlassung ohne Bewirtungsschwerpunkt"),
    ("Tagung", "Tagungsvertrag", "Tagung", "AUFBAU;TECHNIK", "Tagungspauschalen, Technik"),
    ("Firmenveranstaltung", "Vertrag ueber eine Firmenveranstaltung", "Buffet", "AUFBAU;TECHNIK;DEKO;MUSIK;PERSONAL", ""),
    ("Hochzeit", "Vertrag ueber eine Hochzeitsfeier", "Menue", "AUFBAU;TECHNIK;DEKO;MUSIK;PERSONAL", "Lange Vorlaufzeit, Dekoration, Musik"),
    ("Geburtstagsfeier", "Vertrag ueber eine Geburtstagsfeier", "Buffet", "AUFBAU;DEKO;MUSIK", ""),
    ("Geschlossene Gesellschaft", "Vertrag ueber eine geschlossene Gesellschaft", "Menue", "AUFBAU;DEKO;MUSIK;PERSONAL", ""),
    ("Weihnachtsfeier", "Vertrag ueber eine Weihnachtsfeier", "Menue", "DEKO;MUSIK", "Hochsaison - Alternativumsatz beachten"),
    ("Geschaeftsessen", "Bewirtungsvertrag (Geschaeftsessen)", "Menue", "", ""),
    ("Schulung", "Schulungsvertrag (Raum und Verpflegung)", "Tagung", "AUFBAU;TECHNIK", ""),
    ("Seminar", "Seminarvertrag (Raum und Verpflegung)", "Tagung", "AUFBAU;TECHNIK", ""),
    ("Gruppenreservierung", "Vereinbarung ueber eine Gruppenreservierung", "A-la-carte", "", ""),
    ("Sondervereinbarung", "Individuelle Sondervereinbarung", "Ohne", "AUFBAU;TECHNIK;DEKO;MUSIK;PERSONAL", ""),
]
# Umlaute in den Anzeigewerten
_UML = {"Geschaeftsessen": "Geschäftsessen", "Menue": "Menü", "ueber": "über", "Raumueberlassung": "Raumüberlassung",
        "Vorlaufzeit": "Vorlaufzeit"}


def _u(s):
    for a, b in _UML.items():
        s = s.replace(a, b)
    return s


EVENT_TYPES = [tuple(_u(x) for x in row) for row in EVENT_TYPES]

# (ID, Kategorie, Bezeichnung, Beschreibung, EK, SK, NettoVK, USt, Einheit, Mindestmenge, Zeitabh., Mindestmarge %,
#  Klausel-Themen, Stornobedingungen, Kombination (benoetigt IDs), Ausschluss (IDs), Schnellwahl)
CATALOG = [
    (1, "Raummieten", "Raummiete Saal", "Nutzung des Veranstaltungssaals inkl. Standardbestuhlung", 0, 150, 600, 19, "Pauschal", 1, 0, 50, "Raummiete;Raumnutzung", "", "", "", 1),
    (2, "Raummieten", "Raummiete Tagungsraum", "Tagungsraum inkl. Standardbestuhlung, ganztags", 0, 60, 220, 19, "Pauschal", 1, 0, 50, "Raummiete;Raumnutzung", "", "", "", 1),
    (3, "Raummieten", "Raummiete Wintergarten", "Wintergarten für geschlossene Gesellschaften", 0, 80, 350, 19, "Pauschal", 1, 0, 50, "Raummiete;Raumnutzung", "", "", "", 0),
    (4, "Raummieten", "Raummiete je Stunde", "Zeitabhängige Raummiete je angefangene Stunde", 0, 25, 90, 19, "Stunde", 2, 1, 50, "Raummiete;Raumnutzung", "", "", "", 0),
    (5, "Exklusive Raumnutzung", "Exklusivnutzung Restaurant", "Schließung des Restaurants für die Öffentlichkeit", 0, 400, 1500, 19, "Pauschal", 1, 0, 50, "Exklusivnutzung;Mindestumsatz", "", "", "", 0),
    (6, "Exklusive Raumnutzung", "Exklusivnutzung gesamtes Haus", "Exklusive Nutzung aller Veranstaltungsflächen", 0, 800, 2800, 19, "Pauschal", 1, 0, 50, "Exklusivnutzung;Mindestumsatz", "", "", "5", 0),
    (7, "Mindestumsätze", "Mindestumsatz Standard", "Vereinbarter Mindestumsatz Speisen und Getränke", 0, 0, 2500, 19, "Pauschal", 1, 0, 0, "Mindestumsatz", "", "", "8", 1),
    (8, "Mindestumsätze", "Mindestumsatz Hochsaison", "Vereinbarter Mindestumsatz (Mai, Juni, September, Dezember)", 0, 0, 4000, 19, "Pauschal", 1, 0, 0, "Mindestumsatz", "", "", "7", 0),
    (9, "Tagungspauschalen", "Tagungspauschale halbtags", "Raum, Tagungsgetränke, eine Kaffeepause, Standardtechnik", 6, 11, 32, 19, "Person", 8, 0, 40, "Verbindliche Teilnehmerzahl", "", "", "10", 1),
    (10, "Tagungspauschalen", "Tagungspauschale ganztags", "Raum, Tagungsgetränke, zwei Kaffeepausen, Mittagessen, Standardtechnik", 14, 24, 59, 19, "Person", 8, 0, 40, "Verbindliche Teilnehmerzahl", "", "", "9", 1),
    (11, "Veranstaltungspauschalen", "Feierpauschale Klassik", "Sektempfang, Buffet, Getränkepauschale 5 Stunden", 22, 38, 82, 19, "Person", 20, 0, 40, "Verbindliche Teilnehmerzahl;Mindestpersonenzahl", "", "", "12", 1),
    (12, "Veranstaltungspauschalen", "Feierpauschale Premium", "Sektempfang, 4-Gang-Menü, Getränkepauschale 7 Stunden, Mitternachtsimbiss", 34, 56, 118, 19, "Person", 20, 0, 40, "Verbindliche Teilnehmerzahl;Mindestpersonenzahl", "", "", "11", 0),
    (13, "Speisen", "3-Gang-Menü", "Vorspeise, Hauptgang, Dessert nach Absprache", 11, 17, 39, 7, "Person", 10, 0, 55, "Verbindliche Teilnehmerzahl", "", "", "", 1),
    (14, "Speisen", "4-Gang-Menü", "Vorspeise, Zwischengang, Hauptgang, Dessert", 15, 23, 52, 7, "Person", 10, 0, 55, "Verbindliche Teilnehmerzahl", "", "", "", 0),
    (15, "Speisen", "Buffet Regional", "Kalt-warmes Buffet mit regionalen Spezialitäten", 10, 15, 34, 7, "Person", 20, 0, 55, "Verbindliche Teilnehmerzahl", "", "", "", 1),
    (16, "Speisen", "Buffet Gala", "Gehobenes kalt-warmes Buffet inkl. Dessertauswahl", 15, 22, 48, 7, "Person", 25, 0, 55, "Verbindliche Teilnehmerzahl", "", "", "", 0),
    (17, "Speisen", "Kaffeetafel", "Kaffee, Tee, zwei Stück Kuchen pro Person", 3, 5, 12.5, 7, "Person", 10, 0, 55, "Verbindliche Teilnehmerzahl", "", "", "", 0),
    (18, "Speisen", "Mitternachtsimbiss", "Herzhafter Imbiss am späten Abend", 3, 4.5, 9.5, 7, "Person", 20, 0, 50, "", "", "", "", 0),
    (19, "Getränkepauschalen", "Getränkepauschale 5 Stunden", "Alkoholfreie Getränke, Bier, Hauswein, Kaffee", 8, 9, 29, 19, "Person", 20, 1, 60, "Verbindliche Teilnehmerzahl;Veranstaltungsverlängerung", "", "", "20", 1),
    (20, "Getränkepauschalen", "Getränkepauschale 7 Stunden", "Alkoholfreie Getränke, Bier, Hauswein, Sekt, Kaffee", 11, 12.5, 38, 19, "Person", 20, 1, 60, "Verbindliche Teilnehmerzahl;Veranstaltungsverlängerung", "", "", "19", 0),
    (21, "Getränkepauschalen", "Sektempfang", "Ein Glas Sekt oder Orangensaft zur Begrüßung", 1.5, 2, 5.5, 19, "Person", 10, 0, 60, "", "", "", "", 1),
    (22, "Servicepersonal", "Zusätzliche Servicekraft", "Zusätzliche Servicekraft auf Wunsch des Auftraggebers", 0, 24, 38, 19, "Stunde", 4, 1, 30, "Zusätzlicher Personalbedarf", "", "", "", 0),
    (23, "Küchenpersonal", "Koch am Buffet / Live-Cooking", "Koch für Front-Cooking-Station", 0, 28, 45, 19, "Stunde", 3, 1, 30, "Zusätzlicher Personalbedarf", "", "13|14|15|16", "", 0),
    (24, "Technik", "Beamer und Leinwand", "Projektor mit Leinwand und Anschlusskabeln", 0, 8, 45, 19, "Pauschal", 1, 0, 60, "Beschädigungen", "", "", "", 1),
    (25, "Technik", "Beschallungsanlage mit Funkmikrofon", "Tonanlage für Reden und Hintergrundmusik", 0, 12, 75, 19, "Pauschal", 1, 0, 60, "Beschädigungen", "", "", "", 0),
    (26, "Technik", "Moderationskoffer und Flipchart", "Moderationsmaterial für Tagungen", 2, 4, 18, 19, "Pauschal", 1, 0, 60, "", "", "", "", 0),
    (27, "Reinigung", "Sonderreinigung", "Zusätzliche Reinigung bei erhöhter Verschmutzung (z. B. Konfetti)", 0, 60, 120, 19, "Pauschal", 1, 0, 30, "Beschädigungen", "", "", "", 0),
    (28, "Dekoration", "Tischdekoration Standard", "Tischwäsche, Kerzen, saisonaler Blumenschmuck je Tisch", 6, 8, 16, 19, "Stück", 1, 0, 40, "", "", "", "", 1),
    (29, "Dekoration", "Stuhlhussen", "Stuhlhusse inkl. Schleife", 2.2, 3, 6.5, 19, "Stück", 10, 0, 40, "", "", "", "", 0),
    (30, "Aufbau und Abbau", "Sonderaufbau Bestuhlung", "Individuelle Bestuhlung/Umbau nach Plan", 0, 60, 110, 19, "Pauschal", 1, 0, 30, "Raumnutzung", "", "", "", 0),
    (31, "Aufbau und Abbau", "Bühnenelemente", "Auf- und Abbau von Bühnenpodesten", 0, 70, 160, 19, "Pauschal", 1, 0, 30, "Raumnutzung", "", "", "", 0),
    (32, "Verlängerungsstunden", "Verlängerungsstunde", "Je angefangene Stunde über das vereinbarte Ende hinaus (Raum und Personal)", 0, 95, 180, 19, "Stunde", 1, 1, 30, "Veranstaltungsverlängerung", "", "", "", 1),
    (33, "Sonderöffnungszeiten", "Zuschlag Sonderöffnung", "Betrieb außerhalb der regulären Öffnungszeiten je Stunde", 0, 60, 150, 19, "Stunde", 1, 1, 40, "Sonderöffnungszeiten", "", "", "", 0),
    (34, "Fremdleistungen", "DJ (Vermittlung)", "Vermittelter DJ inkl. Anlage; Leistung eines Fremddienstleisters", 450, 450, 540, 19, "Pauschal", 1, 0, 10, "Fremddienstleister", "", "", "", 0),
    (35, "Fremdleistungen", "Floristik nach Angebot", "Blumenschmuck durch Partnerfloristen", 200, 200, 240, 19, "Pauschal", 1, 0, 10, "Fremddienstleister", "", "", "", 0),
    (36, "Individuelle Zusatzleistungen", "Menükarten-Druck", "Individuell gestaltete Menükarten", 0.6, 0.9, 2.5, 19, "Stück", 10, 0, 40, "", "", "", "", 0),
    (37, "Individuelle Zusatzleistungen", "Korkgeld (mitgebrachter Wein)", "Je mitgebrachter Flasche 0,75 l, nur nach Zustimmung", 0, 2, 12.61, 19, "Flasche", 1, 0, 50, "Mitgebrachte Speisen und Getränke", "", "", "", 0),
]

MAIL_TEMPLATES = [
    ("VERTRAG_UNTERZEICHNET", "Ihr Vertrag {{VORGANGSNR}} – {{VERANSTALTUNGSART}} am {{DATUM}}",
     "{{ANREDE}},\n\nvielen Dank für Ihr Vertrauen. Anbei erhalten Sie den unterzeichneten Vertrag "
     "(Vorgangsnummer {{VORGANGSNR}}, Version {{VERSION}}) als PDF-Dokument.\n\n"
     "Prüfwert des Dokuments (SHA-256):\n{{PDF_HASH}}\n\n"
     "{{ANZAHLUNG_TEXT}}"
     "Für Rückfragen stehen wir Ihnen gern zur Verfügung.\n\nMit freundlichen Grüßen\n{{FIRMA_NAME}}",
     "Versand des unterzeichneten Vertrags"),
    ("VERTRAG_ENTWURF", "Vertragsentwurf {{VORGANGSNR}} – {{VERANSTALTUNGSART}} am {{DATUM}}",
     "{{ANREDE}},\n\nanbei erhalten Sie unseren Vertragsentwurf (Vorgangsnummer {{VORGANGSNR}}, Version {{VERSION}}). "
     "Wir halten uns an dieses Angebot bis zum {{ANGEBOT_GUELTIG_BIS}} gebunden.\n\n"
     "Mit freundlichen Grüßen\n{{FIRMA_NAME}}",
     "Versand eines Vertragsentwurfs / Angebots"),
    ("ERINNERUNG_UNTERSCHRIFT", "Erinnerung: Vertrag {{VORGANGSNR}} noch nicht bestätigt",
     "{{ANREDE}},\n\nunser Angebot zur Veranstaltung am {{DATUM}} ist bis zum {{ANGEBOT_GUELTIG_BIS}} gültig. "
     "Bitte bestätigen Sie den Vertrag bis zu diesem Termin.\n\nMit freundlichen Grüßen\n{{FIRMA_NAME}}",
     "Erinnerung an ausstehende Vertragsannahme"),
    ("ANZAHLUNG_ANFORDERUNG", "Anzahlungsanforderung zu Vertrag {{VORGANGSNR}}",
     "{{ANREDE}},\n\ngemäß Vertrag bitten wir um Überweisung der Anzahlung in Höhe von {{ANZAHLUNG_BETRAG}} "
     "bis zum {{ANZAHLUNG_FAELLIG}} unter Angabe der Vorgangsnummer {{VORGANGSNR}}.\n\n"
     "Bankverbindung: {{FIRMA_BANK}}\n\nMit freundlichen Grüßen\n{{FIRMA_NAME}}",
     "Anforderung der vereinbarten Anzahlung"),
]
