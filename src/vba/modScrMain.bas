Option Explicit
' Oberflaeche: Anmeldung, Dashboard, Vorgangsliste, Neuanlage.

Private Const KPI_CODES As String = "OFFENE_ABSPRACHEN|UNBESTAETIGT|UNTERSCHRIFT_OFFEN|ANSTEHEND|ANZAHLUNG_OFFEN|ANGEBOT_LAEUFT_AB|RECHT_WARNUNG|UNRENTABEL|UMSATZ|RISIKO"
Private Const KPI_TITEL As String = "Offene Absprachen|Unbestätigte Veranstaltungen|Ausstehende Vertragsunterschriften|Anstehende Veranstaltungen (30 Tage)|Offene Anzahlungen|Auslaufende Angebotsfristen|Rechtliche Warnmeldungen|Unrentable Veranstaltungen|Erwarteter Umsatz (netto)|Vertrags- und Stornorisiken"

' Einstiegspunkt der Anwendung.
Public Sub Start()
    If Not modInstall.EnsureInstalled() Then Exit Sub
    modDocument.EnsureFolders
    modDB.ProtectAll
    If Not DoLogin() Then Exit Sub
    modBackup.AutoBackupIfDue
    If modSecurity.IsDefaultPin(modSecurity.UserName) Then
        modUI.Info "Sie verwenden noch die Start-PIN 0000. Bitte ändern Sie die PIN unter »Einstellungen > Benutzer und PIN«."
    End If
    Erinnerungen
    OpenDashboard
End Sub

' Automatische Erinnerungen beim Start: Fristen, offene Unterschriften und Anzahlungen, Versandwarteschlange.
Private Sub Erinnerungen()
    Dim s As String, n As Long
    n = modAgreement.KpiList("ANGEBOT_LAEUFT_AB").Count
    If n > 0 Then s = s & "- " & n & " Angebot(e) laufen in den nächsten 7 Tagen ab oder sind abgelaufen" & vbLf
    n = modAgreement.KpiList("UNTERSCHRIFT_OFFEN").Count
    If n > 0 Then s = s & "- " & n & " Vertrag/Verträge warten auf die Unterschrift" & vbLf
    n = modAgreement.KpiList("ANZAHLUNG_OFFEN").Count
    If n > 0 Then s = s & "- " & n & " Anzahlung(en) sind offen" & vbLf
    n = modAgreement.KpiList("RISIKO").Count
    If n > 0 Then s = s & "- " & n & " Vertrags-/Stornorisiko(en): Veranstaltung ohne unterzeichneten Vertrag oder überfällige Zahlung" & vbLf
    n = modMail.QueueCount()
    If n > 0 Then s = s & "- " & n & " E-Mail(s) in der Versandwarteschlange" & vbLf
    If Len(s) > 0 Then modUI.Info "Erinnerungen:" & vbLf & vbLf & s & vbLf & "Details im Dashboard."
End Sub

