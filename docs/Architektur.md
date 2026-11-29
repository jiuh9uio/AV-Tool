# Architektur, Datenhaltung und Sicherheitskonzept

## Überblick

Eigenständiges Windows-Desktopprogramm (`AVTool.exe`). Kein Excel, kein Browser, kein Server, keine externe
Datenbank, keine laufenden Kosten. Alle Kernfunktionen arbeiten offline; nur der E-Mail-Versand braucht Internet.

| Schicht | Technik |
|---|---|
| Oberfläche | Qt-Widgets (PySide6): Touch-/Stiftbedienung, Kalender, Unterschriftsfeld, Drag-and-drop |
| Fachlogik | Python-Module (deterministische Regeln, keine KI) |
| Datenhaltung | SQLite – eine lokale Datei `AVTool-Daten\avtool.db` (relationale Datenbank, im Programm enthalten) |
| Dokumente | PDF-Erzeugung über Qt; Ablage im Ordner `AVTool-Daten\Vertragsmanagement\…` |
| Auslieferung | mit PyInstaller gebautes Programmverzeichnis; Python muss auf dem Tablet nicht installiert sein |

## Module (`app/avtool/`)

| Modul des Auftrags | Datei | Aufgabe |
|---|---|---|
| Agreement Engine | `agreement.py` | Kunden, Vorgänge, Vorgangsakte (Journal), Zahlungen, Stornierung, Kennzahlen, Löschkonzept |
| Catalog Engine | `catalog.py` | Leistungskatalog, Positionen, Kombinations-/Ausschlussregeln, Summen |
| Pricing Engine | `pricing.py`, `policy.py` | Wirtschaftlichkeitsrechnung, 7 Abrechnungsmodelle, Empfehlungen; Unternehmensrichtlinien |
| Contract Engine | `contract.py` | Klauselauswahl, Platzhalter, Versionen, Nachträge, Vergleich, Freigabe, Sperre |
| Legal Knowledge Base | `legalkb.py` | Rechtsdatenbank, Verifizierungsstatus, Veraltung, CSV-Import |
| Legal Validation Engine | `legalcheck.py` | Regelprüfung je Klausel und auf Vertragsebene, Ampelbewertung |
| Adversarial Review Engine | `adversarial.py` | Gegenprüfung und Verbesserungsvorschläge |
| Document Engine | `document.py`, `signature.py`, `mail.py`, `paths.py` | HTML/PDF, Unterschriften, SHA-256, E-Mail-Warteschlange, Ordnerstruktur |
| Audit Engine | `audit.py` | Änderungsprotokoll mit Hash-Verkettung |
| Querschnitt | `db.py`, `security.py`, `backup.py`, `util.py` | Datenzugriff, Rollen/PIN/Kundenmodus, Sicherung |
| Oberfläche | `ui/main_window.py`, `ui/vorgang.py`, `ui/stamm.py`, `ui/widgets.py`, `ui/style.py` | Fenster und Dialoge – rufen nur die Engines auf |

Die Oberfläche enthält keine Geschäftslogik; die Engines importieren keine Oberflächenbestandteile und sind
vollständig automatisiert getestet. Das Datenmodell steht in `avtool/data/schema.py` (21 Tabellen), die
Erstbefüllung in `data/seed.py`, `data/klauseln.json`, `data/recht.json`.

## Kernprozess

Absprache → Leistungsauswahl → Kalkulation → Vertragsentwurf (Live-Vorschau) → Regelprüfung und Gegenprüfung →
Freigabe → Bestätigung und Unterschriften → finale PDF mit SHA-256 und Sperre → E-Mail → Änderungen nur per
Nachtrag.

## Trennung von Regeln und Formulierungen

Preise, Kalkulation, Klauselauswahl, Prüf- und Freigaberegeln sind deterministischer Programmcode mit Parametern
aus der Konfiguration. Vertragstexte stammen ausschließlich aus der versionierten Klauselbibliothek; der Generator
ersetzt nur Platzhalter. Eine KI-Anbindung ist nicht enthalten und für keine Funktion nötig.

## Sicherheitskonzept

| Thema | Umsetzung | Grenzen / Empfehlung |
|---|---|---|
| Rollen | ADMIN, GF, MA; Berechtigungsprüfung in den Engines; Kundenmodus (Verlassen nur mit PIN) | PIN ist kein starkes Kennwort – Windows-Konto mit Kennwort/Hello verwenden |
| Unveränderlichkeit | Datenbank-Trigger verhindern jede Änderung unterzeichneter Vertragsversionen, ihrer Klauseln und Unterschriften; PDF schreibgeschützt; SHA-256 von Text und PDF | Wer die Datenbankdatei mit Fremdwerkzeugen bearbeitet, kann Trigger entfernen. Belastbar wird der Nachweis durch den Prüfwert in der E-Mail an den Kunden und externe Sicherungen |
| Änderungsprotokoll | nur anfügbar (Trigger), Hash-Verkettung, Prüffunktion | wie oben |
| Ruhende Daten | nicht durch das Programm verschlüsselt | **BitLocker** auf dem Tablet aktivieren |
| Zugangsdaten | SMTP-Passwort in der Windows-Anmeldeinformationsverwaltung (keyring), nie in der Datenbank | Outlook-Weg braucht kein gespeichertes Passwort |
| Datensicherung | tägliche automatische Kopie und nach jedem Vertragsabschluss; manuell; externer Datenträger | Dokumentenordner zusätzlich mitsichern (Ordner `AVTool-Daten` kopieren) |
| Löschkonzept | Anonymisierung von Kunden nach Ablauf der konfigurierten Frist (nur ADMIN, protokolliert) | Dokumente und alte Sicherungen organisatorisch löschen; Frist mit Steuerberater abstimmen |
