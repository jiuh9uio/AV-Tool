Option Explicit
' Oberflaeche: generischer Stammdaten-Editor (Katalog, Klauselbibliothek, Rechtsdatenbank, Richtlinien,
' Benutzer, Raeume, Vorlagen, Audit-Protokoll) und Einstellungsmenue.

Private Const LANGE_FELDER As String = "Text|Beschreibung|Kurzinhalt|Anwendungsbereich|Erlaeuterung|Inhalt|Details|Leitsatz|Hinweis|Stornobedingungen|Rechtsprechung"
Private Const ZAHL_FELDER As String = "Einkaufskosten|Selbstkosten|NettoVK|UStSatz|Mindestmenge|Zeitabhaengig|Mindestmarge|Schnellwahl|Aktiv|Sort|KapazitaetMax|AltUmsatzMoDo|AltUmsatzFrSa|AltUmsatzSo|GrundmieteStunde"
Private Const GESPERRT As String = "PinSalt|PinHash|Hash|VorHash|Verifiziert|LetztePruefung|GeprueftVon|BruttoVK|Version|GueltigAb|GeaendertVon|Pruefstatus"

Public Sub OpenTable(ByVal tbl As String, ByVal titel As String, ByVal recht As String, Optional ByVal filterFeld As String = "", Optional ByVal filterWert As String = "")
    Dim f As Object, fr As Object, c As Long, n As Long, y As Double, feld As String, t As Object, h As Double, hinweis As String
    Set f = modUI.NewForm("TABELLE", titel)
    f.State.Sets "tbl", tbl
    f.State.Sets "recht", recht
    f.State.Sets "ffeld", filterFeld
    f.State.Sets "fwert", filterWert
    f.State.Sets "row", 0
    modUI.Lbl f, f, titel, 12, 6, 320, 24, 15, True, modUI.ColNav()
    modUI.Txt f, f, "tsuche", 12, 34, 240, 28, False, "TSUCHE"
    modUI.Btn f, f, "Tastatur", "KEYBOARD", 258, 34, 82, 28
    modUI.Lst f, f, "tlist", 12, 68, 328, 396, 3, "0;120;200", "TSEL"
    If recht <> "NIE" And tbl <> "tblConfig" Then modUI.Btn f, f, "Neu", "TNEW", 350, 6, 80, 34
    If recht <> "NIE" Then modUI.Btn f, f, "Speichern", "TSAVE", 436, 6, 110, 34, "", 1
    Select Case tbl
        Case "tblRecht"
            modUI.Btn f, f, "Als geprüft dokumentieren", "TVERIFY", 552, 6, 170, 34
            modUI.Btn f, f, "CSV-Import", "TIMPORT", 728, 6, 90, 34
            hinweis = "Einträge gelten erst nach dokumentierter manueller Prüfung gegen die amtliche Quelle als verifiziert. Die Erstbefüllung ist NICHT verifiziert. Ein automatischer Online-Abgleich ist nicht implementiert."
        Case "tblKlauseln"
            hinweis = "Speichern erzeugt eine neue Version der Klausel; die bisherige Version bleibt erhalten und wird deaktiviert. Neue Versionen haben den Status ENTWURF_UNGEPRUEFT (anwaltliche Prüfung empfohlen)."
        Case "tblBenutzer"
            modUI.Btn f, f, "PIN setzen", "TPIN", 552, 6, 110, 34
            hinweis = "Rollen: ADMIN, GF (Geschäftsführung), MA (Mitarbeiter)."
        Case "tblAudit"
            modUI.Btn f, f, "Protokollkette prüfen", "TCHAIN", 350, 6, 170, 34
            hinweis = "Revisionsprotokoll (nur lesend). Jeder Eintrag ist mit dem Hash des Vorgängers verkettet."
        Case "tblKatalog"
            hinweis = "Klauseln: Themen der Klauselbibliothek (mit ; getrennt), die mit dieser Leistung automatisch berücksichtigt werden. Kombinations-/Ausschlussregeln: IDs anderer Leistungen (mit | bzw. , getrennt). Bild: Pfad zu einer Bilddatei (optional)."
        Case "tblConfig"
            hinweis = "Nur das Feld »Wert« kann geändert werden. Änderungen werden protokolliert."
    End Select
    modUI.Btn f, f, "Schließen", "CLOSE", 842, 6, 106, 34
    modUI.Lbl f, f, hinweis, 350, 42, 598, 26, 8.5, False, RGB(100, 100, 100)
    Set fr = modUI.Frm(f, "tfields", 350, 70, 598, 394, RGB(255, 255, 255), True)
    n = modDB.ColCount(tbl)
    y = 6
    For c = 1 To n
        feld = modDB.FieldName(tbl, c)
        h = IIf(modUtil.InList(feld, LANGE_FELDER) Or (tbl = "tblVorlagen" And feld = "Text"), 92, 28)
        If tbl = "tblKlauseln" And feld = "Text" Then h = 200
        modUI.Lbl f, fr, feld, 8, y + 5, 128, 18, 9
        Set t = modUI.Txt(f, fr, "fld_" & feld, 140, y, 430, h, (h > 28), "", (recht = "NIE") Or modUtil.InList(feld, GESPERRT) Or (tbl = "tblConfig" And feld <> "Wert"))
        y = y + h + 6
    Next c
    fr.ScrollBars = 2
    fr.ScrollHeight = (y + 10) * (fr.Height / 394)
    FillTable f
    modUI.ShowModal f