' ---------------------------------------------------------------- Anmeldung
Public Function DoLogin(Optional ByVal festerBenutzer As String = "") As Boolean
    Dim f As Object, r As Long, n As Long, namen As String, i As Long, c As Object
    n = modDB.LastRow("tblBenutzer")
    For r = 2 To n
        If modDB.GetN("tblBenutzer", r, "Aktiv") = 1 Then namen = namen & IIf(Len(namen) > 0, ";", "") & modDB.GetS("tblBenutzer", r, "Name")
    Next r
    Set f = modUI.NewForm(IIf(Len(festerBenutzer) > 0, "PIN", "LOGIN"), "Anmeldung", False, 380, 430)
    modUI.Lbl f, f, "Anmeldung", 20, 12, 330, 26, 16, True, modUI.ColNav()
    modUI.Lbl f, f, "Benutzer", 20, 46, 100, 16, 9
    Set c = modUI.Cbo(f, f, "user", namen, 20, 62, 330, 28)
    modUI.Loading = True
    If Len(festerBenutzer) > 0 Then
        c.Value = festerBenutzer
        c.Locked = True
    ElseIf c.ListCount > 0 Then
        c.ListIndex = 0
    End If
    modUI.Loading = False
    modUI.Lbl f, f, "PIN", 20, 96, 100, 16, 9
    Set c = modUI.Txt(f, f, "pin", 20, 112, 330, 28)
    c.PasswordChar = "*"
    For i = 1 To 9
        modUI.Btn f, f, CStr(i), "DIGIT", 20 + ((i - 1) Mod 3) * 112, 150 + ((i - 1) \ 3) * 50, 106, 44, CStr(i)
    Next i
    modUI.Btn f, f, "Löschen", "CLEAR", 20, 300, 106, 44
    modUI.Btn f, f, "0", "DIGIT", 132, 300, 106, 44, "0"
    modUI.Btn f, f, "Anmelden", "OK", 244, 300, 106, 44, "", 1
    modUI.Btn f, f, "Abbrechen", "CLOSE", 20, 352, 330, 36
    DoLogin = (modUI.ShowModal(f) = "OK")
End Function

Public Sub OnLogin(ByVal f As Object, ByVal action As String, ByVal arg As String)
    Select Case action
        Case "DIGIT": modUI.Ctl(f, "pin").Text = modUI.Ctl(f, "pin").Text & arg
        Case "CLEAR": modUI.Ctl(f, "pin").Text = ""
        Case "OK"
            If modSecurity.Login(modUI.Ctl(f, "user").Text, modUI.Ctl(f, "pin").Text) Then
                modUI.CloseForm f, "OK"
            Else
                modUI.Ctl(f, "pin").Text = ""
                modUI.Info "Anmeldung fehlgeschlagen. Bitte Benutzer und PIN prüfen."
            End If
        Case "CLOSE": modUI.CloseForm f, ""
    End Select
End Sub

' ---------------------------------------------------------------- Dashboard
Public Sub OpenDashboard()
    Dim f As Object, codes() As String, titel() As String, i As Long, t As Object, x As Double, y As Double, nav As Object
    Set f = modUI.NewForm("DASHBOARD", "Dashboard")
    Set nav = modUI.Frm(f, "nav", 0, 0, 178, 540, modUI.ColNav())
    modUI.Lbl f, nav, "Vertrags-" & vbLf & "management", 12, 10, 160, 44, 14, True, RGB(255, 255, 255)
    modUI.Lbl f, nav, "", 12, 56, 160, 28, 8.5, False, RGB(200, 210, 225), "userinfo"
    modUI.Btn f, nav, "Neue Absprache", "NEU", 10, 90, 158, 44, "", 1
    modUI.Btn f, nav, "Vorgänge", "LISTE", 10, 140, 158, 38
    modUI.Btn f, nav, "Leistungskatalog", "KATALOG", 10, 182, 158, 38
    modUI.Btn f, nav, "Klauselbibliothek", "KLAUSELN", 10, 224, 158, 38
    modUI.Btn f, nav, "Rechtsdatenbank", "RECHT", 10, 266, 158, 38
    modUI.Btn f, nav, "Einstellungen", "EINSTELLUNGEN", 10, 308, 158, 38
    modUI.Btn f, nav, "Versandwarteschlange", "VERSAND", 10, 350, 158, 38, "", 0, "btnVersand"
    modUI.Btn f, nav, "Datensicherung", "BACKUP", 10, 392, 158, 38
    modUI.Btn f, nav, "Speichern und beenden", "EXIT", 10, 452, 158, 40, "", 3

    modUI.Lbl f, f, "Übersicht", 194, 8, 400, 26, 16, True, modUI.ColNav()
    modUI.Btn f, f, "Aktualisieren", "REFRESH", 830, 8, 115, 30
    codes = Split(KPI_CODES, "|")
    titel = Split(KPI_TITEL, "|")
    For i = 0 To 9
        x = 194 + (i Mod 5) * 152
        y = 44 + (i \ 5) * 84
        Set t = modUI.Frm(f, "tile_" & codes(i), x, y, 146, 78, RGB(255, 255, 255), True)
        modUI.Lbl f, t, "-", 8, 4, 132, 30, 17, True, modUI.ColNav(), "n_" & codes(i), "KPI", codes(i)
        modUI.Lbl f, t, titel(i), 8, 38, 132, 36, 8.5, False, RGB(90, 90, 90), "", "KPI", codes(i)
    Next i
    modUI.Lbl f, f, "Bitte eine Kennzahl antippen, um die zugehörigen Vorgänge anzuzeigen.", 194, 216, 600, 18, 10, True, , "kpititel"
    modUI.Lst f, f, "kpilist", 194, 238, 752, 232, 2, "0;740"
    modUI.Btn f, f, "Vorgang öffnen", "OPEN", 194, 478, 180, 42, "", 1
    RefreshDashboard f
    modUI.ShowModal f
