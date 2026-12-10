## Smart Contract & Agreement Management für Windows

Eigenständiges Programm für Windows 10/11 (64 Bit). **`AVTool.exe` herunterladen und starten** – keine Installation,
kein Excel, kein Browser, kein Server, kein .NET erforderlich.

- Anmeldung: Benutzer `Administrator`, Start-PIN `0000` (bitte sofort ändern).
- Die Daten liegen im Ordner `AVTool-Daten` neben der EXE.
- Windows meldet beim ersten Start möglicherweise einen unbekannten Herausgeber (die EXE ist nicht signiert):
  „Weitere Informationen" > „Trotzdem ausführen".

### Neu in 3.3.0 – GMX, Drucken, Verträge und E-Mails je Vorgang, schönere Oberfläche
- **E-Mail einrichten** (Einstellungen): Anbieter antippen – GMX, WEB.DE, Gmail, Outlook.com, anderer Anbieter oder
  „Outlook auf diesem PC". Für GMX genügen Adresse und Passwort (Server mail.gmx.net, Port 587). Das Passwort liegt
  nur in der Windows-Anmeldeinformationsverwaltung. „Testmail senden" zeigt das echte Ergebnis. Die hinterlegten
  Servereinstellungen sind die üblichen der Anbieter und hier nicht gegen echte Postfächer erprobt.
  Laut GMX muss im Postfach der Zugriff durch andere Programme eingeschaltet sein (Einstellungen › POP3/IMAP Abruf);
  bei Anmeldung in zwei Schritten ist ein anwendungsspezifisches Passwort nötig – bitte dort prüfen.
- **Drucken:** Knopf im letzten Schritt, in der Akte und in der Vertragsliste. Am Windows-Gerät öffnet sich die PDF
  mit dem Druckdialog; auf dem iPad wird sie zum Öffnen und Drucken angeboten.
- **Neue Bereiche „Verträge" und „E-Mails":** jeweils nach Vorgang gruppiert, mit Status, Suche und den passenden
  Aktionen (PDF, Drucken, E-Mail, erneut senden, zum Vorgang).
- **Oberfläche:** weiche Übergänge, Schrittleiste mit Häkchen, mitzählende Summen, freundlichere Übersicht mit den
  nächsten Veranstaltungen, Abschlusskarte „Vertrag abgeschlossen", glattere Unterschrift. Unter
  „Einstellungen > Darstellung" lassen sich die Bewegungen abschalten.

### Neu in 3.2.0 – Zugriff vom iPad oder Handy
- **Einstellungen > Zugriff vom iPad oder Handy:** einschalten, QR-Code mit dem iPad scannen, Link antippen – das
  Programm öffnet sich dort im Browser mit denselben Daten. Standardmäßig ausgeschaltet.
- Das Programm muss auf dem Windows-Gerät geöffnet bleiben; beide Geräte müssen im selben WLAN sein. Windows fragt
  beim ersten Einschalten nach der Firewall: „Private Netzwerke" erlauben.
- Zugang nur mit dem Zugangscode aus dem QR-Code (wird auf dem Gerät gemerkt); „Neuer Zugangscode" sperrt alle
  bisher verbundenen Geräte aus. **Die Verbindung ist nicht verschlüsselt (http)** – nur im eigenen,
  passwortgeschützten WLAN verwenden, nicht in Gäste- oder öffentlichen Netzen.
- PDFs öffnen sich auf dem iPad als Download; Datei-/Ordnerauswahl, Datensicherung auf externe Datenträger und
  „Beenden" gibt es nur am Windows-Gerät. Beide Geräte teilen sich eine Sitzung (auch den Kundenmodus).
- Geprüft per automatischem Test und in Chromium im iPad-Format; auf einem echten iPad (Safari) und mit echter
  Windows-Firewall nicht erprobt.

### Neu in 3.1.1
- **Start ohne Anmeldung:** Das Programm öffnet direkt die Übersicht (Einzelplatz). Wer die Anmeldung mit Benutzer
  und PIN wieder möchte: „Einstellungen > Anmeldung beim Start". Der Kundenmodus wird weiterhin nur mit der PIN
  verlassen (Start-PIN 0000), damit Kunden keine internen Zahlen einblenden können.

### Neu in 3.1.0 – Speisen & Getränke
- **Mitgelieferte Beispielartikel werden entfernt** (einmalig beim ersten Start; selbst angelegte oder umbenannte
  Artikel bleiben, in Vorgängen verwendete werden nur abgeschaltet).
- **Schritt 4 „Speisen & Getränke":** Begrüßungsgetränk (Nein / eines Ihrer Getränke / eigene Absprache), dann
  Speisen: à la carte (keine Artikelauswahl), kleines Menü (Speisen eintragen), Menü zum Pauschalpreis, Buffet in den
  Stufen Basis / Standard / Premium mit Beschreibung und Pauschalpreis je Person, oder keine Speisen. Darunter die
  weiteren Leistungen. Die Auswahl nach einzelnen Gängen entfällt.
- **Artikel & Preise:** oben die Bereiche Menüs, Buffets und Begrüßungsgetränke mit kurzem Fenster (Name, was
  enthalten ist, Preis je Person).
- Die Vereinbarungen (Speisen des kleinen Menüs, Bemerkung zu à la carte, Begrüßungsgetränk) stehen im Vertrag.

