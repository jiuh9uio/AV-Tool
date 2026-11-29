# Smart Contract & Agreement Management (AV-Tool)

Lokale Excel/VBA-Anwendung zur Verwaltung von Absprachen, Veranstaltungen, Angeboten und Verträgen für
Hotellerie und Gastronomie: Abspracheassistent, digitaler Leistungs- und Beratungskatalog, regelbasierte
Wirtschaftlichkeitskalkulation, Vertragsgenerator aus einer versionierten Klauselbibliothek, lokale
Rechtsdatenbank, mehrstufige Regelprüfung mit Gegenprüfung, Unterschrift auf dem Touchscreen, PDF mit
SHA-256-Prüfwert, E-Mail-Warteschlange, Vorgangsakte, Audit-Protokoll.

Kein Server, kein Hosting, keine externe Datenbank – eine Datei: **`dist/AVTool.xlsm`**.

## Status – bitte zuerst lesen

| | |
|---|---|
| Geschäftslogik | implementiert; **156 automatisierte Tests bestanden** (davon 37 juristische Testfälle), ausgeführt in LibreOffice im VBA-Kompatibilitätsmodus |
| Excel/Windows | **nicht getestet** – die Entwicklungsumgebung hatte weder Excel noch Windows. Formulare, Touch, Unterschrift, PDF-Export, E-Mail und Windows-API sind implementiert, aber ungeprüft. |
| Rechtsinhalte | Klauselbibliothek (48 Klauseln) = **ungeprüfte Entwürfe**; Rechtsdatenbank (121 Normverweise) = **nicht verifiziert**; keine Rechtsprechung hinterlegt. Die Anwendung behauptet keine Rechtssicherheit. |
| Nicht implementiert | Drag-and-drop, OAuth 2.0, fortgeschrittene/qualifizierte Signatur, Online-Abgleich der Rechtsdatenbank, KI-Anbindung, zeitgesteuerter Erinnerungsversand, Datenmigration zwischen Versionen |

Details: [`docs/03_Machbarkeit_und_offene_Punkte.md`](docs/03_Machbarkeit_und_offene_Punkte.md) und
[`docs/Testprotokoll.md`](docs/Testprotokoll.md).

**Erster Schritt unter Windows:**

```
powershell -ExecutionPolicy Bypass -File build\Build-AVTool.ps1 -EnableVbomAccess -RunTests
```

baut die Datei mit Excel, kompiliert das VBA-Projekt und führt die Tests in Excel aus.

## Dokumentation

| Dokument | Inhalt |
|---|---|
| [`docs/01_Systemarchitektur.md`](docs/01_Systemarchitektur.md) | Module, Abhängigkeiten, Kernprozess, Kalkulations- und Prüflogik, Sicherheitskonzept |
| [`docs/02_Datenmodell.md`](docs/02_Datenmodell.md) | Tabellen und Beziehungen |
| [`docs/03_Machbarkeit_und_offene_Punkte.md`](docs/03_Machbarkeit_und_offene_Punkte.md) | Machbarkeit mit Excel/VBA, Zusatzkomponenten, offene Integrationsanforderungen, Einschränkungen |
| [`docs/Installationsanleitung.md`](docs/Installationsanleitung.md) | Installation, Ersteinrichtung, Abnahme |
| [`docs/Bedienungsanleitung.md`](docs/Bedienungsanleitung.md) | Bedienung aller Bereiche |
| [`docs/Testprotokoll.md`](docs/Testprotokoll.md) | Automatisierte Tests, juristische Testfälle, manuelle Abnahmetests |
| [`docs/beispiele/`](docs/beispiele/) | Beispiel eines erzeugten Vertragsentwurfs |

## Aufbau des Repositories

```
dist/AVTool.xlsm            lauffähige Arbeitsmappe (Daten + VBA), ohne Excel erzeugt
dist/AVTool_Basis.xlsx      nur Datentabellen/Stammdaten (Eingabe für den Windows-Build)
src/vba/                    vollständiger VBA-Quellcode (.bas Standardmodule, .cls Klassen/ThisWorkbook)
src/data/klauseln.json      Klauselbibliothek (Erstbefüllung)
src/data/recht.json         Rechtsdatenbank (Erstbefüllung, nicht verifiziert)
build/schema.py, seed.py    Datenmodell und Stammdaten (Konfiguration, Katalog, Räume, Vorlagen)
build/build_xlsm.py         Build ohne Excel (openpyxl + ovba.py/cfb.py: MS-OVBA- und CFB-Writer)
build/Build-AVTool.ps1      Build unter Windows mit Excel (inkl. Formular, Kompilierung, Tests)
tests/run_tests.sh          Lint + Testlauf in LibreOffice
tests/lint_vba.py           statische Prüfung auf Excel-Kompilierfehler
tests/lo_*.py               LibreOffice-Hilfsprogramme (Testlauf, Kompilierprüfung, Eingrenzung)
```

## Entwicklung

```
python3 build/build_xlsm.py      # dist/AVTool.xlsm erzeugen
python3 tests/lint_vba.py        # statische Prüfung
./tests/run_tests.sh             # Build + Lint + VBA-Tests (benötigt LibreOffice mit Python-UNO)
```

Anmeldung nach der Installation: Benutzer `Administrator`, Start-PIN `0000` (sofort ändern).