End Sub

Private Function AnzeigeFelder(ByVal tbl As String) As String
    Select Case tbl
        Case "tblKatalog": AnzeigeFelder = "Kategorie|Bezeichnung"
        Case "tblKlauseln": AnzeigeFelder = "KlauselKey|Titel"
        Case "tblRecht": AnzeigeFelder = "ID|Verifiziert"
        Case "tblConfig": AnzeigeFelder = "Schluessel|Wert"
        Case "tblAudit": AnzeigeFelder = "Zeit|Aktion"
        Case "tblBenutzer": AnzeigeFelder = "Name|Rolle"
        Case "tblRaeume": AnzeigeFelder = "Name|KapazitaetMax"
        Case "tblEventTypen": AnzeigeFelder = "Art|Vertragstyp"
        Case "tblVorlagen": AnzeigeFelder = "Schluessel|Betreff"
        Case Else: AnzeigeFelder = modDB.FieldName(tbl, 1) & "|" & modDB.FieldName(tbl, 2)
    End Select
End Function

Private Sub FillTable(ByVal f As Object)
    Dim lb As Object, tbl As String, r As Long, n As Long, a() As String, s As String, zeile As String, ok As Boolean, von As Long, schritt As Long
    tbl = f.State.Gets("tbl")
    a = Split(AnzeigeFelder(tbl), "|")
    Set lb = modUI.Ctl(f, "tlist")
    modUI.Loading = True
    lb.Clear
    s = modUI.Ctl(f, "tsuche").Text
    n = modDB.LastRow(tbl)
    For r = IIf(tbl = "tblAudit", n, 2) To IIf(tbl = "tblAudit", 2, n) Step IIf(tbl = "tblAudit", -1, 1)
        ok = Len(modDB.GetS(tbl, r, modDB.FieldName(tbl, 1))) > 0
        If ok And Len(f.State.Gets("ffeld")) > 0 Then ok = modUtil.InList(modDB.GetS(tbl, r, f.State.Gets("ffeld")), f.State.Gets("fwert"))
        If ok And tbl = "tblKlauseln" Then ok = (modDB.GetN(tbl, r, "Aktiv") = 1) Or Len(s) > 0
        If ok And Len(s) > 0 Then
            zeile = modDB.GetS(tbl, r, a(0)) & " " & modDB.GetS(tbl, r, a(1))
            If tbl = "tblRecht" Then zeile = zeile & " " & modDB.GetS(tbl, r, "Kurzinhalt") & " " & modDB.GetS(tbl, r, "Rechtsgebiet")
            If tbl = "tblKlauseln" Then zeile = zeile & " " & modDB.GetS(tbl, r, "Thema")
            ok = InStr(1, zeile, s, vbTextCompare) > 0
        End If
        If ok Then
            lb.AddItem CStr(r)
            lb.List(lb.ListCount - 1, 1) = modDB.GetS(tbl, r, a(0))
            lb.List(lb.ListCount - 1, 2) = modDB.GetS(tbl, r, a(1)) & IIf(tbl = "tblKlauseln", " (v" & modDB.GetN(tbl, r, "Version") & IIf(modDB.GetN(tbl, r, "Aktiv") = 1, "", ", inaktiv") & ")", "")
        End If
        If lb.ListCount >= 500 Then Exit For
    Next r
    modUI.Loading = False
End Sub

