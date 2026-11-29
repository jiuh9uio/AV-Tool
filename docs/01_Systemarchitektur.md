# Systemarchitektur, Geschäftslogik und Sicherheitskonzept

## 1. Zielbild

Eigenständige, lokal ausführbare Excel-Anwendung (`AVTool.xlsm`, VBA) zur Verwaltung von Absprachen,
Veranstaltungen, Angeboten und Verträgen in Hotellerie und Gastronomie. Kein Server, kein Hosting, keine
externe Datenbank; alle Kernprozesse laufen offline. Excel dient als Datenbasis und Laufzeitumgebung, die
Bedienung erfolgt ausschließlich über touch-optimierte Formulare (Zielgerät: Dell Latitude 7212 Rugged,
Querformat).

## 2. Module und Abhängigkeiten

| Modul (Auftrag) | VBA-Modul | Aufgabe |
|---|---|---|
| Agreement Engine | `modAgreement` | Kunden, Vorgänge, Journal (Vorgangsakte), Zahlungen, Stornierung, Dashboard-Kennzahlen, Löschkonzept |
| Catalog Engine | `modCatalog` | Leistungskatalog, Positionen, Kombinations-/Ausschlussregeln, Summen |
| Pricing Engine | `modPricing`, `modPolicy` | Wirtschaftlichkeitsrechnung, 7 Abrechnungsmodelle, Empfehlungen; Unternehmensrichtlinien |
| Contract Engine | `modContract` | Klauselauswahl, Platzhalter, Versionen, Nachträge, Versionsvergleich, Freigabe, Sperre |
| Legal Knowledge Base | `modLegalKB` | Rechtsdatenbank, Verifizierungsstatus, Veraltungsprüfung, CSV-Import |
| Legal Validation Engine | `modLegalCheck` | Regelprüfung je Klausel und auf Vertragsebene, Ampelbewertung |
| Adversarial Review Engine | `modAdversarial` | Gegenprüfung (Instanz 1) und Verbesserungsvorschläge (Instanz 2) |
| Document Engine | `modDocument`, `modSignature`, `modMail` | Ordnerstruktur, Rendern, PDF, Unterschrift, SHA-256, E-Mail-Warteschlange |
| Audit Engine | `modAudit` | Änderungsprotokoll mit Hash-Verkettung |
| Querschnitt | `modDB`, `modUtil`, `modSHA256`, `modSecurity`, `modBackup`, `modWinApi`, `clsDict` | Datenzugriff, Formatierung, Kryptografie, Rollen, Sicherung, Windows-API |
| Oberfläche | `modUI`, `clsCtl`, `modScrMain`, `modScrVorgang`, `modScrStamm`, `modScrDialog`, `frmHost` | Formulare (zur Laufzeit erzeugt), Ereignisverteilung |
| Start/Test | `ThisWorkbook`, `modInstall`, `modTests` | Autostart, Ersteinrichtung, automatisierte Tests |

Abhängigkeitsrichtung (oben nutzt unten, nie umgekehrt):

```
Oberfläche (modScr*, modUI, clsCtl, frmHost)
        │  ruft ausschließlich Engine-Funktionen auf, enthält keine Geschäftslogik
        ▼
modAdversarial ─► modLegalCheck ─► modLegalKB
        │               │
        ▼               ▼
modDocument ─► modSignature, modMail ─► modContract ─► modPolicy ─► modPricing ─► modCatalog ─► modAgreement
                                                                                                   │
                                                                                                   ▼
                                                              modAudit, modSecurity ─► modDB, modSHA256, modUtil, clsDict
```

(`modAgreement` ruft für Kennzahlen lesend `modContract`, `modPricing` und `modLegalCheck` auf; schreibende
Abhängigkeiten verlaufen nur nach unten.)

**„API"** der Module sind ihre `Public`-Funktionen; die Oberfläche und die Tests benutzen ausschließlich diese.
Beispiele: `modAgreement.NewVorgang`, `modCatalog.AddPosition`, `modPricing.Calculate/Suggestions`,
`modContract.CreateDraft/Approve/MarkSigned`, `modLegalCheck.Run`, `modAdversarial.Run`,
`modDocument.ExportPdf/FinalizeSigned`, `modMail.Enqueue/SendQueued`.

## 3. Kernprozess

1. **Absprache** (`modScrVorgang`, Reiter Absprache) → `modAgreement.SaveVorgang` – erkennt Änderungen
   vertragsrelevanter Felder, protokolliert sie und meldet die betroffenen Vertragsbestandteile
   (`modContract.ChangeImpact`).
