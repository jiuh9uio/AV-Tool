# Machbarkeit mit Excel/VBA, Zusatzkomponenten, nicht implementierte und nicht getestete Funktionen

Dieses Dokument ist bewusst nüchtern gehalten. Es benennt, was mit Excel und VBA zuverlässig umsetzbar ist, was
eine Windows-Komponente benötigt, was **nicht** implementiert ist und was **nicht** unter realen Bedingungen
getestet werden konnte.

## 1. Wichtigster Vorbehalt: Teststand

Die Entwicklung erfolgte in einer Linux-Umgebung **ohne Microsoft Excel und ohne Windows**.

| Geprüft | Wie | Aussagekraft |
|---|---|---|
| Geschäftslogik (alle Engines, 156 Testfälle inkl. 37 juristischer Testfälle) | Ausführung des VBA-Codes der erzeugten `AVTool.xlsm` in LibreOffice 24.2 (VBA-Kompatibilitätsmodus) | hoch für Logik und Rechenergebnisse; LibreOffice ist aber nicht Excel |
| Syntax aller Module | LibreOffice-Compiler je Modul (`tests/lo_compile_check.py`) | mittel – LibreOffice ist toleranter als Excel |
| Excel-spezifische Kompilierregeln (reservierte Wörter, nicht deklarierte Variablen, Argumentanzahl, doppelte Deklarationen, For-Each-Typen) | eigener statischer Prüfer `tests/lint_vba.py` | mittel – deckt typische, nicht alle Compilerfehler ab |
| Dateiformat der XLSM | gelesen von `olevba` und LibreOffice | mittel – das Öffnen in Excel selbst wurde **nicht** geprüft |
| Layout des Vertragsdokuments | Rendering in LibreOffice (Beispiel in `docs/beispiele/`) | orientierend |

**Nicht geprüft (weil nur unter Windows/Excel möglich):** Öffnen der Datei in Excel, Kompilierung durch den
Excel-Compiler, sämtliche Formulare (UserForms), Touch-/Stiftbedienung, Unterschriftserfassung, PDF-Export über
Excel, E-Mail-Versand (Outlook/SMTP), Windows-Anmeldeinformationsverwaltung, Bildschirmtastatur,
Blattschutz/Ausblenden, automatische Sicherung, Verhalten auf dem Dell Latitude 7212.

**Konsequenz:** Vor dem produktiven Einsatz ist eine Abnahme unter Excel für Windows zwingend. Am schnellsten:
`build\Build-AVTool.ps1 -EnableVbomAccess -RunTests` – das Skript baut die Datei mit Excel, kompiliert das
Projekt und führt die 156 Tests in Excel aus. Mit Kompilierfehlern oder Korrekturbedarf in den ungetesteten
Teilen (insbesondere Oberfläche und Windows-API) ist beim ersten Lauf zu rechnen.

## 2. Machbarkeitsbewertung der Anforderungen