End Sub

Private Sub RefreshDashboard(ByVal f As Object)
    Dim c As Variant, n As Long
    For Each c In Split(KPI_CODES, "|")
        If CStr(c) = "UMSATZ" Then
            modUI.Ctl(f, "n_UMSATZ").Caption = modUtil.FmtEuro(modAgreement.ErwarteterUmsatz())
        Else
            n = modAgreement.KpiList(CStr(c)).Count
            modUI.Ctl(f, "n_" & CStr(c)).Caption = CStr(n)
            If modUtil.InList(CStr(c), "RECHT_WARNUNG|UNRENTABEL|RISIKO") And n > 0 Then
                modUI.Ctl(f, "n_" & CStr(c)).ForeColor = modUI.ColWarn()
            Else
                modUI.Ctl(f, "n_" & CStr(c)).ForeColor = modUI.ColNav()
            End If
        End If
    Next c
    modUI.Ctl(f, "userinfo").Caption = modSecurity.UserName & " (" & modSecurity.UserRole & ")"
    modUI.Ctl(f, "btnVersand").Caption = "Versandwarteschlange (" & modMail.QueueCount() & ")"
    If Len(f.State.Gets("kpi")) > 0 Then ShowKpi f, f.State.Gets("kpi")
End Sub

Private Sub ShowKpi(ByVal f As Object, ByVal code As String)
    Dim lb As Object, e As Variant, p() As String, i As Long, codes() As String, titel() As String
    Set lb = modUI.Ctl(f, "kpilist")
    lb.Clear
    For Each e In modAgreement.KpiList(code)
        p = Split(CStr(e), "|")
        lb.AddItem p(0)
        lb.List(lb.ListCount - 1, 1) = p(1)
    Next e
    codes = Split(KPI_CODES, "|"): titel = Split(KPI_TITEL, "|")
    For i = 0 To 9
        If codes(i) = code Then modUI.Ctl(f, "kpititel").Caption = titel(i) & " (" & lb.ListCount & ")"
    Next i
    f.State.Sets "kpi", code
End Sub