Private Sub ShowRow(ByVal f As Object, ByVal r As Long)
    Dim tbl As String, c As Long, n As Long, feld As String, v As Variant
    tbl = f.State.Gets("tbl")
    n = modDB.ColCount(tbl)
    f.State.Sets "row", r
    For c = 1 To n
        feld = modDB.FieldName(tbl, c)
        If r = 0 Then
            modUI.Ctl(f, "fld_" & feld).Text = ""
        Else
            v = modDB.GetV(tbl, r, feld)
            If VarType(v) = vbDate Then
                modUI.Ctl(f, "fld_" & feld).Text = modUtil.FmtDate(v)
            ElseIf VarType(v) = vbDouble Or VarType(v) = vbCurrency Or VarType(v) = vbSingle Then
                modUI.Ctl(f, "fld_" & feld).Text = Replace(CStr(v), ".", ",")
            Else
                modUI.Ctl(f, "fld_" & feld).Text = Replace(Replace(modUtil.Nz(v), vbCrLf, vbLf), vbLf, vbCrLf)
            End If
        End If
    Next c
End Sub

Private Function Collect(ByVal f As Object) As clsDict
    Dim d As clsDict, tbl As String, c As Long, n As Long, feld As String, t As String
    Set d = New clsDict
    tbl = f.State.Gets("tbl")
    n = modDB.ColCount(tbl)
    For c = 1 To n
        feld = modDB.FieldName(tbl, c)
        t = Replace(modUI.Ctl(f, "fld_" & feld).Text, vbCrLf, vbLf)
        If modUtil.InList(feld, ZAHL_FELDER) Or (feld = "ID" And tbl <> "tblRecht") Then
            If Len(Trim$(t)) > 0 Then
                d.Sets feld, modUtil.ToNum(t)
            Else
                d.Sets feld, ""
            End If
        ElseIf modUtil.InList(feld, "GueltigAb|LetztePruefung|Datum") Then
            If modUtil.HasDate(t) Then d.Sets feld, modUtil.ParseDate(t)
        Else
            d.Sets feld, t
        End If
    Next c
    Set Collect = d
End Function

