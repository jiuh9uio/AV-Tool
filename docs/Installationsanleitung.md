# Installationsanleitung

Zielsystem: Windows 10/11 mit Microsoft Excel 2016 oder neuer (Desktop-Version), z. B. Dell Latitude 7212 Rugged.

> **Vor der ersten produktiven Nutzung** bitte den Abschnitt „Abnahme unter Excel" durchführen. Die Anwendung
> wurde ohne Excel/Windows entwickelt (siehe `03_Machbarkeit_und_offene_Punkte.md`).

## 1. Dateien ablegen

1. Lokalen Ordner anlegen, z. B. `C:\Vertragsmanagement-App\` (kein OneDrive-/SharePoint-Ordner).
2. `dist\AVTool.xlsm` in diesen Ordner kopieren. Die Dokumentenablage `Vertragsmanagement\` mit allen
   Unterordnern (Kunden, Absprachen, Angebote, Vertragsentwürfe, Unterzeichnete Verträge, Vertragsnachträge,
   Stornierungen, Rechtsdatenbank, Vorlagen, Versandprotokolle, Datensicherungen) wird beim ersten Start
   automatisch daneben angelegt.
3. Falls Windows die Datei als „aus dem Internet" kennzeichnet: Rechtsklick > Eigenschaften > **Zulassen**.
4. Empfohlen: den Ordner als vertrauenswürdigen Speicherort eintragen
   (Excel > Datei > Optionen > Trust Center > Einstellungen > Vertrauenswürdige Speicherorte).

## 2. Variante A – fertige Datei mit Excel erzeugen (empfohlen)

Auf einem Windows-Rechner mit Excel im Projektordner ausführen:

```
powershell -ExecutionPolicy Bypass -File build\Build-AVTool.ps1 -EnableVbomAccess -RunTests
```

Das Skript importiert alle Module aus `src\vba` in `dist\AVTool_Basis.xlsx`, legt das Formular `frmHost` an,
kompiliert das Projekt, speichert `dist\AVTool.xlsm` und schreibt `dist\Testprotokoll_Excel.txt`.
Die so erzeugte Datei benötigt auf dem Tablet **keine** Ersteinrichtung.

## 3. Variante B – mitgelieferte `dist\AVTool.xlsm` verwenden (ohne Excel erzeugt)

1. Datei öffnen, „Inhalt aktivieren" (Makros zulassen).
2. Einmalig: Datei > Optionen > Trust Center > Einstellungen für das Trust Center > Makroeinstellungen >
   **„Zugriff auf das VBA-Projektobjektmodell vertrauen"** aktivieren.
3. Datei erneut öffnen (oder Alt+F8 > `AVTool_Start`). Die Anwendung legt das Formular `frmHost` und die
   Startschaltfläche an, speichert und startet.
4. Die Option aus Schritt 2 kann danach wieder deaktiviert werden.

Meldet Excel beim Öffnen, die Datei enthalte unlesbaren Inhalt oder das VBA-Projekt sei beschädigt, bitte
Variante A verwenden (dieser Fall konnte ohne Excel nicht ausgeschlossen werden).

## 4. Abnahme unter Excel (Pflicht vor Produktivbetrieb)

1. VBA-Editor (Alt+F11) > Debuggen > **Kompilieren von VBAProject** – es dürfen keine Fehler gemeldet werden.
2. Tests in einer **Kopie** der Datei: Einstellungen > „Automatisierte Tests ausführen" (oder Variante A mit
   `-RunTests`). Erwartet: 156 bestanden, 0 fehlgeschlagen.
3. Manuelle Prüfung nach `docs/Testprotokoll.md`, Abschnitt „Manuelle Abnahmetests" (Formulare, Touch,
   Unterschrift, PDF, E-Mail, Sicherung).

## 5. Ersteinrichtung in der Anwendung

Anmeldung mit Benutzer **Administrator**, Start-PIN **0000**.

1. **Einstellungen > Benutzer und PIN:** PINs aller Benutzer ändern, nicht benötigte Benutzer deaktivieren
   (Aktiv = 0).
2. **Einstellungen > Firmenstammdaten:** Firmenname, Anschrift, Vertreter, E-Mail, Register, USt-IdNr.,
   Bankverbindung, Gerichtsstand, optional Logo-Pfad (JPG/BMP/GIF). Ohne diese Angaben meldet die Prüfung
   fehlende Pflichtangaben (ROT).
3. **Einstellungen > Unternehmensrichtlinien / Kalkulationsparameter:** Beispielwerte durch eigene Werte ersetzen
   (Mindestdeckungsbeitrag, Stornostaffeln, Löhne, Öffnungszeiten, Saisonfaktoren, Steuersätze).
4. **Einstellungen > Räume:** Räume, Kapazitäten und Alternativumsätze je Wochentagsgruppe.
5. **Leistungskatalog:** Beispielleistungen und -preise durch das eigene Angebot ersetzen.
6. **Klauselbibliothek und Rechtsdatenbank:** durch eine Rechtsanwältin/einen Rechtsanwalt prüfen lassen;
   Rechtsgrundlagen nach Prüfung gegen die amtliche Quelle als geprüft dokumentieren.
7. **E-Mail:** Versandweg wählen (`MAIL_WEG` = `OUTLOOK` oder `SMTP`), Kopie-Adresse eintragen.
   Für SMTP: Server, Port 465, Benutzer, Absender eintragen und unter „SMTP-Passwort sicher speichern" das
   Passwort hinterlegen (Ablage in der Windows-Anmeldeinformationsverwaltung).
8. **Pfade:** optional abweichenden Basisordner und einen externen Sicherungsordner eintragen.

## 6. Empfohlene Systemeinstellungen auf dem Tablet

- BitLocker-Laufwerksverschlüsselung aktivieren; Windows-Konto mit Kennwort/Windows Hello.
- Excel-Dateikennwort („Datei > Informationen > Arbeitsmappe schützen > Mit Kennwort verschlüsseln").
- Anzeige: Querformat, Skalierung 125–150 %. Die Oberfläche skaliert auf die Größe des Excel-Fensters.
- Windows-Einstellungen > Zeit und Sprache > Eingabe > Bildschirmtastatur: „Bildschirmtastatur anzeigen, wenn
  keine Tastatur angeschlossen ist" aktivieren. Zusätzlich blendet die Schaltfläche „Bildschirmtastatur" in den
  Masken die Tastatur ein.
- Einen PDF-fähigen Druckertreiber installiert lassen („Microsoft Print to PDF" ist Windows-Standard).
- Regelmäßig eine Sicherung auf einen externen, verschlüsselten Datenträger schreiben
  (Dashboard > Datensicherung bzw. Einstellungen > Sicherung auf externen Datenträger).

## 7. Aktualisierung

Neue Programmversion = neue `AVTool.xlsm` mit leeren Bewegungsdaten. Eine automatische Datenübernahme aus einer
älteren Datei ist **nicht implementiert**. Vorgehen bis dahin: Tabellenblätter über „Datentabellen einblenden"
sichtbar machen und Bewegungsdaten blattweise in die neue Datei kopieren (identische Spaltenstruktur
vorausgesetzt), oder die VBA-Module der bestehenden Datei im VBA-Editor durch die neuen Fassungen ersetzen.
