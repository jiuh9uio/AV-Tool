# Smart Contract & Agreement Management (AV-Tool)

Windows-Desktopanwendung (C#, .NET 8; Oberfläche als HTML im eigenen Programmfenster über WebView2 – kein Browser, kein Webserver) zur Verwaltung von Absprachen, Veranstaltungen, Angeboten und
Verträgen für Hotellerie und Gastronomie. **Eine eigenständige `AVTool.exe`** mit lokaler SQLite-Datenbank –
kein Excel, kein Browser, kein Server, keine .NET-Installation, vollständig offline nutzbar. Für Touch und Stift
ausgelegt (Dell Latitude 7212 Rugged).

![Absprache](docs/bilder/absprache.png)

Weitere Ansichten (Aufnahmen vom Windows-Build-Server): [Übersicht](docs/bilder/uebersicht.png) · [Leistungen & Menü](docs/bilder/leistungen.png) · [Unterschrift](docs/bilder/unterschrift.png) · [Beispielvertrag (PDF)](docs/Beispiel_unterzeichneter_Vertrag.pdf)

## Funktionen

- Übersicht mit zehn Kennzahlen (offene Absprachen, Unterschriften, Anzahlungen, Fristen, Risiken, Umsatz …)
- Abspracheassistent mit den Standardfragen jeder Veranstaltung: privat oder geschäftlich, Personenzahl (auch circa),
  Vegetarier, Veganer, Allergien, Kinder, Hotelzimmer, Menü oder Buffet – mit eigenen **Beratungsregeln**
  (Hinweis, Pflicht, Sperre), die live eingeblendet werden
- Leistungen und Menükonfigurator (Vorspeise, Zwischengang, Hauptgang, Dessert, Buffetbausteine, Kindergericht),
  frei einstellbar, überall mit **unverbindlicher Preisempfehlung** und individuellem Preis je Position
- Automatischer **No-Show-Vorschlag** je Person, per Tipp als Vertragsregelung übernehmbar
- Kundenmodus ohne interne Zahlen, Drag-and-drop, Live-Gesamtpreis
- Kalkulation mit sieben Abrechnungsmodellen, Begründung und Richtlinienprüfung
- Vertragsgenerator aus versionierter Klauselbibliothek, Live-Vorschau, Regelprüfung mit Ampel, Gegenprüfung
- Unterschrift mit Finger oder Stift direkt auf dem Display, finale PDF mit SHA-256-Prüfwert, Sperre, Nachträge
- E-Mail mit Vorschau und Warteschlange (Outlook oder SMTP), Vorgangsakte, Audit-Protokoll, automatische Datensicherung

## Status – bitte lesen

- Fachlogik: 87 automatisierte Tests. Die EXE wird auf einem Windows-Build-Server gebaut und durchläuft dort einen
  Selbsttest über die Oberfläche (siehe GitHub Actions).
- **Nicht** getestet: Bedienung auf dem echten Tablet (Finger/Stift), echter E-Mail-Versand.
- **Rechtsinhalte:** 52 Klauseln sind ungeprüfte Entwürfe, 121 Normverweise sind nicht verifiziert, keine
  Rechtsprechung hinterlegt. Die Prüfung ist eine Regelprüfung, keine Rechtsberatung.
- **Programmsymbol:** eigenes Icon (Vertrag mit Siegel und Gesprächsblase); ein Handwerkermaus-Logo kann nachträglich eingesetzt werden.
- Nicht implementiert: OAuth 2.0, qualifizierte Signatur, Online-Abgleich der Rechtsdatenbank, KI-Anbindung.

## Dokumentation

[Installation](docs/Installationsanleitung.md) · [Bedienung](docs/Bedienungsanleitung.md) ·
[Architektur und Sicherheit](docs/Architektur.md) · [Teststand und offene Punkte](docs/Offene_Punkte.md)

## Aufbau

```
src/AVTool.Core/   Fachlogik, Datenbank, PDF, E-Mail (plattformunabhängig, getestet)
src/AVTool.Ui/     Bedienoberfläche (HTML/CSS/JS, eingebettet) und Schnittstelle UiApi
src/AVTool.App/    Programmfenster für Windows (WebView2), Start, Selbsttest
tools/DevBridge/   nur Entwicklung: Oberfläche in Chromium gegen den echten Rechenkern testen
tests/AVTool.Tests xUnit-Tests
```

Die früheren Excel- und Python-Fassungen sind entfernt und nur noch in der Git-Historie vorhanden.