Public Sub OnTabelle(ByVal f As Object, ByVal action As String, ByVal arg As String)
    Dim tbl As String, r As Long, d As clsDict, w As String, s As String, n As Long, pk As String
    tbl = f.State.Gets("tbl")
    r = CLng(f.State.GetN("row"))
    Select Case action
        Case "CLOSE": modUI.CloseForm f
        Case "TSUCHE": FillTable f
        Case "TSEL"
            If Len(modUI.Sel(f, "tlist")) > 0 Then ShowRow f, CLng(modUI.Sel(f, "tlist"))
        Case "TNEW"
            ShowRow f, 0
            If modUI.HasCtl(f, "fld_Aktiv") Then modUI.Ctl(f, "fld_Aktiv").Text = "1"
        Case "TSAVE"
            modSecurity.Require f.State.Gets("recht")
            Set d = Collect(f)
            pk = modDB.FieldName(tbl, 1)
            Select Case tbl
                Case "tblKatalog"
                    If r = 0 Then d.Sets "ID", ""
                    w = modCatalog.SaveItem(d)
                    If Len(w) > 0 Then modUI.Info "Gespeichert. Hinweis: " & w
                Case "tblKlauseln"
                    If r > 0 Then
                        If Not modUI.Frage("Es wird eine neue Version der Klausel »" & d.Gets("KlauselKey") & "« angelegt. Bestehende Verträge bleiben unverändert. Fortfahren?") Then Exit Sub
                    End If
                    modContract.NewClauseVersion d
                Case "tblConfig"
                    If r = 0 Then Exit Sub
                    modAudit.LogEvent "EINSTELLUNG", "Konfiguration", d.Gets("Schluessel"), "alt: " & modDB.GetS(tbl, r, "Wert") & " | neu: " & d.Gets("Wert")
                    modDB.SetV tbl, r, "Wert", d.Gets("Wert")
                Case Else
                    If Len(d.Gets(pk)) = 0 And tbl = "tblRecht" Then Err.Raise modUtil.ERR_BASE + 970, "UI", "Bitte eine eindeutige ID vergeben (z. B. BGB-309-5)."
                    If tbl = "tblRecht" Then
                        If Len(d.Gets("Quelle")) = 0 Then Err.Raise modUtil.ERR_BASE + 971, "UI", "Ohne überprüfbare Quellenangabe kann keine Rechtsgrundlage gespeichert werden."
                        d.Sets "Verifiziert", modLegalKB.ST_UNVERIFIZIERT
                        d.Sets "LetztePruefung", ""
                        d.Sets "GeprueftVon", ""
                    End If
                    If r > 0 Then
                        modDB.WriteRow tbl, r, d
                    Else
                        If tbl <> "tblRecht" And tbl <> "tblEventTypen" And tbl <> "tblVorlagen" Then d.Sets pk, ""
                        If tbl = "tblBenutzer" Then
                            d.Sets "PinSalt", "neu"
                            d.Sets "PinHash", ""
                        End If
                        modDB.Insert tbl, d
                    End If
                    modAudit.LogEvent "STAMMDATEN", tbl, d.Gets(pk), IIf(r > 0, "geändert", "neu")
            End Select
            modBackup.AutoSave True
            FillTable f
        Case "TVERIFY"
            If r = 0 Then Err.Raise modUtil.ERR_BASE + 972, "UI", "Bitte zuerst eine Rechtsgrundlage auswählen."
            s = modScrDialog.Eingabe("Prüfung dokumentieren", "Ich habe »" & modLegalKB.Zitat(modDB.GetS(tbl, r, "ID")) & "« gegen die amtliche Quelle (" & modDB.GetS(tbl, r, "Quelle") & _
                ") geprüft. Geprüfter Rechtsstand (z. B. »zuletzt geändert durch Gesetz vom ...«):")
            If Len(s) > 0 Then
                modLegalKB.MarkVerified modDB.GetS(tbl, r, "ID"), s
                ShowRow f, r
                FillTable f
            End If
        Case "TIMPORT"
            s = modScrDialog.Eingabe("CSV-Import", "Vollständiger Pfad der CSV-Datei (Semikolon-getrennt, Kopfzeile: ID;Gesetz;Paragraf;Absatz;Rechtsgebiet;Kurzinhalt;Anwendungsbereich;Quelle). Importierte Einträge sind nicht verifiziert.")
            If Len(s) > 0 Then
                n = modLegalKB.ImportCsv(s)
                modUI.Info n & " Einträge importiert (Status: nicht verifiziert)."
                FillTable f
            End If
        Case "TPIN"
            If r = 0 Then Err.Raise modUtil.ERR_BASE + 973, "UI", "Bitte zuerst einen Benutzer auswählen."
            If modDB.GetS(tbl, r, "Name") <> modSecurity.UserName Then modSecurity.Require "BENUTZER"
            s = modScrDialog.Eingabe("PIN setzen", "Neue PIN für »" & modDB.GetS(tbl, r, "Name") & "« (mindestens 4 Ziffern):")
            If Len(s) > 0 Then
                modSecurity.SetPin modDB.GetS(tbl, r, "Name"), s
                modUI.Info "PIN geändert."
            End If
        Case "TCHAIN"
            n = modAudit.VerifyChain()
            If n = 0 Then
                modUI.Info "Die Protokollkette ist unversehrt."
            Else
                modUI.Info "ACHTUNG: Die Protokollkette ist ab Eintrag " & n & " verändert worden."
            End If
    End Select
End Sub

' ---------------------------------------------------------------- Einstellungsmenue
Public Sub OpenMenue()
    Dim f As Object, i As Long, titel() As String, codes() As String
    titel = Split("Firmenstammdaten und Briefpapier|Unternehmensrichtlinien|Kalkulationsparameter|E-Mail-Einstellungen|SMTP-Passwort sicher speichern|Pfade und Signatur|" & _
                  "Benutzer und PIN|Räume|Veranstaltungsarten (Maske)|E-Mail-Vorlagen|Rechtsprechung (Datenbank)|Audit-Protokoll|" & _
                  "Sicherung auf externen Datenträger|Löschkonzept (Aufbewahrungsfristen)|Datentabellen ein-/ausblenden|Automatisierte Tests ausführen", "|")
    codes = Split("FIRMA|RICHTLINIE|KALK|EMAIL|SMTPPW|PFADE|BENUTZER|RAEUME|ARTEN|VORLAGEN|URTEILE|AUDIT|EXTERN|LOESCH|TABELLEN|TESTS", "|")
    Set f = modUI.NewForm("MENUE", "Einstellungen", False, 760, 480)
    modUI.Lbl f, f, "Einstellungen und Verwaltung", 20, 8, 500, 26, 16, True, modUI.ColNav()
    For i = 0 To UBound(titel)
        modUI.Btn f, f, titel(i), "M", 20 + (i Mod 2) * 364, 44 + (i \ 2) * 46, 356, 40, codes(i)
    Next i
    modUI.Btn f, f, "Schließen", "CLOSE", 384, 420, 356, 40, "", 1
    modUI.ShowModal f
