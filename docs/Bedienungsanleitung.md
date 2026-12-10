# Bedienungsanleitung

Das Programm wird über `AVTool.exe` gestartet. Es ist ein eigenständiges Windows-Programm mit eigener lokaler
Datenbank – Excel, ein Browser oder ein Server werden nicht benötigt. Alle Schaltflächen sind für Finger und Stift
ausgelegt; überall, wo Text einzugeben ist, blendet „Tastatur" bei Bedarf die Windows-Bildschirmtastatur ein.

## 1. Anmeldung und Rollen

Benutzer wählen, PIN über den Ziffernblock eingeben, „Anmelden".

| Rolle | Darf zusätzlich |
|---|---|
| MA (Mitarbeiter) | Vorgänge bearbeiten, Verträge erzeugen, unauffällige Verträge freigeben, versenden |
| GF (Geschäftsführung) | Verträge mit erhöhtem Risiko (ORANGE) oder Richtlinienverstößen freigeben, Rabatte genehmigen, Katalog, Klauseln, Rechtsdatenbank, Richtlinien pflegen |
| ADMIN | Verträge mit roten Feststellungen freigeben (nur mit Begründung), Benutzer verwalten, Löschkonzept ausführen |

## 2. Dashboard

Zehn Kennzahlen: offene Absprachen, unbestätigte Veranstaltungen, ausstehende Vertragsunterschriften, anstehende
Veranstaltungen, offene Anzahlungen, auslaufende Angebotsfristen, rechtliche Warnmeldungen, unrentable
Veranstaltungen, erwarteter Veranstaltungsumsatz, Vertrags- und Stornorisiken. Kennzahl antippen → zugehörige
Vorgänge erscheinen in der Liste → „Vorgang öffnen".

Linke Leiste: **Neue Absprache**, Übersicht, Vorgänge, **Artikel & Preise**, Einstellungen. Selten Gebrauchtes
(Beratungsregeln, Klauselbibliothek, Rechtsdatenbank, Richtlinien, Systemdiagnose) liegt unter
„Einstellungen > Für Fortgeschrittene". Jede Eingabe wird sofort in der Datenbank gespeichert.

**Eingabe ohne Tastatur:** Uhrzeiten, Datumsangaben, Preise und Mengen werden angetippt – es öffnet sich eine
Auswahl (Stunde/Minuten, Kalender bzw. Ziffernblock). Die Bildschirmtastatur erscheint nur noch bei Textfeldern
wie Name oder Anschrift.

## Einrichtung – von Grund auf

Eine neu installierte Version beginnt **leer**: keine Beispielartikel, keine Beispielräume, keine voreingestellten
Stornostaffeln, Löhne oder Zuschläge. Beim ersten Start führt die **Einrichtung** in sechs Schritten durch alles
Nötige – jede Frage wird angetippt:

1. **Ihr Betrieb** – Name, Anschrift, Vertreter, Bank (erscheint im Vertrag).
2. **Was rechnen Sie ab?** – Speisen, Getränke, Raummiete, Mindestumsatz, Technik/Deko/Personal, Fremdleistungen,
   Hotelzimmer, Abrechnung nach Stunden, Zuschlag außerhalb der Öffnungszeit, No-Show-Gebühr, interne Kalkulation.
   Was nicht angetippt ist, erscheint nirgends im Programm und in keinem Vertrag.
3. **Räume** – Name und höchste Personenzahl.
4. **Zahlung** – Zahlungsziel, Anzahlung, Frist für die verbindliche Personenzahl, Kinderpreise, Korkgeld.
5. **Absage** – keine Pauschalen oder eine eigene Staffel (Tage vorher → Prozent).
6. **Fertig** – Zusammenfassung; danach Artikel anlegen.

Was nicht eingerichtet ist, lässt der Vertrag weg (z. B. ohne Stornostaffel keine Stornoklausel – es gilt dann die
gesetzliche Regelung). Die Einrichtung lässt sich jederzeit wieder öffnen: **Einstellungen > Einrichtung / Zurücksetzen**.

**Zurücksetzen** (dieselbe Kachel) bietet drei Möglichkeiten:
- *Einrichtung öffnen* – nichts wird gelöscht.
- *Beispielwerte entfernen* – löscht Beispielartikel, -räume, -regeln und alle voreingestellten Zahlen; Vorgänge und
  Verträge bleiben. Artikel, die in Vorgängen verwendet werden, werden nur abgeschaltet. Vorher wird gesichert.
