# Datenmodell

Relationale Datenhaltung innerhalb der Arbeitsmappe: je Tabelle ein (im Normalbetrieb ausgeblendetes, geschütztes) Blatt, Zeile 1 = Feldnamen, Spalte 1 = Primärschlüssel. Der Zugriff erfolgt ausschließlich über `modDB`. Diese Datei wird aus `build/schema.py` erzeugt.

## Beziehungen

```
tblKunden 1 ──< tblVorgaenge 1 ──< tblPositionen >── 1 tblKatalog
                     │ 1 ──< tblJournal
                     │ 1 ──< tblZahlungen
                     │ 1 ──< tblVersand
                     │ 1 ──< tblVertraege 1 ──< tblVertragsklauseln (KlauselKey/Version -> tblKlauseln)
                     │                  1 ──< tblPruefung
                     │                  1 ──< tblSignaturen 1 ──< tblSigStriche
                     └ RaumID -> tblRaeume, Veranstaltungsart -> tblEventTypen
tblKlauseln.Rechtsgrundlagen (Liste) -> tblRecht.ID;  tblRechtsprechung.RechtIDs -> tblRecht.ID
```

## tblConfig

Zentrale Konfiguration: Firmenstammdaten, Unternehmensrichtlinien, Kalkulationsparameter, E-Mail, Pfade.

| Feld | Typ |
|---|---|
| Schluessel | Text |
| Wert | Text |
| Gruppe | Text |
| Beschreibung | Text |

## tblBenutzer

Benutzer mit Rolle (ADMIN, GF, MA) und gesalzenem SHA-256-PIN-Hash.

| Feld | Typ |
|---|---|
| ID | Zahl |
| Name | Text |
| Rolle | Text |
| PinSalt | Text |
| PinHash | Text |
| Aktiv | Zahl |

## tblKunden

Auftraggeber/Vertragspartner (B2C, B2B, OEFF).

| Feld | Typ |
|---|---|
| ID | Zahl |
| Typ | Text |
| Kaufmann | Zahl |
| Firma | Text |
| Anrede | Text |
| Vorname | Text |
| Nachname | Text |
| Vertreter | Text |
| Strasse | Text |
| PLZ | Text |
| Ort | Text |
| Email | Text |
| Telefon | Text |
| UStID | Text |
| AngelegtAm | Datum |
| LetzteAktivitaet | Datum |
| Anonymisiert | Zahl |

## tblVorgaenge

Vorgang = Veranstaltung mit allen Absprachen (digitale Vorgangsakte, Schlüssel = Vorgangsnummer V-JJJJ-NNNN).

| Feld | Typ |
|---|---|
| ID | Text |
| KundeID | Zahl |
| Status | Text |
| Veranstaltungsart | Text |
| Vertragstyp | Text |
| Datum | Datum |
| Beginn | Text |
| Ende | Text |
| Personen | Zahl |
| MindestPersonen | Zahl |
| RaumID | Zahl |
| Exklusiv | Zahl |
| Serviceform | Text |
| AufbauAb | Text |
| AbbauBis | Text |
| Technik | Text |
| Personalbedarf | Text |
| Sonderwuensche | Text |
| Dekoration | Text |
| Nebenabsprachen | Text |
| Budget | Zahl |
| ZahlungszielTage | Zahl |
| AnzahlungProzent | Zahl |
| AnzahlungFaellig | Datum |
| Abrechnungsmodell | Zahl |
| Mindestumsatz | Zahl |
| Anrechnung | Zahl |
| RabattProzent | Zahl |
| RabattGenehmigtVon | Text |
| Sonderoeffnung | Zahl |
| Fremddienstleister | Zahl |
| EigeneSpeisen | Zahl |
| Musik | Zahl |
| Abschlussort | Text |
| AngebotGueltigBis | Datum |
| Ansprechpartner | Text |
| RechnungName | Text |
| RechnungStrasse | Text |
| RechnungPLZ | Text |
| RechnungOrt | Text |
| AngelegtVon | Text |
| AngelegtAm | Datum |
| GeaendertAm | Datum |