Public Sub OnDashboard(ByVal f As Object, ByVal action As String, ByVal arg As String)
    Dim vid As String
    Select Case action
        Case "KPI": ShowKpi f, arg
        Case "REFRESH": RefreshDashboard f
        Case "OPEN"
            vid = modUI.Sel(f, "kpilist", 0)
            If Len(vid) = 0 Then
                modUI.Info "Bitte zuerst einen Vorgang in der Liste auswählen."
            Else
                modScrVorgang.OpenVorgang vid
                RefreshDashboard f
            End If
        Case "NEU"
            vid = OpenNeu()
            If Len(vid) > 0 Then modScrVorgang.OpenVorgang vid
            RefreshDashboard f
        Case "LISTE"
            OpenListe
            RefreshDashboard f
        Case "KATALOG": modScrStamm.OpenTable "tblKatalog", "Leistungskatalog", "KATALOG_PFLEGEN"
        Case "KLAUSELN": modScrStamm.OpenTable "tblKlauseln", "Klauselbibliothek", "KLAUSELN_PFLEGEN"
        Case "RECHT"
            modScrStamm.OpenTable "tblRecht", "Rechtsdatenbank", "RECHT_PFLEGEN"
            RefreshDashboard f
        Case "EINSTELLUNGEN"
            modScrStamm.OpenMenue
            RefreshDashboard f
        Case "VERSAND"
            If modMail.QueueCount() = 0 Then
                modUI.Info "Die Versandwarteschlange ist leer."
            ElseIf modUI.Frage(modMail.QueueCount() & " E-Mail(s) warten auf den Versand. Jetzt senden? (Internetverbindung erforderlich)") Then
                modUI.Info modMail.SendQueued()
                RefreshDashboard f
            End If
        Case "BACKUP"
            modUI.Info "Datensicherung erstellt:" & vbLf & modBackup.BackupNow(True)
        Case "EXIT", "CLOSE"
            If modUI.Frage("Anwendung speichern und beenden?") Then
                modBackup.AutoSave True
                modUI.CloseForm f, "EXIT"
            End If
    End Select
End Sub

' ---------------------------------------------------------------- Vorgangsliste
Public Sub OpenListe()
    Dim f As Object
    Set f = modUI.NewForm("LISTE", "Vorgänge")
    modUI.Lbl f, f, "Vorgänge", 16, 8, 300, 26, 16, True, modUI.ColNav()
    modUI.Lbl f, f, "Suche (Nummer, Kunde, Art, Status)", 16, 40, 300, 16, 9
    modUI.Txt f, f, "suche", 16, 56, 420, 30, False, "SUCHE"
    modUI.Btn f, f, "Tastatur", "KEYBOARD", 446, 56, 90, 30
    modUI.Lst f, f, "liste", 16, 94, 928, 372, 6, "90;80;160;300;130;60"
    modUI.Btn f, f, "Öffnen", "OPEN", 16, 476, 170, 44, "", 1
    modUI.Btn f, f, "Neue Absprache", "NEU", 196, 476, 170, 44
    modUI.Btn f, f, "Schließen", "CLOSE", 774, 476, 170, 44
    FillListe f
    modUI.ShowModal f
End Sub

Private Sub FillListe(ByVal f As Object)
    Dim lb As Object, r As Long, n As Long, s As String, zeile As String, kunde As String
    Set lb = modUI.Ctl(f, "liste")
    lb.Clear
    s = modUI.Ctl(f, "suche").Text
    n = modDB.LastRow("tblVorgaenge")
    For r = n To 2 Step -1
        If Len(modDB.GetS("tblVorgaenge", r, "ID")) > 0 Then
            kunde = modAgreement.KundenName(modAgreement.GetKunde(CLng(modDB.GetN("tblVorgaenge", r, "KundeID"))))
            zeile = modDB.GetS("tblVorgaenge", r, "ID") & " " & kunde & " " & modDB.GetS("tblVorgaenge", r, "Veranstaltungsart") & " " & modDB.GetS("tblVorgaenge", r, "Status")
            If Len(s) = 0 Or InStr(1, zeile, s, vbTextCompare) > 0 Then
                lb.AddItem modDB.GetS("tblVorgaenge", r, "ID")
                lb.List(lb.ListCount - 1, 1) = modUtil.FmtDate(modDB.GetV("tblVorgaenge", r, "Datum"))
                lb.List(lb.ListCount - 1, 2) = modDB.GetS("tblVorgaenge", r, "Veranstaltungsart")
                lb.List(lb.ListCount - 1, 3) = kunde
                lb.List(lb.ListCount - 1, 4) = modDB.GetS("tblVorgaenge", r, "Status")
                lb.List(lb.ListCount - 1, 5) = modDB.GetS("tblVorgaenge", r, "Personen")
            End If
        End If
    Next r
