# Teststand, nicht implementierte Funktionen, offene Integrationsanforderungen

## Was getestet ist

| Prüfung | Umfang |
|---|---|
| 110 automatisierte Tests der Fachlogik (`tests/AVTool.Tests`, xUnit) | Kernprozess, Kalkulation (7 Modelle), Richtlinien, Beratungsregeln, Preisempfehlungen, No-Show-Vorschlag, Vertragserzeugung B2C/B2B, 37 juristische Testfälle, Nachtrag/Versionierung, Sperre unterzeichneter Verträge auf Datenbankebene, Audit-Kette, Rollen, Löschkonzept, E-Mail-Warteschlange (simulierter Transport), CSV-Import, Datensicherung, PDF-Erzeugung |
| Kompilierung der WPF-Anwendung und Bau der eigenständigen EXE | unter Linux (Cross-Build) und auf dem Windows-Build-Server |
| Selbsttest der fertigen EXE auf Windows (Build-Server) | Programmstart, alle Bildschirme, Kernprozess über die Oberfläche bis zur unterzeichneten PDF, Bildschirmfotos – Ergebnis siehe jeweiliger Actions-Lauf |

## Oberfläche (ab 3.0.0)

Die Oberfläche (HTML/CSS/JavaScript in `src/AVTool.Ui`) wird im Programmfenster über WebView2 angezeigt. Geprüft:
14 Tests der Schnittstelle `UiApi`, ein vollständiger Durchlauf in Chromium (`tools/DevBridge/e2e.mjs`, nur
Entwicklung) und der Selbsttest der fertigen EXE auf Windows im echten Programmfenster. Nicht übernommen aus der
alten Oberfläche: Ziehen von Kacheln (nur Antippen), „Schnellmodus" und „Windows-Zeigereingabe" (WPF-spezifisch).
Die Unterschrift wird als Bild und als Punktliste gespeichert (kein WPF-Tintenformat mehr).

## Was nicht getestet ist

- Bedienung mit Finger und Stift auf echter Hardware (Dell Latitude 7212): Treffgenauigkeit, Skalierung,
  Bildschirmtastatur, Unterschrift mit Stift, Drag-and-drop mit dem Finger.
- Ursache der vom Anwender gemeldeten trägen Bedienung auf dem Tablet: auf dem Build-Server nicht nachstellbar
  (dort reagieren alle Bildschirme im Millisekundenbereich). Die Systemdiagnose liefert die Messwerte vom Gerät.
  Die optionale Windows-Zeigereingabe (Systemdiagnose) ist auf echter Hardware nicht erprobt.
- Echter E-Mail-Versand über Outlook und SMTP, Passwortablage in der Windows-Anmeldeinformationsverwaltung.
- Öffnen von PDFs mit dem Standardprogramm, Datei- und Ordnerauswahldialoge.
- Dauerbetrieb mit großen Datenmengen.

## Rechtsdatenbank und Regelprüfung – Stand und bekannte Lücken

- 407 Rechtsgrundlagen; 390 wurden am 29.11.2026 automatisch mit gesetze-im-internet.de abgeglichen (Paragraf
  vorhanden, amtliche Überschrift, Stichwörter). Das ist **keine rechtliche Prüfung**; alle Einträge sind
  „nicht verifiziert", bis Sie sie selbst als geprüft dokumentieren. Nicht abgeglichen: EU-Recht (DSGVO, eIDAS,
  LMIV), sächsisches Landesrecht und Einträge, die auf ein ganzes Gesetz verweisen.
- Die Regelprüfung der Verträge prüft **nicht**: Höhe formularmäßiger Anzahlungen (§ 309 Nr. 15, § 632a BGB),
  Klauseln „ohne Mahnung/Fristsetzung" (§ 309 Nr. 4), Abtretungsverbote (§ 308 Nr. 9 BGB, § 354a HGB),
  Zahlungsmittelaufschläge (§ 312a Abs. 3 und 4, § 270a BGB), Verjährungsverkürzungen (§ 202 BGB),
  Gastwirtshaftung bei Hotelzimmern (§ 702a BGB), minderjährige Auftraggeber (§§ 106 ff. BGB), mögliche
  Pauschalreise bei Hotel plus weiteren Leistungen (§ 651a BGB), Informationspflichten im Geschäftsraum
  (§ 312a Abs. 2 BGB, Art. 246 EGBGB) und die Vertragsbestätigung im Fernabsatz (§ 312f BGB).
- Anwaltlich zu klären: Der Widerrufshinweis sagt, die Stornoregeln gälten „unabhängig von einem etwaigen
  gesetzlichen Widerrufsrecht" – das steht in Spannung zu § 361 BGB.
- Einige Prüfregeln sind grob (z. B. wird jede Vertragsstrafe gegenüber Verbrauchern und jede Erwähnung von
  „Aufrechnung" ohne bestimmte Stichwörter rot gemeldet).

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
