# Smart Contract & Agreement Management (AV-Tool)

Eigenständiges Windows-Programm zur Verwaltung von Absprachen, Veranstaltungen, Angeboten und Verträgen für
Hotellerie und Gastronomie. **Kein Excel, kein Browser, kein Server** – ein Programm (`AVTool.exe`) mit eigener
lokaler Datenbank, vollständig offline nutzbar, für Touch und Stift ausgelegt.

![Beratungskatalog](docs/bilder/04_leistungen.png)

## Funktionen

- Dashboard mit zehn Kennzahlen (offene Absprachen, Unterschriften, Anzahlungen, Fristen, Risiken, Umsatz …)
- Abspracheassistent mit dynamischer Maske je Veranstaltungsart und Kundentyp
- Beratungskatalog mit Live-Preis, Schnellwahl, Suche, Drag-and-drop; **Kundenmodus** ohne interne Zahlen
- Kalkulation mit sieben Abrechnungsmodellen, wirtschaftlicher Begründung und Richtlinienprüfung
- Vertragsgenerator aus einer versionierten Klauselbibliothek, Live-Vorschau im PDF-Layout
- Regelprüfung mit Ampel je Klausel, Gegenprüfung aus Sicht der Gegenseite, Verbesserungsvorschläge
- Unterschrift auf dem Touchscreen, finale PDF mit SHA-256-Prüfwert, Sperre, Nachträge
- E-Mail mit Vorschau und lokaler Warteschlange (Outlook oder SMTP), Vorgangsakte, Audit-Protokoll, Datensicherung

Weitere Ansichten: [Dashboard](docs/bilder/01_dashboard.png) · [Kalkulation](docs/bilder/06_kalkulation.png) ·
[Vertrag und Prüfung](docs/bilder/07_vertrag_pruefung.png) · [Unterschrift](docs/bilder/08_unterschrift.png) ·
[Beispielvertrag (PDF)](docs/Beispiel_unterzeichneter_Vertrag.pdf)

## Status – bitte lesen

- Fachlogik und Oberfläche sind automatisiert getestet (siehe [`docs/Offene_Punkte.md`](docs/Offene_Punkte.md)),
  das Windows-Programm wird auf einem Windows-Build-Server gebaut und dort getestet.
- **Nicht** getestet: Bedienung auf dem echten Tablet (Finger/Stift), echter E-Mail-Versand.
- **Rechtsinhalte:** 48 Klauseln sind ungeprüfte Entwürfe, 121 Normverweise sind nicht verifiziert, keine
  Rechtsprechung hinterlegt. Die Prüfung ist eine Regelprüfung, keine Rechtsberatung.
- Nicht implementiert: OAuth 2.0, qualifizierte Signatur, Online-Abgleich der Rechtsdatenbank, KI-Anbindung.

## Programm beziehen und starten

Siehe [`docs/Installationsanleitung.md`](docs/Installationsanleitung.md): Artefakt `AVTool-Windows` aus dem
neuesten GitHub-Actions-Lauf herunterladen, entpacken, `AVTool.exe` starten.
Anmeldung: `Administrator`, Start-PIN `0000` (sofort ändern).

## Dokumentation

| | |
|---|---|
| [`docs/Bedienungsanleitung.md`](docs/Bedienungsanleitung.md) | Bedienung aller Bereiche |
| [`docs/Installationsanleitung.md`](docs/Installationsanleitung.md) | Installation, Ersteinrichtung |
| [`docs/Architektur.md`](docs/Architektur.md) | Module, Datenhaltung, Sicherheitskonzept |
| [`docs/Offene_Punkte.md`](docs/Offene_Punkte.md) | Teststand, nicht Implementiertes, offene Integrationsanforderungen |

## Entwicklung

```
cd app
pip install -r requirements.txt pytest
python -m pytest -q
python main.py
```

Die frühere Excel/VBA-Fassung ist entfernt und nur noch in der Git-Historie vorhanden.