2. **Leistungsauswahl** (Beratungskatalog) → `modCatalog.AddPosition` – Regeln, Mindestmengen, Live-Summen.
3. **Kalkulation** → `modPricing.Calculate` (Deckungsbeitrag I–III, Opportunitätskosten, Stornorisiko),
   `Suggestions` (7 Modelle mit Begründung und erwartetem Deckungsbeitrag), `modPolicy.Check`.
4. **Vertragsentwurf** → `modContract.GenerateVirtual` (Live-Vorschau) / `CreateDraft` (gespeicherte Version
   mit Text-Prüfwert).
5. **Prüfung** → `modLegalCheck.Run` (Ampel je Klausel) und `modAdversarial.Run` (Gegenprüfung).
6. **Freigabe** → `modContract.Approve` (rollenabhängig, Begründungspflicht bei Risiken/Richtlinienverstößen).
7. **Abschluss** → Bestätigung, Unterschriften (`modSignature`), `modDocument.FinalizeSigned`
   (finale PDF, SHA-256, Sperre), Anzahlungsanforderung, E-Mail (`modMail`).
8. **Änderungen nach Abschluss** → neue Version = **Nachtrag** (nur Differenzen), unterzeichnete Version bleibt
   unverändert.

## 4. Trennung deterministischer Regeln von Formulierungen

- Preise, Summen, Kalkulation, Klauselauswahl, Prüfregeln und Freigaberegeln sind **deterministischer VBA-Code**
  mit Parametern aus `tblConfig`.
- Vertragstexte stammen ausschließlich aus der **Klauselbibliothek** (`tblKlauseln`); der Generator ersetzt nur
  Platzhalter durch Daten des Vorgangs. Es wird kein Text frei generiert.
- Eine KI-Anbindung ist **nicht implementiert** und für keine Funktion erforderlich (siehe
  `03_Machbarkeit_und_offene_Punkte.md`). Sollte sie später ergänzt werden, darf sie nur Formulierungsvorschläge
  für die Klauselbibliothek liefern, die wie jede Klauseländerung als neue Version mit Status
  `ENTWURF_UNGEPRUEFT` gespeichert und geprüft werden; Preise, Rechtsgrundlagen und Vertragsbedingungen kann sie
  nicht ändern.

## 5. Kalkulationslogik (Kurzfassung)

```
Umsatz netto (nach Rabatt)
– Wareneinsatz/Selbstkosten der Positionen                      = Deckungsbeitrag I
– Personal (Service/Küche nach Gästezahl, Serviceform, Dauer + Vor-/Nachbereitung)
– Reinigung (pauschal + je Person) – Energie (Belegungsstunden) – Sonderöffnung = Deckungsbeitrag II
– entgangener Deckungsbeitrag aus Alternativgeschäft
  (Alternativumsatz Raum/Wochentag × Saisonfaktor × Belegungsanteil × DB-Quote; bei Exklusivnutzung alle Räume)
– Stornorisiko (Erwartungswert, abhängig von Kundentyp, Vorlauf, Anzahlung) = Ergebnis (DB III)
```

Zielgröße ist `POL_MIN_DB_PROZENT`. Der Fehlbetrag X zum Ziel ergibt sich aus
`X = (q·U − DB III) / (1 − q)`. Daraus leiten sich die Modelle ab: feste Raummiete, Mindestumsatz
(`F / (Rohmarge − q)`), Kombination, Personenpauschale (Vollkosten/(1−q)/Mindestpersonen), zeitabhängige Miete,
umsatzabhängige Anrechnung, individuelle Mischkalkulation. Stornorisiko und Opportunitätskosten sind
**Heuristiken** mit konfigurierbaren Parametern, keine statistisch geeichten Modelle.

## 6. Juristische Prüfung (Kurzfassung)