### Neu in 3.0.0 – neue Oberfläche
- **Die Bedienoberfläche ist komplett neu gebaut** und wird jetzt über die in Windows eingebaute Chromium-Engine
  (WebView2) gezeichnet – dieselbe Technik wie bei flüssig laufenden Web-/Electron-Programmen. Die bisherige
  WPF-Oberfläche ist entfernt. Rechenkern, Datenbank, Verträge, PDF und Rechtsprüfung sind unverändert; vorhandene
  Daten werden weiterverwendet.
- Weiterhin ein eigenes Programmfenster: kein Browser, kein Webserver, kein localhost, offline nutzbar.
- Gleicher Ablauf wie bisher (Einrichtung, Artikel, sieben Schritte im Vorgang, Auswahlfelder ohne Tastatur,
  Kundenmodus, Unterschrift mit Finger oder Stift). Kacheln werden angetippt statt gezogen.
- Voraussetzung: „Microsoft Edge WebView2 Runtime" – unter Windows 11 vorhanden, unter Windows 10 meist ebenfalls.
- Messwerte vom Windows-Testrechner (Selbsttest im echten Programmfenster): Seitenwechsel 7–100 ms,
  Arbeitsspeicher etwa 560 MB (Programm 180 MB + Anzeige 380 MB). Der Speicherbedarf ist damit höher als zuvor.
- Auf einem Tablet mit Finger und Stift ist die neue Oberfläche noch nicht erprobt.

### Neu in 2.2.1
- **Leistungstest** (Einstellungen): misst auf Ihrem Gerät in wenigen Sekunden Arbeitsspeicher, Prozessorlast im
  Leerlauf, Grafikbeschleunigung, Bildaufbau, Speichern, Speicherort der Daten, Energiesparmodus und Windows-Dienste,
  die das Programm mitlesen – mit Ampel, Erklärung und Abhilfe per Antippen. Läuft einmal nach dem Update von selbst
  und meldet sich nur, wenn etwas auffällt.
- Messwerte vom Windows-Testrechner: rund 200 MB Arbeitsspeicher, im Leerlauf 0–2 % eines Prozessorkerns,
  Seitenwechsel 10–90 ms.

### Neu in 2.2.0
- **Von Grund auf einrichten:** Neuinstallationen beginnen leer. Die Einrichtung fragt Schritt für Schritt
  (Betrieb, Angebot, Räume, Zahlung, Absage). Unter „Einstellungen > Einrichtung / Zurücksetzen" lassen sich alle
  Beispielwerte entfernen oder komplett neu beginnen (die bisherige Datenbank bleibt als Datei erhalten).
- **Nur was Sie abrechnen:** Raummiete, Mindestumsatz, Stundenabrechnung, Sonderöffnungszuschlag, Hotel, No-Show
  und interne Kalkulation sind einzeln abschaltbar und verschwinden dann aus Programm und Vertrag.
- **Ablauf wie ein Konfigurator:** Kunde → Veranstaltung → Gäste → Leistungen → Konditionen → Vertrag → Unterschrift,
  immer mit „Zurück/Weiter".
- **Rechtsdatenbank erweitert und abgeglichen:** 407 statt 121 Rechtsgrundlagen (Vertragsrecht des BGB, AGB-Recht,
  Verbraucherverträge, Miete, Dienst- und Werkvertrag, HGB, ZPO, PAngV, UStG u. a.). 390 davon wurden am 29.11.2026
  mit gesetze-im-internet.de abgeglichen (Paragraf vorhanden, amtliche Überschrift). Das ist ein technischer
  Abgleich, **keine rechtliche Prüfung** – alle Einträge bleiben als „nicht verifiziert" gekennzeichnet.
- **Prüfliste Recht (PDF):** „Einstellungen > Prüfliste Recht" erzeugt eine Liste aller Rechtsgrundlagen und
  Vertragsbausteine zum Abhaken für Sie oder Ihre Anwältin/Ihren Anwalt.

### Neu in 2.1.0
- **Einfacher:** nur noch vier Menüpunkte (Übersicht, Vorgänge, Artikel & Preise, Einstellungen) und vier Schritte
  im Vorgang (Absprache, Leistungen, Vertrag, Unterschrift). Seltenes liegt unter „Einstellungen".
- **Artikel anlegen in einem Fenster:** Bereich antippen, Artikel antippen oder „＋ Neuer Artikel" – auch direkt
  im Vorgang.
- **Ohne Tastatur:** Uhrzeit, Datum, Preise und Mengen werden angetippt (Auswahl bzw. Ziffernblock).
- **Reaktion:** Reiter werden erst bei Bedarf aufgebaut, Touch-Wartezeiten von Windows sind abgeschaltet;
  „Einstellungen > Systemdiagnose" zeigt Grafikbeschleunigung und langsame Aktionen.

### Enthalten
Abspracheassistent mit Standardfragen und eigenen Beratungsregeln, Leistungen und Menükonfigurator mit unverbindlichen
Preisempfehlungen, No-Show-Vorschlag, Kalkulation, Vertragsgenerator mit Regelprüfung, Unterschrift auf dem Display,
PDF mit Prüfwert, E-Mail, Vorgangsakte, Datensicherung.

### Bitte beachten
- Diese EXE wurde automatisch auf Windows gebaut und per Selbsttest geprüft; auf einem Tablet mit Finger und Stift
  sowie mit echtem E-Mail-Versand ist sie noch nicht erprobt.
- Vertragsklauseln und Rechtsdatenbank sind ungeprüfte Entwürfe und ersetzen keine Rechtsberatung.

Anleitungen: `docs/Installationsanleitung.md`, `docs/Bedienungsanleitung.md`.
