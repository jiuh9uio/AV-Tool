# Testprotokoll

Stand: 29.11.2026 – erzeugt mit `tests/make_protocol.py` aus dem letzten Lauf von `tests/run_tests.sh`.

## 1. Zusammenfassung

| Prüfung | Werkzeug | Ergebnis |
|---|---|---|
| Automatisierte Funktionstests und juristische Testfälle (`modTests.RunAllTests`) | LibreOffice 24.2.7.2 420(Build:2), VBA-Kompatibilitätsmodus, headless; ausgeführt wird der VBA-Code der erzeugten `AVTool.xlsm` | **156 bestanden, 0 fehlgeschlagen** |
| Statische Prüfung auf Excel-Kompilierfehler | `tests/lint_vba.py` | lint_vba: 28 Module, 0 Befunde |
| Kompilierbarkeit je Modul | `tests/lo_compile_check.py` (LibreOffice-Compiler) | alle Module kompilierbar |
| Lesbarkeit des VBA-Projekts der XLSM | `olevba` (oletools), LibreOffice-Import | alle Module korrekt gelesen |
| Layout des Vertragsdokuments | `modDocument.RenderContract` in LibreOffice, PDF-Export über LibreOffice | plausibel, siehe `docs/beispiele/` |

## 2. Nicht getestet (ausdrücklich)

Die folgenden Funktionen sind implementiert, konnten aber mangels Microsoft Excel/Windows **nicht** ausgeführt
werden. Sie gelten bis zur Abnahme nach Abschnitt 5 als **ungetestet**:

| Bereich | Betroffene Module |
|---|---|
| Öffnen der ohne Excel erzeugten XLSM in Excel; Kompilierung durch den Excel-Compiler | `build/ovba.py`, gesamtes Projekt |
| Ersteinrichtung (Anlegen von `frmHost` über das VBA-Projektobjektmodell), Autostart | `modInstall`, `ThisWorkbook` |
| Sämtliche Formulare: Anmeldung, Dashboard, Vorgang, Beratungskatalog, Kalkulation, Vertrag, Akte, Abschluss, Stammdaten, Einstellungen | `modUI`, `clsCtl`, `modScrMain`, `modScrVorgang`, `modScrStamm`, `modScrDialog` |
| Touch-/Stiftbedienung, Skalierung auf dem Dell Latitude 7212, Bildschirmtastatur | Oberfläche, `modWinApi.ShowKeyboard` |
| Unterschriftserfassung (Ereignisse, Live-Zeichnung per GDI) und Einbettung als Vektorform | `modScrDialog.Sign/SigMouse`, `modWinApi.Draw*`, `modSignature.DrawOnSheet` |
| PDF-Export über Excel, Briefpapier/Logo, Kopf- und Fußzeilen, SHA-256 der PDF-Datei, Schreibschutz | `modDocument.ExportPdf/FinalizeSigned` |
| E-Mail-Versand über Outlook und SMTP (CDO), Versandprotokolldatei | `modMail.SendOutlook/SendSmtp` |
| Windows-Anmeldeinformationsverwaltung | `modWinApi.CredWrite/CredRead` |
| Blattschutz, Ausblenden der Tabellen, automatische und externe Datensicherung, Zwischenspeicherung | `modDB.ProtectAll`, `modBackup` |
| CSV-Import der Rechtsdatenbank, Export der Vorgangsakte, Dateiliste je Vorgang | `modLegalKB.ImportCsv`, `modDocument.ExportAkte/ListFiles` |
| Windows-Build | `build/Build-AVTool.ps1` |

Nicht implementierte Funktionen sind in `docs/03_Machbarkeit_und_offene_Punkte.md` aufgeführt.

## 3. Ergebnis der automatisierten Tests

Die Tests legen Testdaten an und laufen deshalb auf einer Kopie der Datei. Die Abschnitte „Juristische
Testfälle" (J01–J37) prüfen die Regelprüfung gezielt mit eingeschleusten fehlerhaften Klauseln.