- *Komplett neu beginnen* – leere Datenbank; die bisherige bleibt als Datei `avtool_bis_<Datum>.db` im Datenordner.

## 3. Neue Absprache

„Neue Absprache" → Veranstaltungsart, Auftraggeber (neu oder vorhanden) und Art des Auftraggebers wählen →
„Anlegen und öffnen". Der Vorgang erhält automatisch eine Vorgangsnummer (`V-JJJJ-NNNN`).

## 4. Vorgang

Kopfzeile: Vorgangsnummer, Art, Datum, Kunde, Status, Gesamtpreis; rechts **Kundenmodus** und
„Speichern und schließen". Darunter der Ablauf in sieben Schritten – wie bei einem Konfigurator:
**1 Kunde → 2 Veranstaltung → 3 Gäste → 4 Leistungen → 5 Konditionen → 6 Vertrag → 7 Unterschrift**.
Unten rechts steht immer „Zurück" und „Weiter"; der Gesamtpreis oben läuft mit. Rechts – nur intern sichtbar –
„Akte" und (falls eingeschaltet) „Kalkulation".

Wird eine vertragsrelevante Angabe geändert, nachdem bereits eine Vertragsversion existiert, nennt die Anwendung
die betroffenen Vertragsbestandteile.

### Schritt 4 „Speisen & Getränke"

Von oben nach unten, alles zum Antippen:

1. **Begrüßungsgetränk:** „Nein", eines der unter „Artikel & Preise > Begrüßungsgetränke" angelegten Getränke oder
   „Eigene Absprache" (Text, auf Wunsch mit Preis je Person).
2. **Speisen:** *À la carte* (keine Artikelauswahl, nur eine Bemerkung), *Kleines Menü* (Speisen je Zeile eintragen,
   auf Wunsch Preis je Person), *Menü (Pauschale)* (eines Ihrer Menüs), *Buffet* (Basis, Standard oder Premium – jede
   Stufe zeigt, was enthalten ist) oder *Keine Speisen*.
3. **Weitere Leistungen:** Raum, Technik, Getränkepauschalen usw., soweit unter „Was rechne ich ab?" eingeschaltet.

Menüs, Buffets und Begrüßungsgetränke legen Sie unter **Artikel & Preise** in den gleichnamigen Bereichen an:
Name, „Was ist enthalten?", Preis je Person. Je Buffet-Stufe gibt es einen Artikel.

### Weitere Leistungen im Einzelnen (frühere Beschreibung)

