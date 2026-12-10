# Architektur, Datenhaltung und Sicherheitskonzept

## Überblick

Eigenständiges Windows-Desktopprogramm (`AVTool.exe`). Kein Excel, kein Browser, kein Server, keine externe
Datenbank, keine laufenden Kosten. Alle Kernfunktionen arbeiten offline; nur der E-Mail-Versand braucht Internet.

| Schicht | Technik |
|---|---|
| Oberfläche | HTML/CSS/JavaScript ohne Framework (`src/AVTool.Ui/wwwroot`, als Ressourcen eingebettet), angezeigt im Programmfenster über WebView2 (Chromium-Engine von Windows). Die Darstellungslogik liegt in C# (`UiApi`); die Oberfläche spricht nur über Nachrichten innerhalb des Prozesses mit dem Kern – kein Webserver, kein localhost. Touch-Auswahlfelder, Unterschrift auf einer Zeichenfläche. |
| Fachlogik | C#-Klassenbibliothek `AVTool.Core` (deterministische Regeln, keine KI) |
| Datenhaltung | SQLite – eine lokale Datei `AVTool-Daten\avtool.db` (relationale Datenbank, im Programm enthalten) |
| Dokumente | PDF-Erzeugung mit PDFsharp/MigraDoc 6.2.4 (MIT-Lizenz, eingebettete Schrift DejaVu Sans); Ablage in `AVTool-Daten\Vertragsmanagement\…` |
| Auslieferung | eine eigenständige `AVTool.exe` (self-contained, .NET muss nicht installiert sein) |
| E-Mail | MailKit (SMTP mit SSL/STARTTLS) oder lokal installiertes Outlook |

## Module (`src/AVTool.Core/`, Oberfläche in `src/AVTool.App/`)

| Modul des Auftrags | Datei | Aufgabe |
|---|---|---|
| Agreement Engine | `Agreement.cs` | Kunden, Vorgänge, Vorgangsakte (Journal), Zahlungen, Stornierung, Kennzahlen, Löschkonzept |
| Catalog Engine | `Catalog.cs` | Leistungskatalog, Positionen, Kombinations-/Ausschlussregeln, Summen |
| Pricing Engine | `Pricing.cs`, `Policy.cs`, `Rules.cs` (Beratungsregeln) | Wirtschaftlichkeitsrechnung, 7 Abrechnungsmodelle, Empfehlungen; Unternehmensrichtlinien |
| Contract Engine | `Contract.cs` | Klauselauswahl, Platzhalter, Versionen, Nachträge, Vergleich, Freigabe, Sperre |
| Legal Knowledge Base | `LegalKb.cs` | Rechtsdatenbank, Verifizierungsstatus, Veraltung, CSV-Import |
| Legal Validation Engine | `LegalCheck.cs` | Regelprüfung je Klausel und auf Vertragsebene, Ampelbewertung |
| Adversarial Review Engine | `Adversarial.cs` | Gegenprüfung und Verbesserungsvorschläge |
| Document Engine | `DocumentPdf.cs`, `SignatureStore.cs`, `Mail.cs`, `Paths.cs` | HTML/PDF, Unterschriften, SHA-256, E-Mail-Warteschlange, Ordnerstruktur |
| Audit Engine | `Audit.cs` | Änderungsprotokoll mit Hash-Verkettung |
| Querschnitt | `Db.cs`, `Security.cs`, `Backup.cs`, `Util.cs` | Datenzugriff, Rollen/PIN/Kundenmodus, Sicherung |
| Oberfläche | `Theme.xaml`, `MainWindow`, `Views/*`, `Dialogs/*` | Fenster und Dialoge – rufen nur die Engines auf |

Die Oberfläche enthält keine Geschäftslogik; die Engines importieren keine Oberflächenbestandteile und sind
vollständig automatisiert getestet. Das Datenmodell steht in `Schema.cs`, die Erstbefüllung in `Seed.cs`, `Data/klauseln.json`, `Data/recht.json`.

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
| Zugangsdaten | SMTP-Passwort in der Windows-Anmeldeinformationsverwaltung (Credential Manager), nie in der Datenbank | Outlook-Weg braucht kein gespeichertes Passwort |
| Datensicherung | tägliche automatische Kopie und nach jedem Vertragsabschluss; manuell; externer Datenträger | Dokumentenordner zusätzlich mitsichern (Ordner `AVTool-Daten` kopieren) |
| Löschkonzept | Anonymisierung von Kunden nach Ablauf der konfigurierten Frist (nur ADMIN, protokolliert) | Dokumente und alte Sicherungen organisatorisch löschen; Frist mit Steuerberater abstimmen |

## Zugriff im Netzwerk (ab 3.2.0, zuschaltbar)

`src/AVTool.Lan`: eingebauter Webserver (Kestrel), standardmäßig aus. Er liefert dieselben eingebetteten
Oberflächendateien und leitet `POST /api` an `UiApi.Call` weiter. Zugang nur mit einem 128-Bit-Zugangscode
(QR-Code → Cookie, HttpOnly, SameSite=Strict); fremde Ursprünge werden bei `/api` abgewiesen. Unverschlüsselt (http).
`LanHost` umhüllt den Windows-Host: Fernaufrufe öffnen keine Fenster am Hauptgerät, sondern erhalten Dateien als
zeitlich begrenzten Download. Sitzung und Kundenmodus sind programmweit (eine Sitzung für alle Geräte).