```
ERGEBNIS: 156 bestanden, 0 fehlgeschlagen

## Hilfsfunktionen und Kryptografie
PASS  Währungsformat
PASS  Rundung an Tausendergrenze
PASS  Format kleiner Betrag
PASS  Zahlenparser deutsch
PASS  Zahlenparser Punkt
PASS  Datum parsen/formatieren
PASS  Ungültiges Datum wird abgelehnt
PASS  Dauer über Mitternacht
PASS  Prozent-Extraktion
PASS  Aufrunden
PASS  SHA-256 Testvektor abc
PASS  SHA-256 leere Eingabe
PASS  SHA-256 Testvektor 56 Byte
PASS  SHA-256 UTF-8 (Umlaute, Euro)

## Anmeldung, Rollen, Audit
PASS  Anmeldung mit Start-PIN
PASS  Falsche PIN wird abgelehnt
PASS  Start-PIN wird erkannt
PASS  Mitarbeiter darf Richtlinien nicht ändern
PASS  Mitarbeiter darf rote Verträge nicht freigeben
PASS  Kundenmodus blendet interne Daten aus
PASS  Interner Modus zeigt Kalkulation
PASS  Audit-Kette unversehrt
PASS  Manipulation im Audit-Log wird erkannt
PASS  Audit-Kette nach Wiederherstellung unversehrt

## Kernprozess B2C: Absprache - Leistungen - Kalkulation - Vertrag - Prüfung - Abschluss
PASS  Kunde angelegt
PASS  Vorgangsnummer vergeben (V-2026-0001)
PASS  Vertragstyp aus Veranstaltungsart
PASS  PLZ mit führender Null bleibt Text
PASS  Nettosumme
PASS  Umsatzsteuer nach Steuersätzen
PASS  Bruttosumme
PASS  Ausschlussregel verhindert zweite Getränkepauschale
PASS  Kombinationsregel erfüllt (Koch + Speisen)
PASS  Mindestumsatz wird Vertragsbedingung, keine Position
PASS  Drei Positionen
PASS  Live-Vorschau enthält Parteien
PASS  Keine offenen Platzhalter in der Vorschau
PASS  Keine fehlenden Pflichtangaben
PASS  Keine internen Kalkulationsdaten im Vertrag
PASS  B2C: Gesamtpreis brutto ausgewiesen
PASS  B2C: keine Gerichtsstandsvereinbarung
PASS  B2C: Vertretungszusatz entfällt
PASS  Vertragsentwurf Version 1 gespeichert
PASS  Unveränderter Stand erzeugt keine neue Version
PASS  Text-Prüfwert gespeichert
PASS  Freigabe ohne Prüfung nicht möglich
PASS  Standardvertrag B2C ohne rote Feststellung
PASS  Unverifizierte Rechtsgrundlagen ergeben GRAU statt GRÜN
PASS  Gegenprüfung liefert Angriffspunkte (2)
PASS  Gegenprüfung nennt Beweisrisiko der Touch-Unterschrift
PASS  Abschluss ohne Freigabe nicht möglich
PASS  Freigabe gesetzt
PASS  Abschluss ohne Bestätigung/Unterschriften nicht möglich
PASS  Unterzeichnete Version ist gesperrt
PASS  Vorgangsstatus Unterzeichnet
PASS  Gesperrte Version: erneute Prüfung/Änderung abgelehnt
PASS  Gesperrte Version: Bestätigung nicht änderbar
PASS  Gesperrte Version: Unterschrift nicht ersetzbar
PASS  Integritätsprüfung Text bestanden
PASS  Nachträgliche Textänderung wird über Prüfwert erkannt
PASS  Anzahlungsanforderung erzeugt
PASS  Anzahlungsbetrag 30 % vom Brutto

## Kalkulationsengine und Richtlinien
PASS  Umsatz
PASS  Wareneinsatz
PASS  Deckungsbeitrag I
PASS  Servicekräfte (30 Gäste, Buffet 25/Kraft)
PASS  Personalkosten
PASS  Reinigung
PASS  Entgangener Alternativumsatz berücksichtigt
PASS  Kleine Feier im Saal wird als unrentabel erkannt
PASS  Fehlbetrag zum Ziel-DB berechnet
PASS  Sieben Abrechnungsmodelle
PASS  Modell 1 schlägt Raummiete vor (600)
PASS  Modell 1 erreicht Ziel-Deckungsbeitrag
PASS  Wirtschaftliche Begründung vorhanden
PASS  Richtlinie Mindest-DB meldet Verstoß
PASS  Nach Übernahme von Modell 1 rentabel
PASS  Richtlinienverstoß behoben
PASS  Sonderöffnungsstunden (Öffnung bis 23 Uhr)
PASS  Richtlinie: Zuschlag Sonderöffnung fehlt
PASS  Richtlinie: Mindestumsatz bei Exklusivnutzung
PASS  Richtlinie: Rabatt genehmigungspflichtig
PASS  Rabatt in Summen berücksichtigt
PASS  Rabattgenehmigung dokumentiert
PASS  Empfehlung Verlängerungsgebühr
PASS  Empfehlung Anzahlung
PASS  Kalkulationsbericht
PASS  Stornostaffel > 90 Tage
PASS  Stornostaffel 45 Tage
PASS  Stornostaffel 1 Tag
PASS  Staffeltext lückenlos

## Juristische Testfälle
PASS  J01 B2B: Nettopreise zzgl. USt
PASS  J02 B2B Kaufmann: Gerichtsstandsklausel enthalten
PASS  J03 B2B: keine Verbraucherklausel
PASS  J04 B2B-Standardvertrag ohne rote Feststellung
PASS  J05 B2B Nichtkaufmann: keine Gerichtsstandsvereinbarung
PASS  J06 Schadenspauschale ohne Gegenbeweis (B2C) = ROT
PASS  J07 Stornopauschale 100 % (B2C) = ROT
PASS  J08 Stornopauschale über Schwellenwert = ORANGE
PASS  J09 Vertragsstrafe gegenüber Verbraucher = ROT
PASS  J10 Pauschaler Haftungsausschluss = ROT
PASS  J11 Gerichtsstandsklausel gegenüber Verbraucher = ROT
PASS  J12 Überhöhter Verzugszins (B2C) = ROT
PASS  J13 Doppelte Schriftformklausel = ORANGE
PASS  J14 Strengere Form als Textform (B2C) = ROT
PASS  J15 Aufrechnungsverbot ohne Ausnahmen = ROT
PASS  J16 Preiserhöhung binnen vier Monaten (B2C) = ROT
PASS  J17 Überraschende Entgeltklausel = ORANGE
PASS  J18 Fiktion/Beweislast (B2C) = ORANGE
PASS  J19 Grundloses Lösungsrecht des Verwenders = ORANGE
PASS  J20 Offener Platzhalter = ROT
PASS  J21 Freigabe bei roten Feststellungen ohne Begründung abgelehnt
PASS  J22 Geschäftsführung darf rote Verträge nicht freigeben (nur Administrator mit Begründung)
PASS  J23 Individualvereinbarung ohne dokumentierte Aushandlung = ORANGE
PASS  J24 Individualvereinbarung mit Dokumentation = GELB (Beweislast bleibt)
PASS  J25 Widerspruch Mindestpersonen > Personen = ROT
PASS  J26 Außergeschäftsraumvertrag: Hinweis Widerrufsrecht
PASS  J27 Widerrufs-Hinweisklausel automatisch aufgenommen
PASS  J28 Erstbefüllung ist nicht verifiziert
PASS  J29 Verifizierung ohne Angabe des Rechtsstands abgelehnt
PASS  J30 Manuelle Prüfung wird dokumentiert
PASS  J31 Veraltete Prüfung wird erkannt
PASS  J32 Unbekannte Rechtsgrundlage wird gemeldet
PASS  J33 Keine Rechtsprechung vorbefüllt (keine erfundenen Aktenzeichen)
PASS  J34 Gegenprüfung erkennt nicht geregelten Fremddienstleister aus Gesprächsnotiz
PASS  J35 Gegenprüfung erkennt unbestätigte telefonische Absprache
PASS  J36 Zweite Instanz liefert Verbesserungsvorschläge
PASS  J37 Prüfbericht enthält Haftungshinweis (keine Rechtssicherheit behauptet)

## Versionierung und Nachtrag
PASS  Ohne Änderung kein Nachtrag möglich
PASS  Änderung vertragsrelevanter Felder wird erkannt
PASS  Betroffene Vertragsbestandteile werden benannt
PASS  Neue Version angelegt
PASS  Neue Version nach Unterzeichnung ist ein Nachtrag
PASS  Versionsnummer 2
PASS  Unterzeichnete Version bleibt unverändert
PASS  Nachtragstext nennt nur die Änderungen
PASS  Geänderte Regelungen werden neu gefasst
PASS  Versionsvergleich zeigt Unterschiede
PASS  Sperrstatus je Version

## Katalog, Versandwarteschlange, Stornierung, Dashboard, Löschkonzept
PASS  Katalog frei erweiterbar; Mindestmarge wird geprüft
PASS  Bruttopreis automatisch berechnet
PASS  Katalogsuche
PASS  Schnellwahl
PASS  E-Mail landet in lokaler Warteschlange
PASS  E-Mail-Vorlage mit automatischer Anrede
PASS  Stornierung ohne Vertrag: Hinweis auf fehlende Absicherung
PASS  Status Storniert
PASS  Dashboard-Kennzahl Offene Absprachen
PASS  Dashboard-Kennzahl Unrentabel
PASS  Dashboard meldet unverifizierte Rechtsgrundlagen
PASS  Erwarteter Veranstaltungsumsatz
PASS  Löschkonzept: keine abgelaufenen Datensätze
PASS  Löschkonzept: abgelaufener Kunde wird anonymisiert
PASS  Personenbezogene Daten entfernt
PASS  Audit-Kette am Ende unversehrt
PASS  Ordnerstruktur je Vorgang
```