- Unterscheidung **B2C / B2B / öffentliche Einrichtung** (Kundentyp der Vertragsversion) und Kaufmannseigenschaft.
- **Individualvereinbarungen**: Nebenabsprachen werden als individuell gekennzeichnet; ohne dokumentierte
  Aushandlung (Journal-Typ „Aushandlung") ergibt die Prüfung ORANGE – die bloße Bezeichnung genügt nicht.
- Regeln u. a.: offene Pflichtangaben, Schadenspauschalen (Gegenbeweis, Höhe, ersparte Aufwendungen),
  Vertragsstrafe, Haftungsausschluss, Beweislast/Fiktionen, Gerichtsstand, Verzugszinsen, Formklauseln,
  Aufrechnung, Preisanpassung, überraschende Entgeltklauseln, Transparenz, Ersetzungsklausel, einseitiges
  Lösungsrecht; auf Vertragsebene Vollständigkeit, Widersprüche, Zahlungsbedingungen, Verbraucherschutz
  (Widerruf, Preisangaben), Vertretung, Aktualität, Form/Signatur.
- **GRÜN** setzt voraus, dass die verknüpften Rechtsgrundlagen manuell verifiziert und nicht veraltet sind;
  sonst **GRAU**. Im Auslieferungszustand ist keine Rechtsgrundlage verifiziert.
- Die Prüfung ist eine heuristische Regelprüfung (Schlüsselbegriffe, Kennzahlen). Sie ersetzt **keine**
  anwaltliche Prüfung; jeder Bericht trägt diesen Hinweis.

## 7. Sicherheitskonzept

| Thema | Umsetzung | Grenzen / Empfehlung |
|---|---|---|
| Rollen | ADMIN, GF, MA; Berechtigungsmatrix in `modSecurity.Can`; Kundenmodus als zusätzliche Sperre (Verlassen nur mit PIN) | Schutz wirkt innerhalb der Anwendung. Wer Makros deaktiviert oder den VBA-Editor öffnet, umgeht ihn. |
| Anmeldung | PIN, gesalzener SHA-256-Hash in `tblBenutzer` | PIN ist kein starkes Kennwort. Windows-Benutzerkonto mit Kennwort/Hello verwenden. |
| Datentabellen | `xlSheetVeryHidden`, Blattschutz (`UserInterfaceOnly`) | Blattschutz ist kein Sicherheitsmerkmal, nur Schutz vor versehentlicher Änderung. |
| Vertraulichkeit ruhender Daten | nicht durch die Anwendung | **Erforderlich:** BitLocker auf dem Tablet; zusätzlich Excel-Dateikennwort („Kennwort zum Öffnen", AES) empfohlen. |
| Unveränderlichkeit unterzeichneter Verträge | Sperrkennzeichen, alle Schreibfunktionen prüfen `AssertEditable`; PDF schreibgeschützt; SHA-256 von Text und PDF | Referenzwert liegt lokal. Belastbar wird der Nachweis durch externe Aufbewahrung (E-Mail an Kunden mit Prüfwert, `.sha256.txt`, externe Sicherung). |
| Änderungsprotokoll | `tblAudit` mit Hash-Verkettung, Prüffunktion | Erkennt nachträgliche Änderungen einzelner Einträge; ein vollständiger Neuaufbau der Kette durch einen Angreifer mit Vollzugriff ist nicht verhinderbar. |
| Zugangsdaten | SMTP-Passwort ausschließlich in der Windows-Anmeldeinformationsverwaltung (`CredWriteW`/`CredReadW`) | Outlook-Weg benötigt kein gespeichertes Passwort. |
| Datensicherung | tägliche automatische Kopie + manuell, optional externer Datenträger, Aufbewahrung der letzten n Sicherungen | Externe Sicherung regelmäßig durchführen und Datenträger getrennt aufbewahren (verschlüsselt). |
| Löschkonzept | Anonymisierung von Kunden nach Ablauf der konfigurierten Aufbewahrungsfrist (nur ADMIN, protokolliert) | Dokumente im Dateisystem und ältere Sicherungen müssen organisatorisch gelöscht werden. Frist mit Steuerberater abstimmen. |
| Makrosicherheit | Datei in vertrauenswürdigem Speicherort ablegen; VBA-Projekt digital signieren (empfohlen) | Signaturzertifikat ist nicht Bestandteil der Lieferung. |

## 8. Build und Tests

- Quelle der Wahrheit: `src/vba/*.bas|*.cls`, `src/data/*.json`, `build/schema.py`, `build/seed.py`.
- `python3 build/build_xlsm.py` erzeugt `dist/AVTool.xlsm` ohne Excel (eigener MS-OVBA/CFB-Writer).
- `build/Build-AVTool.ps1` erzeugt die Datei unter Windows mit Excel (inkl. `frmHost`, Kompilierung, optional Tests).
- `tests/run_tests.sh`: statische Prüfung (`lint_vba.py`), Lauf von `modTests.RunAllTests` in LibreOffice.