End Sub

Public Sub OnListe(ByVal f As Object, ByVal action As String, ByVal arg As String)
    Dim vid As String
    Select Case action
        Case "SUCHE": FillListe f
        Case "OPEN"
            vid = modUI.Sel(f, "liste", 0)
            If Len(vid) = 0 Then
                modUI.Info "Bitte einen Vorgang auswählen."
            Else
                modScrVorgang.OpenVorgang vid
                FillListe f
            End If
        Case "NEU"
            vid = OpenNeu()
            If Len(vid) > 0 Then modScrVorgang.OpenVorgang vid
            FillListe f
        Case "CLOSE": modUI.CloseForm f
    End Select
End Sub

' ---------------------------------------------------------------- Neuanlage
' Rueckgabe: neue Vorgangsnummer oder "".
Public Function OpenNeu() As String
    Dim f As Object, r As Long, n As Long, arten As String, kunden As String, c As Object
    n = modDB.LastRow("tblEventTypen")
    For r = 2 To n
        arten = arten & IIf(Len(arten) > 0, ";", "") & modDB.GetS("tblEventTypen", r, "Art")
    Next r
    kunden = "(Neuer Kunde)"
    n = modDB.LastRow("tblKunden")
    For r = n To 2 Step -1
        If modDB.GetN("tblKunden", r, "ID") > 0 And modDB.GetN("tblKunden", r, "Anonymisiert") <> 1 Then
            kunden = kunden & ";" & CLng(modDB.GetN("tblKunden", r, "ID")) & ": " & Replace(modAgreement.KundenName(modDB.ReadRow("tblKunden", r)), ";", ",")
        End If
    Next r
    Set f = modUI.NewForm("NEU", "Neue Absprache", False, 520, 360)
    modUI.Lbl f, f, "Neue Absprache", 20, 12, 400, 26, 16, True, modUI.ColNav()
    modUI.Lbl f, f, "Veranstaltungsart", 20, 50, 300, 16, 9
    Set c = modUI.Cbo(f, f, "art", arten, 20, 66, 470, 30)
    c.ListIndex = 0
    modUI.Lbl f, f, "Auftraggeber", 20, 106, 300, 16, 9
    Set c = modUI.Cbo(f, f, "kunde", kunden, 20, 122, 470, 30)
    c.ListIndex = 0
    modUI.Lbl f, f, "Art des Auftraggebers (bei neuem Kunden)", 20, 162, 400, 16, 9
    Set c = modUI.Cbo(f, f, "typ", "Privatkunde (Verbraucher);Geschäftskunde;Öffentliche Einrichtung", 20, 178, 470, 30)
    c.ListIndex = 0
    modUI.Btn f, f, "Anlegen und öffnen", "OK", 20, 240, 230, 48, "", 1
    modUI.Btn f, f, "Abbrechen", "CLOSE", 260, 240, 230, 48
    OpenNeu = modUI.ShowModal(f)
End Function

Public Sub OnNeu(ByVal f As Object, ByVal action As String, ByVal arg As String)
    Dim kid As Long, d As clsDict, s As String
    Select Case action
        Case "OK"
            s = modUI.Ctl(f, "kunde").Text
            If Left$(s, 1) = "(" Or Len(s) = 0 Then
                Set d = New clsDict
                d.Sets "Typ", Split("B2C;B2B;OEFF", ";")(IIf(modUI.Ctl(f, "typ").ListIndex < 0, 0, modUI.Ctl(f, "typ").ListIndex))
                If d.Gets("Typ") = "OEFF" Then d.Sets "Kaufmann", 1
                kid = modAgreement.NewKunde(d)
            Else
                kid = CLng(Val(s))
            End If
            modUI.CloseForm f, modAgreement.NewVorgang(kid, modUI.Ctl(f, "art").Text)
        Case "CLOSE": modUI.CloseForm f, ""
    End Select
End Sub