## tblPositionen

Gewählte Leistungen eines Vorgangs (Preis- und Kostensnapshot aus dem Katalog).

| Feld | Typ |
|---|---|
| ID | Zahl |
| VorgangID | Text |
| LeistungID | Zahl |
| Kategorie | Text |
| Bezeichnung | Text |
| Menge | Zahl |
| Einheit | Text |
| EinzelNetto | Zahl |
| UStSatz | Zahl |
| SelbstkostenEinheit | Zahl |
| Hinweis | Text |

## tblKatalog

Leistungskatalog mit Preisen, Kosten, Regeln und zugehörigen Klauselthemen.

| Feld | Typ |
|---|---|
| ID | Zahl |
| Kategorie | Text |
| Bezeichnung | Text |
| Beschreibung | Text |
| Einkaufskosten | Zahl |
| Selbstkosten | Zahl |
| NettoVK | Zahl |
| UStSatz | Zahl |
| BruttoVK | Zahl |
| Einheit | Text |
| Mindestmenge | Zahl |
| Zeitabhaengig | Zahl |
| Mindestmarge | Zahl |
| Klauseln | Text |
| Stornobedingungen | Text |
| Kombinationsregeln | Text |
| Ausschlussregeln | Text |
| Bild | Text |
| Schnellwahl | Zahl |
| Aktiv | Zahl |

## tblRaeume

Räume mit Kapazität und Alternativumsatz je Wochentagsgruppe.

| Feld | Typ |
|---|---|
| ID | Zahl |
| Name | Text |
| KapazitaetMax | Zahl |
| AltUmsatzMoDo | Zahl |
| AltUmsatzFrSa | Zahl |
| AltUmsatzSo | Zahl |
| GrundmieteStunde | Zahl |
| Beschreibung | Text |
| Aktiv | Zahl |

## tblEventTypen

Veranstaltungsarten: Vertragstyp, Standard-Serviceform, sichtbare Feldgruppen der Maske.

| Feld | Typ |
|---|---|
| Art | Text |
| Vertragstyp | Text |
| Serviceform | Text |
| Gruppen | Text |
| Hinweis | Text |

## tblKlauseln

Versionierte Klauselbibliothek mit Anwendungsbedingung, Ausschlussregel, Zielgruppe, Rechtsgrundlagen, Prüfstatus.

| Feld | Typ |
|---|---|
| ID | Zahl |
| KlauselKey | Text |
| Version | Zahl |
| Thema | Text |
| Titel | Text |
| Text | Text |
| Bedingung | Text |
| Ausschluss | Text |
| Zielgruppe | Text |
| Rechtsgrundlagen | Text |
| Sort | Zahl |
| Pruefstatus | Text |
| Erlaeuterung | Text |
| GueltigAb | Datum |
| Aktiv | Zahl |
| GeaendertVon | Text |

## tblRecht

Rechtsdatenbank (Norm, Quelle, Stand, Verifizierungsstatus).

| Feld | Typ |
|---|---|
| ID | Text |
| Gesetz | Text |
| Paragraf | Text |
| Absatz | Text |
| Rechtsgebiet | Text |
| Kurzinhalt | Text |
| Anwendungsbereich | Text |
| Quelle | Text |
| Stand | Text |
| LetztePruefung | Datum |
| Verifiziert | Text |
| Rechtsprechung | Text |
| GeprueftVon | Text |

## tblRechtsprechung

Rechtsprechung (bei Auslieferung leer – nur mit überprüfbarer Fundstelle erfassen).

| Feld | Typ |
|---|---|
| ID | Zahl |
| Gericht | Text |
| Datum | Datum |
| Aktenzeichen | Text |
| Fundstelle | Text |
| Leitsatz | Text |
| Quelle | Text |
| Verifiziert | Text |
| RechtIDs | Text |

## tblVertraege

Vertragsversionen (Entwurf, Vertrag, Nachtrag) mit Status, Prüfwerten, Signaturdaten, Sperre.

