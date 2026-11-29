# Installationsanleitung

Zielsystem: Windows 10/11 (64 Bit), z. B. Dell Latitude 7212 Rugged. Es wird **kein** Excel, kein Browser,
kein Server und keine Python-Installation benötigt.

## 1. Programm beziehen

Das Windows-Programm wird bei jeder Änderung automatisch gebaut und geprüft (GitHub Actions, Workflow
„Windows-Programm bauen"):

1. Im Repository auf GitHub **Actions** öffnen, den neuesten erfolgreichen Lauf wählen.
2. Unter **Artifacts** `AVTool-Windows` herunterladen und entpacken.
3. Den Ordner `AVTool` an einen lokalen Ort kopieren, z. B. `C:\AVTool\` (kein OneDrive-Ordner), und
   `AVTool.exe` starten. Für den Schnellstart eine Verknüpfung auf den Desktop oder die Taskleiste legen.

Beim ersten Start meldet Windows SmartScreen möglicherweise einen unbekannten Herausgeber (das Programm ist
nicht code-signiert): „Weitere Informationen" > „Trotzdem ausführen".

## 2. Daten

Beim ersten Start entsteht neben dem Programm der Ordner `AVTool-Daten` mit

- `avtool.db` – die Datenbank (alle Vorgänge, Stammdaten, Protokoll),
- `Vertragsmanagement\` – Kunden, Absprachen, Angebote, Vertragsentwürfe, Unterzeichnete Verträge,
  Vertragsnachträge, Stornierungen, Rechtsdatenbank, Vorlagen, Versandprotokolle, Datensicherungen.

Ist der Programmordner nicht beschreibbar (z. B. unter `C:\Program Files`), wird stattdessen
`%LOCALAPPDATA%\AVTool-Daten` verwendet. Für einen Umzug auf ein anderes Gerät genügt es, den Ordner
`AVTool-Daten` mitzunehmen.

## 3. Ersteinrichtung

Anmeldung: Benutzer **Administrator**, Start-PIN **0000**.

1. **Einstellungen > Benutzer und PIN:** PINs ändern, nicht benötigte Benutzer deaktivieren (Aktiv = 0).
2. **Einstellungen > Firmenstammdaten:** Firmenname, Anschrift, Vertreter, E-Mail, Register, USt-IdNr.,
   Bankverbindung, Gerichtsstand, optional Logo (PNG/JPG). Ohne diese Angaben meldet die Vertragsprüfung
   fehlende Pflichtangaben.
3. **Unternehmensrichtlinien / Kalkulationsparameter:** Beispielwerte durch eigene ersetzen.
4. **Räume** und **Leistungskatalog:** Beispieldaten durch das eigene Angebot ersetzen.
5. **Klauselbibliothek und Rechtsdatenbank:** anwaltlich prüfen lassen; Rechtsgrundlagen nach Prüfung gegen die
   amtliche Quelle als geprüft dokumentieren.
6. **E-Mail:** `MAIL_WEG` = `OUTLOOK` (klassisches Outlook installiert) oder `SMTP` (Server, Port, Benutzer,
   Absender eintragen; Passwort über „SMTP-Passwort sicher speichern").

## 4. Empfohlene Geräteeinstellungen

- BitLocker aktivieren; Windows-Konto mit Kennwort/Windows Hello.
- Querformat, Skalierung 125–150 %.
- Windows > Zeit und Sprache > Eingabe > Bildschirmtastatur: „anzeigen, wenn keine Tastatur angeschlossen ist".
- Regelmäßig auf einen externen, verschlüsselten Datenträger sichern (Einstellungen > Sicherung auf externen
  Datenträger) und zusätzlich den Ordner `AVTool-Daten\Vertragsmanagement` kopieren.

## 5. Aktualisierung

Neuen Programmordner `AVTool` über den alten kopieren; `AVTool-Daten` bleibt erhalten. Eine automatische
Anpassung der Datenbank bei geänderter Tabellenstruktur ist noch **nicht** implementiert – vor einem Update
sichern.

## 6. Start aus dem Quelltext (für Entwickler)

```
cd app
pip install -r requirements.txt pytest
python -m pytest -q        # Tests
python main.py             # Programm starten
```