Links Kategorien („Schnellwahl" = häufig verwendete Leistungen) und Suche, in der Mitte Kacheln mit
Bezeichnung, Beschreibung, optionalem Bild und Preis (Verbraucher: Bruttopreise; Geschäftskunden: Nettopreise),
rechts die Auswahl mit Mengen und der **laufend aktualisierten Gesamtsumme**.

- Leistung antippen und „Hinzufügen" – oder per **Drag-and-drop** in die Auswahl ziehen (auch Doppeltippen). Die Menge wird
  sinnvoll vorbelegt (je Person → Personenzahl, je Stunde → Dauer).
- „+ / −" ändert die Menge der markierten Position, „Entfernen" löscht sie.
- Ausschluss- und Kombinationsregeln sowie Mindestmengen werden geprüft; Hinweise erscheinen unter dem Katalog.
- Ein „Mindestumsatz" aus dem Katalog wird als Vertragsbedingung übernommen, nicht als Rechnungsposition.
- Im internen Modus zeigt das Feld unten rechts Deckungsbeitrag, Bewertung und – falls nötig – einen Vorschlag
  für Raummiete oder Mindestumsatz.

### Reiter „Kalkulation" (nur intern)

Links die vollständige interne Kalkulation und die Prüfung der Unternehmensrichtlinien
(`[SPERRE]` = verhindert die Standardfreigabe). Rechts die sieben Abrechnungsmodelle mit Vorschlagswerten,
erwartetem Deckungsbeitrag und – nach Antippen – der wirtschaftlichen Begründung.
„Vorschlag übernehmen" trägt Raummiete, Mindestumsatz bzw. Personenpauschale in den Vorgang ein.
„Rabatt genehmigen" dokumentiert die Genehmigung der Geschäftsführung.
Darunter Empfehlungen zu Anzahlung, Verlängerungsgebühr, Personalpauschale und Preisuntergrenzen.

### Reiter „Vertrag"

- Auswahlliste: **Live-Vorschau** (aktueller Stand der Absprache, im Layout des späteren PDF) oder eine gespeicherte Version.
- **Speichern und prüfen**: erzeugt eine neue Vertragsversion mit Prüfwert und startet sofort die Regelprüfung. Nach Unterzeichnung entsteht
  stattdessen automatisch ein **Nachtrag**, der nur die Änderungen enthält.
- **Prüfen**: Regelprüfung; rechts erscheint je Klausel die Ampel. Antippen zeigt Begründung, Rechtsgrundlage,
  Angriffspunkte, Verbesserungsvorschlag, alternative Formulierung, Prüfdatum, Verifizierungsstatus und die
  Erläuterung zur Klausel. „Erläuterung ein/aus" klappt den Bereich ein und aus.
- **Gegenprüfung**: Angriffspunkte aus Sicht der Gegenseite und Verbesserungsvorschläge der zweiten Instanz.
- **Freigeben**: je nach Prüfergebnis und Rolle; bei Risiken ist eine Begründung einzugeben.
- **PDF**, **Vergleichen** (Version gegen Vorgängerversion bzw. gegen den aktuellen Stand).

Ampel: GRÜN = keine Auffälligkeit anhand geprüfter Grundlagen; GELB = Interpretationsspielraum; ORANGE =
erhöhtes Risiko; ROT = potenziell unwirksam/unzulässig; GRAU = Rechtslage nicht ausreichend verifiziert.
Solange die Rechtsgrundlagen in der Rechtsdatenbank nicht als geprüft dokumentiert sind, erscheinen
unauffällige Klauseln GRAU. Die Prüfung ist keine Rechtsberatung.

### Reiter „Vorgangsakte" (nur intern)

Verlauf aller Ereignisse (Telefonate, E-Mails, Notizen, Aushandlungen, Bestätigungen, Preis-/Datenänderungen,
Versionen, Unterschriften, Zahlungen, Stornierung). Neue Einträge über die „+"-Schaltflächen;
„vertragsrelevant" markieren, wenn die Absprache den Vertragsinhalt betrifft.
Rechts: Dokumente des Vorgangs (suchen, öffnen) und Zahlungen („Zahlung als erhalten buchen").
„Stornierung erfassen" dokumentiert den Zugang und berechnet die Pauschale laut vertraglicher Staffel.
„Akte exportieren" schreibt den Verlauf als Textdatei in den Ordner *Absprachen*.

### Reiter „Abschluss"

1. **Vertragsvorschau (PDF) öffnen** – gemeinsam mit dem Kunden lesen.
2. **Bestätigung** des Vertragsinhalts durch den Auftraggeber ankreuzen (wird mit Zeitpunkt protokolliert).
3. **Unterschrift Auftraggeber** – Name prüfen, mit Finger oder Stift im weißen Feld unterschreiben;
   „Löschen und wiederholen" bei Bedarf; „Unterschrift übernehmen".
4. **Unterschrift Unternehmen** – ebenso.
5. **Vertrag abschließen** – erzeugt die finale PDF mit eingebetteten Unterschriften und Signaturprotokoll,
   berechnet den SHA-256-Prüfwert, sperrt die Version, legt die Anzahlungsanforderung an.
6. **Per E-Mail senden** – Vorschau mit Empfänger, Betreff, Text (aus der Vorlage, mit Anrede und Prüfwert),
   Anhang. „Jetzt senden" oder „In Warteschlange legen". Ohne Internetverbindung bleibt die E-Mail in der
   Warteschlange (Dashboard > Versandwarteschlange).

Weitere Schaltflächen: unterzeichnete PDF öffnen, Integrität prüfen (vergleicht Text und PDF mit den
gespeicherten Prüfwerten), Anzahlungsanforderung senden, Erinnerung senden.

Die Unterschrift auf dem Touchscreen ist eine **einfache elektronische Signatur**. Sie ist keine qualifizierte
elektronische Signatur und ersetzt nicht die gesetzliche Schriftform; ihr Beweiswert kann bestritten werden.
Deshalb: Vertragskopie sofort an den Kunden senden, Anzahlung anfordern, bei hohen Auftragswerten zusätzlich
auf Papier unterzeichnen lassen.

## 5. Änderungen nach Vertragsabschluss

Unterzeichnete Versionen können nicht bearbeitet werden. Absprache oder Leistungen ändern → Reiter „Vertrag" >
„Version speichern" → es entsteht ein Nachtrag (nur die geänderten Regelungen) → prüfen, freigeben,
unterzeichnen wie beim Hauptvertrag. Ohne inhaltliche Änderung wird kein Nachtrag erzeugt.

## 6. Stammdaten

- **Artikel & Preise** (linke Leiste): links den Bereich antippen (z. B. Speisen, Getränkepauschalen, Technik),
  rechts einen Artikel antippen, um ihn zu ändern, oder **＋ Neuer Artikel**. Im Fenster genügen Bezeichnung,
  Bereich, Preis (Ziffernblock; wahlweise inkl. MwSt. oder netto), Mehrwertsteuer und „Abrechnung je"
  (Person, Stück, Stunde, Pauschal). Bei Speisen zusätzlich Gang und Kostform. „Weitere Angaben" zeigt eigene
  Kosten und Mindestmenge. Nicht mehr angebotene Artikel werden über den Schalter „Aktiv" abgeschaltet.
  Dasselbe geht direkt im Vorgang: Schritt „2 Leistungen" zeigt (außerhalb des Kundenmodus) an jeder Kachel
  „Ändern" und am Ende die Kachel „＋ Neuer Artikel".
- **Klauselbibliothek**: Speichern erzeugt eine neue Version; alte Versionen bleiben erhalten. Felder
  *Bedingung* und *Ausschluss* steuern die Verwendung, z. B. `KUNDENTYP=B2C;ANZAHLUNG>0`.
  Platzhalter in doppelten geschweiften Klammern, z. B. `{{GESAMTPREIS}}`.
- **Rechtsdatenbank**: Einträge mit Quelle; „Als geprüft dokumentieren" nach eigener Prüfung gegen die amtliche
  Quelle (Rechtsstand angeben); „CSV-Import" für aktualisierte Daten (importierte Einträge sind nicht
  verifiziert). Geprüfte Einträge gelten nach `POL_RECHT_PRUEFINTERVALL_TAGE` wieder als veraltet.
- **Einstellungen**: Firmenstammdaten, Richtlinien, Kalkulation, E-Mail, Pfade, Benutzer, Räume,
  Veranstaltungsarten, E-Mail-Vorlagen, Rechtsprechung, Audit-Protokoll, externe Sicherung, Löschkonzept.

## 7. Datensicherung und Dokumente

- Automatische Sicherung der Datenbank einmal täglich beim Start und nach jedem Vertragsabschluss, zusätzlich über
  „Datensicherung"; Ablage in `Vertragsmanagement\Datensicherungen`, optional zusätzlich im externen Ordner.
- Alle Eingaben werden sofort in der lokalen Datenbank gespeichert; die Absprachemaske beim Reiterwechsel, beim
  Schließen und über „Zwischenspeichern".
- Dokumente liegen je Vorgang in Unterordnern mit der Vorgangsnummer. Finale PDFs sind schreibgeschützt; die
  Begleitdatei `*.sha256.txt` enthält den Prüfwert.

## 8. Platzhalter und Bedingungsvariablen (für die Klauselpflege)

Bedingungsvariablen: `KUNDENTYP` (B2C, B2B, OEFF), `KAUFMANN`, `ART`, `EXKLUSIV`, `PERSONEN`,
`MINDESTPERSONEN`, `MINDESTUMSATZ`, `RAUMMIETE`, `PAUSCHALE_PP`, `ANZAHLUNG`, `SONDEROEFFNUNG`,
`FREMDDIENSTLEISTER`, `EIGENE_SPEISEN`, `MUSIK`, `ABSCHLUSSORT`, `ANRECHNUNG`, `NEBENABSPRACHEN`, `MODELL`,
`TAGE_BIS_EVENT`. Operatoren `= <> > < >= <=`, Verknüpfung mit `;` (UND), Alternativen mit `|`.

Platzhalter: `FIRMA_NAME`, `FIRMA_ANSCHRIFT`, `FIRMA_VERTRETER`, `FIRMA_EMAIL`, `GERICHTSSTAND_ORT`,
`KUNDE_NAME`, `KUNDE_ANSCHRIFT`, `KUNDE_VERTRETER`, `RECHNUNGSANSCHRIFT`, `ANSPRECHPARTNER`, `VORGANGSNR`,
`VERTRAGSTYP`, `VERANSTALTUNGSART`, `DATUM`, `BEGINN`, `ENDE`, `AUFBAU_AB`, `ABBAU_BIS`, `RAUM`, `PERSONEN`,
`MINDESTPERSONEN`, `MELDEFRIST_TAGE`, `TOLERANZ_PROZENT`, `SERVICEFORM`, `RAUMMIETE`, `MINDESTUMSATZ`,
`PAUSCHALE_PP`, `GESAMTPREIS`, `ANZAHLUNG_PROZENT`, `ANZAHLUNG_BETRAG`, `ANZAHLUNG_FAELLIG`,
`ZAHLUNGSZIEL_TAGE`, `STORNO_STAFFEL`, `VERLAENGERUNG_PREIS`, `VERLAENGERUNG_BIS`, `SONDEROEFFNUNG_ZUSCHLAG`,
`KORKGELD`, `NEBENABSPRACHEN`, `SONDERWUENSCHE`, `ANGEBOT_GUELTIG_BIS`. Fehlt ein Pflichtwert, erscheint im
Vertrag `[ANGABE FEHLT: …]` und die Prüfung meldet ROT.

## 9. Neu in der Windows-Fassung

- **Absprache in vier Schritten:** Auftraggeber (privat/geschäftlich), Veranstaltung, Gäste & Verpflegung
  (Personen – auch „circa" –, Vegetarier, Veganer, Kinder, Allergien, Menü oder Buffet, Hotelzimmer),
  Wünsche & Konditionen. Rechts erscheinen laufend die zutreffenden **Regeln & Hinweise**.
- **Beratungsregeln** pflegen Sie unter „Einstellungen > Beratungsregeln": Bereich, Titel, Bedingung (z. B.
  `SERVICEFORM=Buffet;PERSONEN<20`), Art (HINWEIS, PFLICHT, SPERRE) und Text. Eine SPERRE verhindert die normale Freigabe.
- **Menü zusammenstellen:** im Schritt „2 Leistungen" nach Gängen; Kostform (vegetarisch/vegan) ist gekennzeichnet.
- **Unverbindliche Preisempfehlung:** jede Leistung zeigt ihre Empfehlung. Über „Preis" lässt sich je Position ein
  individueller Preis vereinbaren; Abweichungen werden angezeigt, größere Unterschreitungen brauchen eine Genehmigung.
- **No-Show-Gebühr:** das Programm schlägt einen Betrag je nicht erschienener Person vor (Personenpreis abzüglich
  ersparter Aufwendungen). „Übernehmen" nimmt die Regelung in den Vertrag auf.
- **Unterschrift:** druckempfindliche Tinte mit Stift oder Finger; die Unterschrift wird in die PDF eingebettet.

## Zugriff vom iPad oder Handy

1. Am Windows-Gerät: **Einstellungen > Zugriff vom iPad oder Handy > Einschalten**. Fragt Windows nach der Firewall,
   „Private Netzwerke" erlauben.
2. iPad oder Handy mit demselben WLAN verbinden, Kamera öffnen, QR-Code scannen, Link antippen.
3. Das Programm erscheint im Browser. Tipp: in Safari über „Teilen > Zum Home-Bildschirm" ablegen.

Das Programm muss am Windows-Gerät geöffnet bleiben. Der QR-Code enthält einen Zugangscode; mit „Neuer Zugangscode"
werden alle verbundenen Geräte ausgesperrt. Die Verbindung ist nicht verschlüsselt – nur im eigenen,
passwortgeschützten WLAN verwenden. Beide Geräte arbeiten in derselben Sitzung: Der Kundenmodus gilt für beide.

## Wenn das Programm träge wirkt

**Einstellungen > Leistungstest** misst auf dem Gerät Arbeitsspeicher, Geschwindigkeit beim Speichern, Speicherort
der Daten (Cloud-Ordner, USB-Stick und Netzlaufwerke bremsen) und den Energiesparmodus und bietet an, die Daten
auf das Gerät zu verschieben.
