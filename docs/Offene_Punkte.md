# Teststand, nicht implementierte Funktionen, offene Integrationsanforderungen

## Was getestet ist

| Prüfung | Umfang |
|---|---|
| 87 automatisierte Tests der Fachlogik (`tests/AVTool.Tests`, xUnit) | Kernprozess, Kalkulation (7 Modelle), Richtlinien, Beratungsregeln, Preisempfehlungen, No-Show-Vorschlag, Vertragserzeugung B2C/B2B, 37 juristische Testfälle, Nachtrag/Versionierung, Sperre unterzeichneter Verträge auf Datenbankebene, Audit-Kette, Rollen, Löschkonzept, E-Mail-Warteschlange (simulierter Transport), CSV-Import, Datensicherung, PDF-Erzeugung |
| Kompilierung der WPF-Anwendung und Bau der eigenständigen EXE | unter Linux (Cross-Build) und auf dem Windows-Build-Server |
| Selbsttest der fertigen EXE auf Windows (Build-Server) | Programmstart, alle Bildschirme, Kernprozess über die Oberfläche bis zur unterzeichneten PDF, Bildschirmfotos – Ergebnis siehe jeweiliger Actions-Lauf |

## Was nicht getestet ist

- Bedienung mit Finger und Stift auf echter Hardware (Dell Latitude 7212): Treffgenauigkeit, Skalierung,
  Bildschirmtastatur, Unterschrift mit Stift, Drag-and-drop mit dem Finger.
- Ursache der vom Anwender gemeldeten trägen Bedienung auf dem Tablet: auf dem Build-Server nicht nachstellbar
  (dort reagieren alle Bildschirme im Millisekundenbereich). Die Systemdiagnose liefert die Messwerte vom Gerät.
  Die optionale Windows-Zeigereingabe (Systemdiagnose) ist auf echter Hardware nicht erprobt.
- Echter E-Mail-Versand über Outlook und SMTP, Passwortablage in der Windows-Anmeldeinformationsverwaltung.
- Öffnen von PDFs mit dem Standardprogramm, Datei- und Ordnerauswahldialoge.
- Dauerbetrieb mit großen Datenmengen.

## Nicht implementiert

| Funktion | Stand |
|---|---|
| OAuth 2.0 für SMTP | nicht implementiert; für Microsoft 365/Google den Versandweg Outlook nutzen oder ein App-Passwort |
| Fortgeschrittene/qualifizierte elektronische Signatur | nicht implementiert (erfordert Vertrauensdiensteanbieter); umgesetzt ist die einfache elektronische Signatur |
| Online-Abgleich der Rechtsdatenbank | nicht implementiert; manuelle Prüfung und CSV-Import sind vorhanden |
| KI-Anbindung | nicht implementiert und nicht erforderlich |
| Kinderpreise | die Kinderregel ist Vertragstext; die Kalkulation rechnet Kinderpreise nicht automatisch |
| Handwerkermaus-Logo | Platzhalter eingebaut; die Logodatei liegt noch nicht vor (`src/AVTool.App/Assets/logo.png` und `app.ico` ersetzen) |
| Zeitgesteuerter Erinnerungsversand im Hintergrund | nicht implementiert; Erinnerungen erscheinen beim Programmstart und im Dashboard, Versand per Schaltfläche |
| Mehrbenutzerbetrieb im Netzwerk | nicht vorgesehen (Einzelplatz) |
| Code-Signatur der EXE | nicht enthalten (SmartScreen-Hinweis beim ersten Start) |

## Offene Integrationsanforderungen (fachlich)

| Nr. | Anforderung | Stand |
|---|---|---|
| I-1 | Verifizierte Rechtsdatenbank | 121 Normverweise, **alle „nicht verifiziert"**, nur eigene Kurzbeschreibungen, Quellen-URLs nicht abgerufen. Prüfung gegen die amtliche Quelle und Dokumentation im Programm stehen aus. |
| I-2 | Rechtsprechung | Tabelle vorhanden, **bewusst leer** (keine Aktenzeichen aus dem Gedächtnis). |
| I-3 | Anwaltliche Prüfung | 52 Klauseln sind **ungeprüfte Entwürfe**; auch die Prüfregeln (Schlüsselbegriffe, Normzitate im Programmcode) sind nicht anwaltlich geprüft. Das Programm behauptet keine Rechtssicherheit. |
| I-4 | Steuerliche Parameter | Steuersätze (Speisen 7 %, sonst 19 %) sind Annahmen; Pauschalen mit Speisen- und Getränkeanteil werden einheitlich besteuert – mit dem Steuerberater abstimmen. |
| I-5 | Datenschutzinformation (Art. 13 DSGVO) | Vertragsklausel verweist auf ein gesondertes Dokument, das der Betrieb erstellen muss. |

## Bekannte Einschränkungen

- Die Regelprüfung arbeitet mit Schlüsselbegriffen; ungewöhnlich formulierte unzulässige Klauseln können
  unerkannt bleiben, zulässige fälschlich markiert werden.
- Opportunitätskosten und Stornorisiko sind parametrisierte Heuristiken.
- Der Status „GESENDET" dokumentiert die Übergabe an Outlook bzw. den SMTP-Server, nicht den Zugang.
- Die Datensicherung kopiert die Datenbank; der Dokumentenordner muss zusätzlich gesichert werden.
