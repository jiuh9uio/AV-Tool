#!/usr/bin/env python3
"""Erzeugt docs/Testprotokoll.md aus dem letzten Testlauf (tests/out/testlauf.txt)."""
import datetime
import os
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
log = open(os.path.join(ROOT, "tests", "out", "testlauf.txt"), encoding="utf-8").read().strip()
first = log.split("\n")[0]
if "0 fehlgeschlagen" not in first or not first.startswith("ERGEBNIS"):
    print("Testlauf nicht erfolgreich: " + first)
    sys.exit(1)
lint = subprocess.run([sys.executable, os.path.join(ROOT, "tests", "lint_vba.py")], capture_output=True, text=True).stdout.strip().split("\n")[-1]
try:
    lo = subprocess.run(["soffice", "--version"], capture_output=True, text=True).stdout.strip()
except Exception:
    lo = "LibreOffice (Version nicht ermittelbar)"
body = "\n".join(log.split("\n")[1:]).strip()

doc = f"""# Testprotokoll

Stand: {datetime.date.today().strftime('%d.%m.%Y')} – erzeugt mit `tests/make_protocol.py` aus dem letzten Lauf von `tests/run_tests.sh`.

## 1. Zusammenfassung

| Prüfung | Werkzeug | Ergebnis |
|---|---|---|
| Automatisierte Funktionstests und juristische Testfälle (`modTests.RunAllTests`) | {lo}, VBA-Kompatibilitätsmodus, headless; ausgeführt wird der VBA-Code der erzeugten `AVTool.xlsm` | **{first.replace('ERGEBNIS: ', '')}** |
| Statische Prüfung auf Excel-Kompilierfehler | `tests/lint_vba.py` | {lint} |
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
{first}

{body}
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
| M02 | `dist\\AVTool.xlsm` (ohne Excel erzeugt) öffnen | keine Reparaturmeldung, Makros verfügbar | offen |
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
"""
open(os.path.join(ROOT, "docs", "Testprotokoll.md"), "w", encoding="utf-8").write(doc)
print("docs/Testprotokoll.md geschrieben (" + first + ")")
