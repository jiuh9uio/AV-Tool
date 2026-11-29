# Installationsanleitung

Zielsystem: Windows 10/11 (64 Bit), z. B. Dell Latitude 7212 Rugged. Es wird **kein** Excel, kein Browser, kein
Server und keine .NET-Installation benötigt – das Programm ist eine einzige Datei: `AVTool.exe`.

## 1. Programm beziehen

Die EXE wird bei jeder Änderung automatisch auf einem Windows-Build-Server gebaut und dort getestet
(GitHub Actions, Workflow „Windows-Programm bauen"):

1. Im Repository auf GitHub **Actions** öffnen und den neuesten erfolgreichen Lauf wählen.
2. Unter **Artifacts** `AVTool-Windows` herunterladen und entpacken.
3. `AVTool.exe` in einen lokalen Ordner legen, z. B. `C:\AVTool\` (kein OneDrive-Ordner), und starten.

Beim ersten Start meldet Windows SmartScreen möglicherweise einen unbekannten Herausgeber (die EXE ist nicht
code-signiert): „Weitere Informationen" > „Trotzdem ausführen".

## 2. Daten

Neben der EXE entsteht der Ordner `AVTool-Daten` mit der Datenbank `avtool.db` und der Dokumentenablage
`Vertragsmanagement\` (Kunden, Absprachen, Angebote, Vertragsentwürfe, Unterzeichnete Verträge, Vertragsnachträge,
Stornierungen, Rechtsdatenbank, Vorlagen, Versandprotokolle, Datensicherungen). Ist der Programmordner nicht
beschreibbar, wird `%LOCALAPPDATA%\AVTool-Daten` verwendet. Für einen Geräteumzug genügt es, `AVTool-Daten`
mitzunehmen. Bei Programm-Updates bleibt der Ordner erhalten; fehlende Tabellen und Felder werden beim Öffnen ergänzt.

## 3. Ersteinrichtung

Anmeldung: Benutzer **Administrator**, Start-PIN **0000**.

1. **Einstellungen > Benutzer und PIN:** PINs ändern.
2. **Einstellungen > Firma und Briefpapier:** Firmendaten, Bankverbindung, Gerichtsstand, Logo für Verträge.
3. **Artikel & Preise:** Bereich antippen, Artikel antippen oder „＋ Neuer Artikel" – Bezeichnung, Preis,
   Mehrwertsteuer, Einheit; bei Speisen Gang und Kostform.
4. **Einstellungen > Beratungsregeln:** eigene Regeln für das Kundengespräch (Hinweis, Pflicht, Sperre).
5. **Unternehmensrichtlinien / Kalkulation / Räume:** Beispielwerte durch eigene ersetzen (u. a. Stornostaffeln,
   Kinderregel, No-Show-Ersparnisquote, Mindest-Deckungsbeitrag).
6. **Einstellungen > Klauselbibliothek und Rechtsdatenbank:** anwaltlich prüfen lassen.
7. **E-Mail:** Versandweg `OUTLOOK` (klassisches Outlook) oder `SMTP` (Server, Port, Benutzer; Passwort über
   „SMTP-Passwort").

## 4. Empfohlene Geräteeinstellungen

BitLocker aktivieren; Querformat, Skalierung 125–150 %; Windows-Bildschirmtastatur automatisch einblenden
(Einstellungen > Zeit und Sprache > Eingabe); regelmäßig auf einen externen Datenträger sichern.

## 5. Aus dem Quelltext bauen

```
dotnet test
dotnet publish src/AVTool.App/AVTool.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```