End Sub

Public Sub OnMenue(ByVal f As Object, ByVal action As String, ByVal arg As String)
    Dim s As String, n As Long
    If action = "CLOSE" Then
        modUI.CloseForm f
        Exit Sub
    End If
    Select Case arg
        Case "FIRMA": OpenTable "tblConfig", "Firmenstammdaten", "RICHTLINIEN", "Gruppe", "Firma"
        Case "RICHTLINIE": OpenTable "tblConfig", "Unternehmensrichtlinien", "RICHTLINIEN", "Gruppe", "Richtlinie"
        Case "KALK": OpenTable "tblConfig", "Kalkulationsparameter", "RICHTLINIEN", "Gruppe", "Kalkulation"
        Case "EMAIL": OpenTable "tblConfig", "E-Mail-Einstellungen", "RICHTLINIEN", "Gruppe", "EMail"
        Case "PFADE": OpenTable "tblConfig", "Pfade und Signatur", "RICHTLINIEN", "Gruppe", "Pfade|Signatur"
        Case "SMTPPW"
            modSecurity.Require "RICHTLINIEN"
            s = modScrDialog.Eingabe("SMTP-Passwort", "Das Passwort wird ausschließlich in der Windows-Anmeldeinformationsverwaltung dieses Benutzerkontos gespeichert - nicht in der Excel-Datei. Passwort für »" & modDB.Cfg("SMTP_BENUTZER") & "«:")
            If Len(s) > 0 Then
                If modWinApi.CredWrite(modMail.CRED_TARGET, modDB.Cfg("SMTP_BENUTZER"), s) Then
                    modAudit.LogEvent "SMTP_PASSWORT_GESETZT", "System", modDB.Cfg("SMTP_BENUTZER")
                    modUI.Info "Passwort in der Windows-Anmeldeinformationsverwaltung gespeichert."
                Else
                    modUI.Info "Das Passwort konnte nicht gespeichert werden."
                End If
                s = ""
            End If
        Case "BENUTZER": OpenTable "tblBenutzer", "Benutzer und PIN", "BENUTZER"
        Case "RAEUME": OpenTable "tblRaeume", "Räume", "RICHTLINIEN"
        Case "ARTEN": OpenTable "tblEventTypen", "Veranstaltungsarten", "RICHTLINIEN"
        Case "VORLAGEN": OpenTable "tblVorlagen", "E-Mail-Vorlagen", "RICHTLINIEN"
        Case "URTEILE": OpenTable "tblRechtsprechung", "Rechtsprechung (nur mit überprüfbarer Fundstelle erfassen)", "RECHT_PFLEGEN"
        Case "AUDIT"
            modSecurity.Require "RICHTLINIEN"
            OpenTable "tblAudit", "Audit-Protokoll", "NIE"
        Case "EXTERN"
            s = modScrDialog.Eingabe("Externe Sicherung", "Zielordner auf dem externen Datenträger (z. B. E:\Sicherung):")
            If Len(s) > 0 Then modUI.Info "Sicherung erstellt:" & vbLf & modBackup.BackupTo(s)
        Case "LOESCH"
            n = modAgreement.AnonymisiereAbgelaufene(False)
            If n = 0 Then
                modUI.Info "Keine Kundendatensätze mit abgelaufener Aufbewahrungsfrist (" & modDB.Cfg("POL_AUFBEWAHRUNG_JAHRE") & " Jahre)."
            ElseIf modUI.Frage(n & " Kundendatensatz/-sätze mit abgelaufener Aufbewahrungsfrist gefunden. Personenbezogene Daten jetzt unwiderruflich anonymisieren? (Vorher wird eine Sicherung empfohlen.)") Then
                modUI.Info modAgreement.AnonymisiereAbgelaufene(True) & " Datensätze anonymisiert. Zugehörige Dokumente im Dateisystem bitte gesondert löschen."
            End If
        Case "TABELLEN"
            modSecurity.Require "TABELLEN_ANZEIGEN"
            If modUI.Frage("Datentabellen einblenden (Ja) oder ausblenden (Nein)? Direkte Änderungen an den Tabellen umgehen Prüfungen und Protokollierung.") Then
                modDB.ShowTables True
                modAudit.LogEvent "TABELLEN_EINGEBLENDET", "System", ""
            Else
                modDB.ShowTables False
            End If
        Case "TESTS"
            modSecurity.Require "BENUTZER"
            modTests.RunAllTestsDialog
    End Select
End Sub