| Anforderung | Umsetzung | Bewertung |
|---|---|---|
| Lokale Datenhaltung, offline, kein Server | Tabellenblätter als relationale Tabellen | zuverlässig; geeignet für einen Arbeitsplatz und einige tausend Vorgänge. Kein Mehrbenutzerbetrieb (Excel-Datei = Einzelplatz). |
| Oberfläche wie Verwaltungssoftware | UserForms, vollflächig, zur Laufzeit erzeugt | machbar; optisch schlichter als native Software. MSForms ist nicht DPI-/Touch-optimiert – große Bedienelemente gleichen das aus. |
| Drag-and-drop-Leistungsauswahl | **nicht implementiert** | MSForms-Drag-and-drop ist mit Finger/Stift unzuverlässig; umgesetzt ist Antippen („+ Hinzufügen"), Mengenschaltflächen, Schnellwahl, Suche. |
| Bilder im Beratungskatalog | Bildpfad je Leistung, Anzeige in der Kachel | implementiert, ungetestet; unterstützt die von `LoadPicture` gelesenen Formate (BMP, JPG, GIF – kein PNG). |
| PDF-Export, Briefpapier | Excel `ExportAsFixedFormat`, Logo, Kopf-/Fußzeile | zuverlässige Excel-Standardfunktion (ab Excel 2010); benötigt einen installierten Druckertreiber (z. B. „Microsoft Print to PDF") für das Seitenlayout. |
| Unterschrift auf Touchscreen | Maus-/Touch-Ereignisse eines Image-Steuerelements, Live-Zeichnung per GDI, Speicherung als Koordinaten, Einbettung als Vektorform | machbar, aber der am wenigsten abgesicherte Teil: Live-Zeichnung (GDI auf das Formularfenster) und Abtastrate müssen am Gerät geprüft werden. Fällt die Live-Zeichnung aus, werden die Striche trotzdem aufgezeichnet und in das Dokument eingebettet. |
| SHA-256 | reine VBA-Implementierung (Testvektoren bestanden) | zuverlässig; für PDF-Dateien üblicher Größe Sekundenbruchteile bis wenige Sekunden. |
| E-Mail über Outlook | Outlook-Automatisierung (späte Bindung) | zuverlässig, wenn klassisches Outlook installiert ist; „neues Outlook" unterstützt keine COM-Automatisierung. Sicherheitsabfragen von Outlook sind möglich. |
| E-Mail über SMTP | `CDO.Message` (Windows-Bordmittel), SSL/TLS implizit (Port 465), Benutzer/Passwort | funktioniert mit Anbietern, die SMTP-AUTH mit Passwort/App-Passwort erlauben. STARTTLS (Port 587) wird von CDO je nach Windows-Version nicht zuverlässig unterstützt. |
| OAuth 2.0 | **nicht implementiert** | mit reinem VBA nicht sinnvoll umsetzbar. Für Microsoft 365/Google: Versandweg Outlook verwenden (Outlook übernimmt die moderne Authentifizierung). |
| Sichere Passwortablage | Windows-Anmeldeinformationsverwaltung über `advapi32` | Standard-API; ungetestet. |
| Rollen und Rechte | anwendungsinterne Berechtigungsmatrix | funktional, aber kein starker Schutz (siehe Sicherheitskonzept). |
| Automatische Zwischenspeicherung | Speichern nach Arbeitsschritten (höchstens alle 3 Minuten) und beim Schließen | zuverlässig. |
| Automatische Erinnerungen | Dashboard-Kennzahlen (Fristen, offene Unterschriften/Anzahlungen) und Erinnerungs-E-Mail per Schaltfläche | **kein** zeitgesteuerter Hintergrundversand: Excel läuft nicht im Hintergrund. |
| Elektronische Signatur | einfache elektronische Signatur (EES) | fortgeschrittene/qualifizierte Signaturen erfordern einen Vertrauensdiensteanbieter – **nicht implementiert**. |
| Online-Abgleich der Rechtsdatenbank | **nicht implementiert** | offene Integrationsanforderung (siehe 4). Manuelle Prüfung/CSV-Import sind implementiert. |
| KI-Anbindung | **nicht implementiert**, nicht erforderlich | optionale Erweiterung, siehe 4. |

## 3. Zusatzkomponenten

Für die Kernprozesse wird **keine** zusätzlich zu installierende Komponente benötigt. Verwendet werden
ausschließlich Bestandteile von Windows und Microsoft 365/Office:

| Komponente | Zweck | Erforderlich? |
|---|---|---|
| Microsoft Excel für Windows (2016 oder neuer, 32 oder 64 Bit) | Laufzeitumgebung | ja |
| Microsoft Forms 2.0 (FM20.DLL, Teil von Office) | Formulare | ja (mit Office installiert) |
| Druckertreiber, z. B. „Microsoft Print to PDF" (Windows) | Seitenlayout für PDF | ja (Windows-Standard) |
| Microsoft Outlook (klassisch) | E-Mail-Versandweg OUTLOOK | nur für diesen Versandweg |
| CDO für Windows (`cdosys.dll`, Windows-Bestandteil) | E-Mail-Versandweg SMTP | nur für diesen Versandweg |
| Windows-Anmeldeinformationsverwaltung | SMTP-Passwort | nur für SMTP |
| Windows PowerShell | optionaler Build mit `Build-AVTool.ps1` | optional |
| Python 3 mit `openpyxl` | Build ohne Excel (`build_xlsm.py`), Entwicklung | optional (nur Entwicklung) |

Einmalige Besonderheit der ohne Excel erzeugten Datei: Das Formular `frmHost` wird beim ersten Start per VBA
angelegt; dazu muss einmalig „Zugriff auf das VBA-Projektobjektmodell vertrauen" aktiviert sein
(Installationsanleitung). Der PowerShell-Build erzeugt eine Datei, die das nicht benötigt.

## 4. Offene Integrationsanforderungen

| Nr. | Anforderung | Stand | Was fehlt |
|---|---|---|---|
| I-1 | Verifizierte Rechtsdatenbank | Erstbefüllung mit 121 Normverweisen, **alle `NICHT_VERIFIZIERT`**, keine Normtexte (nur eigene Kurzbeschreibungen), Quellen-URLs nach Muster gebildet und nicht abgerufen | Prüfung jedes Eintrags gegen die amtliche Quelle durch eine fachkundige Person und Dokumentation in der Anwendung. |
| I-2 | Rechtsprechung | Tabelle und Pflege vorhanden, **bewusst leer** (keine Aktenzeichen aus dem Gedächtnis) | Erfassung einschlägiger Entscheidungen mit überprüfbarer Fundstelle durch eine Rechtsanwältin/einen Rechtsanwalt. |
| I-3 | Anwaltliche Prüfung der Klauselbibliothek und der Prüfregeln | 48 Klauseln, **alle `ENTWURF_UNGEPRUEFT`**; die Prüfregeln in `modLegalCheck`/`modAdversarial` (einschließlich der dort genannten Normzitate) sind im VBA-Code hinterlegt und ebenfalls ungeprüft | Prüfung und Freigabe der Texte und Regeln; Anpassung an Betrieb, Bundesland und aktuelle Rechtslage. |
| I-4 | Online-Abgleich mit Rechtsquellen | nicht implementiert | Schnittstelle zu einer überprüfbaren Quelle (z. B. amtliche Gesetzesportale); Konzept für Änderungsdienst. |
| I-5 | KI-Schnittstelle (optional) | nicht implementiert | Anbieterwahl, Datenschutzprüfung (Auftragsverarbeitung), technische Anbindung; nur für Formulierungsvorschläge. |
| I-6 | Fortgeschrittene/qualifizierte elektronische Signatur | nicht implementiert | Anbindung eines qualifizierten Vertrauensdiensteanbieters. |
| I-7 | OAuth 2.0 für SMTP | nicht implementiert | Zusatzkomponente außerhalb von VBA oder Nutzung von Outlook. |
| I-8 | Steuerliche Parameter | Steuersätze als Konfiguration (Speisen 7 %, sonst 19 %) – **Rechtsstand nicht verifiziert**; Pauschalen mit Speisen- und Getränkeanteil werden mit einem einheitlichen Satz geführt | Abstimmung mit dem Steuerberater (Aufteilung von Pauschalen, Raumvermietung, Kleinbetragsregelungen). |
| I-9 | Digitale Code-Signatur des VBA-Projekts | nicht enthalten | Zertifikat des Unternehmens. |
| I-10 | Datenschutzinformation nach Art. 13 DSGVO | Vertragsklausel verweist auf gesonderte Information | Erstellung des betrieblichen Dokuments, Verzeichnis von Verarbeitungstätigkeiten. |

## 5. Bekannte Einschränkungen

- Einzelplatzanwendung; gleichzeitige Bearbeitung durch mehrere Personen ist nicht vorgesehen.
- Die Datei darf nicht aus einem OneDrive-/SharePoint-synchronisierten Ordner betrieben werden, sofern kein
  lokaler Basisordner (`PFAD_BASIS`) eingetragen ist.
- Datentabellen sind einfache Blätter ohne Excel-„Als Tabelle formatieren"-Objekte (bewusst, wegen robuster
  Schreibzugriffe und Testbarkeit).
- Die Regelprüfung arbeitet mit Schlüsselbegriffen; ungewöhnlich formulierte unzulässige Klauseln können
  unerkannt bleiben, zulässige können fälschlich markiert werden.
- Opportunitätskosten und Stornorisiko sind parametrisierte Heuristiken.
- Zeitabhängige Raummiete (Modell 5) wird als Gesamtbetrag der vereinbarten Belegungszeit übernommen;
  Verlängerungen laufen über die Position „Verlängerungsstunde".
- E-Mail-Status „GESENDET" dokumentiert die Übergabe an Outlook bzw. den SMTP-Server, nicht den Zugang.
- Seitenumbrüche im PDF setzt Excel automatisch; die Anlage beginnt nicht zwingend auf einer neuen Seite.