## 4. Juristische Testfälle – Erläuterung

| Nr. | Gegenstand | Erwartung |
|---|---|---|
| J01–J05 | B2B/B2C-Differenzierung: Preisangabe, Gerichtsstand nur bei Kaufleuten, keine Verbraucherklauseln im B2B-Vertrag | korrekte Klauselauswahl |
| J06–J08 | Pauschalierter Schadensersatz: fehlender Gegenbeweis, 100-%-Pauschale, Überschreitung des internen Schwellenwerts | ROT / ROT / ORANGE |
| J09 | Vertragsstrafe gegenüber Verbrauchern | ROT |
| J10 | Haftungsausschluss ohne zwingende Ausnahmen | ROT |
| J11 | Gerichtsstandsklausel gegenüber Verbrauchern | ROT |
| J12 | Verzugszins über dem gesetzlichen Satz (Verbraucher) | ROT |
| J13–J14 | Doppelte Schriftformklausel; strengere Form als Textform (Verbraucher) | ORANGE / ROT |
| J15 | Aufrechnungsverbot ohne Ausnahmen | ROT |
| J16 | Preiserhöhungsklausel bei kurzfristiger Leistung (Verbraucher) | ROT |
| J17 | Entgeltregelung an unerwarteter Stelle (überraschende Klausel) | ORANGE |
| J18 | Erklärungsfiktion/Beweislastregel (Verbraucher) | ORANGE |
| J19 | Grundloses Lösungsrecht des Verwenders | ORANGE |
| J20 | Offener Platzhalter/fehlende Pflichtangabe | ROT |
| J21–J22 | Freigabesperre bei roten Feststellungen; Rollenprüfung | Freigabe abgelehnt |
| J23–J24 | Individualvereinbarung ohne bzw. mit dokumentierter Aushandlung | ORANGE / GELB |
| J25 | Widerspruch Mindestpersonenzahl > Personenzahl | ROT |
| J26–J27 | Vertragsschluss außerhalb von Geschäftsräumen: Warnung und Hinweisklausel | Warnung, Klausel enthalten |
| J28–J33 | Rechtsdatenbank: Erstbefüllung unverifiziert, Dokumentationspflicht, Veraltung, fehlende Norm, keine vorbefüllte Rechtsprechung | wie beschrieben |
| J34–J36 | Gegenprüfung: nicht geregelter Fremddienstleister aus Gesprächsnotiz, unbestätigte telefonische Absprache, Verbesserungsvorschläge | erkannt |
| J37 | Prüfbericht enthält den Hinweis, dass keine anwaltliche Einzelfallprüfung vorliegt | enthalten |