| Feld | Typ |
|---|---|
| ID | Zahl |
| VorgangID | Text |
| Version | Zahl |
| Art | Text |
| Status | Text |
| ErstelltAm | Datum |
| ErstelltVon | Text |
| TextHash | Text |
| PdfPfad | Text |
| PdfHash | Text |
| Gesperrt | Zahl |
| FreigabeVon | Text |
| FreigabeAm | Datum |
| FreigabeHinweis | Text |
| Bestaetigt | Zahl |
| SigKundeName | Text |
| SigKundeAm | Text |
| SigFirmaName | Text |
| SigFirmaAm | Text |
| Signaturart | Text |
| AbgeschlossenAm | Text |
| BasisVertragID | Zahl |
| Kundentyp | Text |

## tblVertragsklauseln

Befüllte Klauseln je Vertragsversion (vollständiger, unveränderlicher Stand).

| Feld | Typ |
|---|---|
| ID | Zahl |
| VertragID | Zahl |
| Nr | Zahl |
| KlauselKey | Text |
| KlauselVersion | Zahl |
| Thema | Text |
| Titel | Text |
| Text | Text |
| Individuell | Zahl |
| Rechtsgrundlagen | Text |

## tblPruefung

Feststellungen der Regelprüfung, Gegenprüfung und Verbesserungsinstanz je Vertragsversion.

| Feld | Typ |
|---|---|
| ID | Zahl |
| VertragID | Zahl |
| KlauselNr | Zahl |
| Titel | Text |
| Instanz | Text |
| Stufe | Text |
| Begruendung | Text |
| Rechtsgrundlage | Text |
| Angriffspunkte | Text |
| Vorschlag | Text |
| Alternative | Text |
| Pruefdatum | Datum |
| Verifizierung | Text |

## tblJournal

Verlauf der Vorgangsakte (Telefonate, E-Mails, Notizen, Aushandlungen, Änderungen, Unterschriften).

| Feld | Typ |
|---|---|
| ID | Zahl |
| VorgangID | Text |
| Zeit | Text |
| Typ | Text |
| Betreff | Text |
| Inhalt | Text |
| Benutzer | Text |
| Vertragsrelevant | Zahl |

## tblZahlungen

Anzahlungen und sonstige Zahlungsanforderungen.

| Feld | Typ |
|---|---|
| ID | Zahl |
| VorgangID | Text |
| Art | Text |
| Betrag | Zahl |
| FaelligAm | Datum |
| ErhaltenAm | Datum |
| Status | Text |
| Hinweis | Text |

## tblVersand

Lokale E-Mail-Warteschlange und Versandhistorie.

| Feld | Typ |
|---|---|
| ID | Zahl |
| VorgangID | Text |
| VertragID | Zahl |
| An | Text |
| Kopie | Text |
| Betreff | Text |
| Text | Text |
| Anhang | Text |
| Status | Text |
| ErstelltAm | Text |
| GesendetAm | Text |
| Fehler | Text |
| Versuche | Zahl |
| Weg | Text |

## tblSignaturen

Erfasste Unterschriften (Rolle, Name, Zeitpunkt) je Vertragsversion.

| Feld | Typ |
|---|---|
| ID | Zahl |
| VertragID | Zahl |
| Rolle | Text |
| Name | Text |
| Zeit | Text |
| Breite | Zahl |
| Hoehe | Zahl |
| Benutzer | Text |

## tblSigStriche

Strichfolgen der Unterschriften (Koordinaten).

| Feld | Typ |
|---|---|
| ID | Zahl |
| SignaturID | Zahl |
| Nr | Zahl |
| Punkte | Text |

## tblVorlagen

E-Mail-Vorlagen mit Platzhaltern.

| Feld | Typ |
|---|---|
| Schluessel | Text |
| Betreff | Text |
| Text | Text |
| Beschreibung | Text |

## tblAudit

Revisionsprotokoll mit Hash-Verkettung.

| Feld | Typ |
|---|---|
| ID | Zahl |
| Zeit | Text |
| Benutzer | Text |
| Aktion | Text |
| Objekt | Text |
| ObjektID | Text |
| Details | Text |
| VorHash | Text |
| Hash | Text |
