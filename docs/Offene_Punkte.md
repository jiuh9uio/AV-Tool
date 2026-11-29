# Teststand, nicht implementierte Funktionen, offene Integrationsanforderungen

## Was getestet ist

| Prüfung | Umfang |
|---|---|
| Automatisierte Tests der Fachlogik (`app/tests`, pytest) | Kernprozess, Kalkulation (7 Modelle), Richtlinien, Vertragserzeugung B2C/B2B, 37 juristische Testfälle (J01–J37), Nachtrag/Versionierung, Sperre unterzeichneter Verträge auf Datenbankebene, Audit-Kette, Rollen, Löschkonzept, E-Mail-Warteschlange (mit simuliertem Transport), CSV-Import, Datensicherung |
| Oberflächentest ohne Bildschirm (`test_ui.py`) | kompletter Durchlauf über die echten Formulare: Absprache mit dynamischer Maske, Katalog, Kundenmodus, Kalkulation, Vertragsvorschau, Prüfung, Freigabe, Unterschrift mit simulierten Zeigerereignissen, finale PDF mit Prüfwert, Nachtrag, Akte, Dashboard, Stammdaten |
| Programmstart-Selbsttest | Programm als eigener Prozess: Datenbank anlegen, Fenster aufbauen, Vertrag bis zur signierten PDF |
| Windows-Build | GitHub Actions baut `AVTool.exe` auf Windows, führt dort alle Tests und den Selbsttest der fertigen EXE aus (Ergebnis siehe Actions-Lauf) |

## Was nicht getestet ist

- Bedienung mit Finger und Stift auf echter Hardware (Dell Latitude 7212): Treffgenauigkeit, Skalierung,
  Bildschirmtastatur, Unterschrift mit Stift. Die Unterschrift ist mit simulierten Mausereignissen getestet;
  Qt wandelt Touch- und Stifteingaben in dieselben Ereignisse um.
- Echter E-Mail-Versand über Outlook und SMTP sowie die Passwortablage in der Windows-Anmeldeinformationsverwaltung.
- Drag-and-drop im Katalog mit dem Finger (die Ablagelogik ist dieselbe wie bei „Hinzufügen").
- Öffnen von PDFs mit dem Standardprogramm, Kalender-Popup, Dateiauswahldialoge.
- Dauerbetrieb mit großen Datenmengen.

## Nicht implementiert

| Funktion | Stand |
|---|---|
| OAuth 2.0 für SMTP | nicht implementiert; für Microsoft 365/Google den Versandweg Outlook nutzen oder ein App-Passwort |
| Fortgeschrittene/qualifizierte elektronische Signatur | nicht implementiert (erfordert Vertrauensdiensteanbieter); umgesetzt ist die einfache elektronische Signatur |
| Online-Abgleich der Rechtsdatenbank | nicht implementiert; manuelle Prüfung und CSV-Import sind vorhanden |
| KI-Anbindung | nicht implementiert und nicht erforderlich |
| Zeitgesteuerter Erinnerungsversand im Hintergrund | nicht implementiert; Erinnerungen erscheinen beim Programmstart und im Dashboard, Versand per Schaltfläche |
| Automatische Datenbankmigration bei Updates | nicht implementiert |
| Mehrbenutzerbetrieb im Netzwerk | nicht vorgesehen (Einzelplatz) |
| Code-Signatur der EXE | nicht enthalten (SmartScreen-Hinweis beim ersten Start) |

## Offene Integrationsanforderungen (fachlich)

| Nr. | Anforderung | Stand |
|---|---|---|
| I-1 | Verifizierte Rechtsdatenbank | 121 Normverweise, **alle „nicht verifiziert"**, nur eigene Kurzbeschreibungen, Quellen-URLs nicht abgerufen. Prüfung gegen die amtliche Quelle und Dokumentation im Programm stehen aus. |
| I-2 | Rechtsprechung | Tabelle vorhanden, **bewusst leer** (keine Aktenzeichen aus dem Gedächtnis). |
| I-3 | Anwaltliche Prüfung | 48 Klauseln sind **ungeprüfte Entwürfe**; auch die Prüfregeln (Schlüsselbegriffe, Normzitate im Programmcode) sind nicht anwaltlich geprüft. Das Programm behauptet keine Rechtssicherheit. |
| I-4 | Steuerliche Parameter | Steuersätze (Speisen 7 %, sonst 19 %) sind Annahmen; Pauschalen mit Speisen- und Getränkeanteil werden einheitlich besteuert – mit dem Steuerberater abstimmen. |
| I-5 | Datenschutzinformation (Art. 13 DSGVO) | Vertragsklausel verweist auf ein gesondertes Dokument, das der Betrieb erstellen muss. |

## Bekannte Einschränkungen

- Die Regelprüfung arbeitet mit Schlüsselbegriffen; ungewöhnlich formulierte unzulässige Klauseln können
  unerkannt bleiben, zulässige fälschlich markiert werden.
- Opportunitätskosten und Stornorisiko sind parametrisierte Heuristiken.
- Der Status „GESENDET" dokumentiert die Übergabe an Outlook bzw. den SMTP-Server, nicht den Zugang.
- Die Datensicherung kopiert die Datenbank; der Dokumentenordner muss zusätzlich gesichert werden.