Die Testfälle belegen, dass die Regeln wie programmiert auslösen. Sie belegen **nicht** die rechtliche
Richtigkeit der Regeln oder der Klauseltexte; diese ist anwaltlich zu prüfen.

## 5. Manuelle Abnahmetests unter Excel/Windows (noch durchzuführen)

| Nr. | Prüfschritt | Erwartetes Ergebnis | Ergebnis |
|---|---|---|---|
| M01 | `Build-AVTool.ps1 -EnableVbomAccess -RunTests` | „Kompilierung erfolgreich", 156 bestanden | offen |
| M02 | `dist\AVTool.xlsm` (ohne Excel erzeugt) öffnen | keine Reparaturmeldung, Makros verfügbar | offen |
| M03 | Ersteinrichtung nach Installationsanleitung Variante B | `frmHost` wird angelegt, Anwendung startet | offen |
| M04 | Anmeldung über Ziffernblock, falsche PIN | Anmeldung bzw. Ablehnung | offen |
| M05 | Dashboard: Kennzahlen antippen, Vorgang öffnen | Liste und Vorgang erscheinen | offen |
| M06 | Neue Absprache, alle drei Seiten ausfüllen, Veranstaltungsart und Kundentyp wechseln | Maske passt sich an, Daten bleiben erhalten | offen |
| M07 | Beratungskatalog: Kategorien, Suche, Hinzufügen, Mengen, Entfernen | Summen aktualisieren sich sofort | offen |
| M08 | Kundenmodus ein/aus | interne Bereiche ausgeblendet; Verlassen nur mit PIN | offen |
| M09 | Kalkulation: Modell übernehmen | Raummiete/Mindestumsatz im Vorgang | offen |
| M10 | Vertrag: Version speichern, prüfen, Gegenprüfung, freigeben, vergleichen | Ampelliste, Berichte, Statuswechsel | offen |
| M11 | PDF-Entwurf | PDF mit Briefkopf, Paragrafen, Anlage 1, Seitenzahlen | offen |
| M12 | Unterschrift mit Finger und mit Stift, Löschen/Wiederholen | Strich sichtbar, gespeichert | offen |
| M13 | Vertrag abschließen | finale PDF mit beiden Unterschriften und Signaturprotokoll, `.sha256.txt`, Version gesperrt | offen |
| M14 | Integrität prüfen; PDF extern verändern und erneut prüfen | „unverändert" bzw. Warnung | offen |
| M15 | E-Mail über Outlook; ohne Netz; „Versandwarteschlange" | Versand bzw. Verbleib in Warteschlange, Protokoll | offen |
| M16 | SMTP mit gespeichertem Passwort | Versand; Passwort nicht in der Datei | offen |
| M17 | Änderung nach Abschluss → Nachtrag | Nachtrag enthält nur Änderungen, Hauptvertrag unverändert | offen |
| M18 | Datensicherung lokal und extern, automatische Sicherung beim Start | Dateien vorhanden | offen |
| M19 | Bedienung ohne Maus/Tastatur auf dem Latitude 7212 (Querformat, 125–150 %) | alle Schaltflächen erreichbar, nichts abgeschnitten | offen |
| M20 | Stammdaten: Katalogleistung anlegen, Klausel ändern (neue Version), Rechtsgrundlage als geprüft dokumentieren | gespeichert, protokolliert | offen |
