Option Explicit
' Oberflaeche des Vorgangs: Abspracheassistent (dynamische Maske), Beratungskatalog mit Live-Preis,
' interne Kalkulation, Live-Vertragsvorschau mit Pruefung, Vorgangsakte und Vertragsabschluss.
' Kundenmodus: interne Kalkulation, Margen, Risikobewertungen und Richtlinien sind ausgeblendet.

Private Const TABS As String = "ABS|LEI|KAL|VER|AKT|ABL"
Private Const TAB_TITEL As String = "Absprache|Leistungen|Kalkulation|Vertrag|Vorgangsakte|Abschluss"
Private Const DATUMSFELDER As String = "Datum|AnzahlungFaellig|AngebotGueltigBis"
Private Const TILES As Long = 6

Private Function Vid(ByVal f As Object) As String
    Vid = f.State.Gets("vid")
End Function

Public Sub OpenVorgang(ByVal vorgangId As String)
    Dim f As Object, i As Long, t() As String, n() As String
    Set f = modUI.NewForm("VORGANG", "Vorgang " & vorgangId)
    f.State.Sets "vid", vorgangId
    f.State.Sets "tab", ""
    f.State.Sets "page", 0
    f.State.Sets "kat", "Schnellwahl"
    modUI.Frm f, "kopf", 0, 0, 960, 34, modUI.ColNav()
    modUI.Lbl f, modUI.Ctl(f, "kopf"), "", 10, 7, 600, 22, 12, True, RGB(255, 255, 255), "hdr"
    modUI.Btn f, modUI.Ctl(f, "kopf"), "Kundenmodus: AUS", "KMODE", 640, 3, 150, 28, "", 0, "btnKmode"
    modUI.Btn f, modUI.Ctl(f, "kopf"), "Speichern und schließen", "CLOSE", 796, 3, 158, 28
    t = Split(TABS, "|"): n = Split(TAB_TITEL, "|")
    For i = 0 To 5
        modUI.Btn f, f, n(i), "TAB", 8 + i * 158, 38, 154, 30, t(i), 0, "tabbtn_" & t(i)
    Next i
    ApplyMode f
    ShowTab f, "ABS"
    modUI.ShowModal f
End Sub

Private Sub RefreshHeader(ByVal f As Object)
    Dim v As clsDict, k As clsDict, t As clsDict, s As String
    Set v = modAgreement.GetVorgang(Vid(f))
    Set k = modAgreement.KundeOf(Vid(f))
    Set t = modCatalog.Totals(Vid(f))
    s = Vid(f) & "  |  " & v.Gets("Veranstaltungsart") & "  " & modUtil.FmtDate(v.Item("Datum")) & "  |  " & modAgreement.KundenName(k) & "  |  " & v.Gets("Status")
    If t.GetN("Brutto") > 0 Then s = s & "  |  " & modUtil.FmtEuro(IIf(k.Gets("Typ") = "B2C", t.GetN("Brutto"), t.GetN("Netto"))) & IIf(k.Gets("Typ") = "B2C", "", " netto")
    modUI.Ctl(f, "hdr").Caption = s
End Sub

' Sichtbarkeit interner Bereiche abhaengig vom Kundenmodus.
Private Sub ApplyMode(ByVal f As Object)
    Dim intern As Boolean
    intern = modSecurity.Can("INTERN_SEHEN")
    modUI.Ctl(f, "btnKmode").Caption = "Kundenmodus: " & IIf(modSecurity.Kundenmodus, "EIN", "AUS")
    modUI.Ctl(f, "btnKmode").BackColor = IIf(modSecurity.Kundenmodus, RGB(255, 214, 102), RGB(255, 255, 255))
    modUI.Ctl(f, "tabbtn_KAL").Visible = intern
    modUI.Ctl(f, "tabbtn_AKT").Visible = intern
    If modUI.HasCtl(f, "intern") Then modUI.Ctl(f, "intern").Visible = intern
    If modUI.HasCtl(f, "vintern") Then
        modUI.Ctl(f, "vintern").Visible = intern
        modUI.Ctl(f, "vtext").Width = modUI.Ctl(f, "vintern").Left + IIf(intern, -8, modUI.Ctl(f, "vintern").Width) - modUI.Ctl(f, "vtext").Left
        modUI.Ctl(f, "vimpact").Visible = intern
        modUI.Ctl(f, "btnVCHECK").Visible = intern
        modUI.Ctl(f, "btnVADV").Visible = intern
        modUI.Ctl(f, "btnVAPPROVE").Visible = intern
    End If
    If modUI.HasCtl(f, "v_RabattProzent") Then
        modUI.Ctl(f, "v_RabattProzent").Visible = intern
        modUI.Ctl(f, "l_v_RabattProzent").Visible = intern
        modUI.Ctl(f, "v_Budget").Visible = intern
        modUI.Ctl(f, "l_v_Budget").Visible = intern
    End If
End Sub

Private Sub ShowTab(ByVal f As Object, ByVal tabName As String)
    Dim t As Variant, alt As String
    alt = f.State.Gets("tab")
    If alt = "ABS" Then SaveAbsprache f
    If (tabName = "KAL" Or tabName = "AKT") And Not modSecurity.Can("INTERN_SEHEN") Then tabName = "LEI"
    If Not modUI.HasCtl(f, "tab_" & tabName) Then
        modUI.Frm f, "tab_" & tabName, 0, 72, 960, 468
        Select Case tabName
            Case "ABS": BuildAbs f
            Case "LEI": BuildLei f
            Case "KAL": BuildKal f
            Case "VER": BuildVer f
            Case "AKT": BuildAkt f
            Case "ABL": BuildAbl f
        End Select
    End If
    For Each t In Split(TABS, "|")
        If modUI.HasCtl(f, "tab_" & CStr(t)) Then modUI.Ctl(f, "tab_" & CStr(t)).Visible = (CStr(t) = tabName)
        modUI.Ctl(f, "tabbtn_" & CStr(t)).BackColor = IIf(CStr(t) = tabName, RGB(214, 228, 240), RGB(255, 255, 255))
        modUI.Ctl(f, "tabbtn_" & CStr(t)).Font.Bold = (CStr(t) = tabName)
    Next t
    f.State.Sets "tab", tabName
    ApplyMode f
    Select Case tabName
        Case "ABS": LoadAbsprache f
        Case "LEI": RefreshLei f
        Case "KAL": RefreshKal f
        Case "VER": RefreshVer f, True
        Case "AKT": RefreshAkt f
        Case "ABL": RefreshAbl f
    End Select
    RefreshHeader f
    modBackup.AutoSave
End Sub

' ================================================================ Absprache
Private Sub Feld(ByVal f As Object, ByVal p As Object, ByVal spalte As Long, ByVal zeile As Double, ByVal titel As String, ByVal name As String, _
                 ByVal typ As String, Optional ByVal optionen As String = "", Optional ByVal gruppe As String = "")
    Dim x As Double, y As Double, c As Object, l As Object, i As Long, s As String
    x = 14 + spalte * 388
    y = 8 + zeile * 37
    If typ = "K" Then
        Set c = modUI.Chk(f, p, name, titel, x + 132, y, 240, 30, IIf(Len(optionen) > 0, optionen, ""))
        c.Tag = gruppe
        Exit Sub
    End If
    Set l = modUI.Lbl(f, p, titel, x, y + 6, 128, 28, 9.5, False, , "l_" & name)
    l.Tag = gruppe
    Select Case typ
        Case "T": Set c = modUI.Txt(f, p, name, x + 132, y, 240, 30)
        Case "M": Set c = modUI.Txt(f, p, name, x + 132, y, 240, 67, True)
        Case "C": Set c = modUI.Cbo(f, p, name, optionen, x + 132, y, 240, 30, IIf(name = "v_Veranstaltungsart" Or name = "k_Typ", "MASKE", ""))
        Case "Z"        ' Uhrzeit
            For i = 6 To 29
                s = s & IIf(Len(s) > 0, ";", "") & modUtil.Pad2(i Mod 24) & ":00;" & modUtil.Pad2(i Mod 24) & ":30"
            Next i
            Set c = modUI.Cbo(f, p, name, s, x + 132, y, 110, 30, "", True)
        Case "N"        ' Zahl mit Schrittschaltflaechen
            Set c = modUI.Txt(f, p, name, x + 132, y, 90, 30)
            modUI.Btn(f, p, "- 5", "STEP", x + 228, y, 44, 30, name & "|-5").Tag = gruppe
            modUI.Btn(f, p, "+ 5", "STEP", x + 276, y, 44, 30, name & "|5").Tag = gruppe
            modUI.Btn(f, p, "+ 1", "STEP", x + 324, y, 44, 30, name & "|1").Tag = gruppe
        Case "D"        ' Datum: Tag / Monat / Jahr
            s = ""
            For i = 1 To 31
                s = s & IIf(i > 1, ";", "") & i
            Next i
            Set c = modUI.Cbo(f, p, name & "_T", s, x + 132, y, 62, 30)
            c.Tag = gruppe
            Set c = modUI.Cbo(f, p, name & "_M", "1;2;3;4;5;6;7;8;9;10;11;12", x + 198, y, 62, 30)
            c.Tag = gruppe
            s = ""
            For i = Year(Date) To Year(Date) + 4
                s = s & IIf(Len(s) > 0, ";", "") & i
            Next i
            Set c = modUI.Cbo(f, p, name & "_J", s, x + 264, y, 108, 30, "", True)
    End Select
    c.Tag = gruppe
End Sub

Private Sub BuildAbs(ByVal f As Object)
    Dim p As Object, a As Object, r As Long, n As Long, arten As String, raeume As String
    Set p = modUI.Ctl(f, "tab_ABS")
    modUI.Btn f, p, "1  Auftraggeber", "SUB", 8, 8, 160, 46, "1", 0, "sub_1"
    modUI.Btn f, p, "2  Veranstaltung", "SUB", 8, 58, 160, 46, "2", 0, "sub_2"
    modUI.Btn f, p, "3  Details und Konditionen", "SUB", 8, 108, 160, 46, "3", 0, "sub_3"
    modUI.Btn f, p, "Zwischenspeichern", "SAVE", 8, 176, 160, 40, "", 1
    modUI.Btn f, p, "Bildschirmtastatur", "KEYBOARD", 8, 222, 160, 36
    modUI.Lbl f, p, "", 8, 268, 160, 190, 8.5, False, RGB(110, 110, 110), "abshinweis"

    n = modDB.LastRow("tblEventTypen")
    For r = 2 To n
        arten = arten & IIf(Len(arten) > 0, ";", "") & modDB.GetS("tblEventTypen", r, "Art")
    Next r
    n = modDB.LastRow("tblRaeume")
    For r = 2 To n
        If modDB.GetN("tblRaeume", r, "Aktiv") = 1 Then raeume = raeume & IIf(Len(raeume) > 0, ";", "") & modDB.GetS("tblRaeume", r, "Name")
    Next r

    ' --- Seite 1: Auftraggeber
    Set a = modUI.Frm(p, "abs_1", 174, 0, 786, 468)
    Feld f, a, 0, 0, "Art des Auftraggebers", "k_Typ", "C", "Privatkunde (Verbraucher);Geschäftskunde;Öffentliche Einrichtung"
    Feld f, a, 0, 1, "Firma / Einrichtung", "k_Firma", "T", "", "B2B"
    Feld f, a, 0, 2, "Vertreten durch", "k_Vertreter", "T", "", "B2B"
    Feld f, a, 0, 3, "Kaufmann / juristische Person des öffentlichen Rechts", "k_Kaufmann", "K", "", "B2B"
    Feld f, a, 0, 4, "Anrede", "k_Anrede", "C", ";Frau;Herr"
    Feld f, a, 0, 5, "Vorname", "k_Vorname", "T"
    Feld f, a, 0, 6, "Nachname", "k_Nachname", "T"
    Feld f, a, 0, 7, "Straße, Hausnr.", "k_Strasse", "T"
    Feld f, a, 0, 8, "PLZ", "k_PLZ", "T"
    Feld f, a, 0, 9, "Ort", "k_Ort", "T"
    Feld f, a, 0, 10, "E-Mail", "k_Email", "T"
    Feld f, a, 0, 11, "Telefon", "k_Telefon", "T"
    Feld f, a, 1, 0, "Ansprechpartner", "v_Ansprechpartner", "T"
    Feld f, a, 1, 1, "USt-IdNr.", "k_UStID", "T", "", "B2B"
    modUI.Lbl f, a, "Abweichende Rechnungsanschrift (optional)", 402, 86, 370, 20, 10, True
    Feld f, a, 1, 3, "Name / Firma", "v_RechnungName", "T"
    Feld f, a, 1, 4, "Straße, Hausnr.", "v_RechnungStrasse", "T"
    Feld f, a, 1, 5, "PLZ", "v_RechnungPLZ", "T"
    Feld f, a, 1, 6, "Ort", "v_RechnungOrt", "T"

    ' --- Seite 2: Veranstaltung
    Set a = modUI.Frm(p, "abs_2", 174, 0, 786, 468)
    Feld f, a, 0, 0, "Veranstaltungsart", "v_Veranstaltungsart", "C", arten
    Feld f, a, 0, 1, "Datum (Tag/Monat/Jahr)", "v_Datum", "D"
    Feld f, a, 0, 2, "Beginn", "v_Beginn", "Z"
    Feld f, a, 0, 3, "Ende", "v_Ende", "Z"
    Feld f, a, 0, 4, "Personenzahl", "v_Personen", "N"
    Feld f, a, 0, 5, "Garantierte Mindestpersonenzahl", "v_MindestPersonen", "N"
    Feld f, a, 0, 6, "Raum / Bereich", "v_RaumID", "C", raeume
    Feld f, a, 0, 7, "Exklusive Raumnutzung", "v_Exklusiv", "K"
    Feld f, a, 0, 8, "Serviceform", "v_Serviceform", "C", "Menü;Buffet;À-la-carte;Tagung;Ohne"
    Feld f, a, 1, 0, "Aufbau ab", "v_AufbauAb", "Z", "", "AUFBAU"
    Feld f, a, 1, 1, "Abbau bis", "v_AbbauBis", "Z", "", "AUFBAU"
    Feld f, a, 1, 2, "Betrieb außerhalb der Öffnungszeiten", "v_Sonderoeffnung", "K"
    Feld f, a, 1, 3, "Externe Dienstleister (DJ, Band, Fotograf ...)", "v_Fremddienstleister", "K"
    Feld f, a, 1, 4, "Musik / Tanz", "v_Musik", "K", "", "MUSIK"
    Feld f, a, 1, 5, "Mitgebrachte Speisen/Getränke gewünscht", "v_EigeneSpeisen", "K"
    Feld f, a, 1, 6, "Technische Ausstattung", "v_Technik", "M", "", "TECHNIK"
    Feld f, a, 1, 8, "Personalbedarf (Sonderwunsch)", "v_Personalbedarf", "M", "", "PERSONAL"

    ' --- Seite 3: Details und Konditionen
    Set a = modUI.Frm(p, "abs_3", 174, 0, 786, 468)
    Feld f, a, 0, 0, "Dekoration", "v_Dekoration", "M", "", "DEKO"
    Feld f, a, 0, 2, "Sonderwünsche", "v_Sonderwuensche", "M"
    Feld f, a, 0, 4, "Individuelle Nebenabsprachen", "v_Nebenabsprachen", "M"
    modUI.Lbl f, a, "Nebenabsprachen gelten nur als individuell ausgehandelt, wenn der Verhandlungsverlauf in der Vorgangsakte dokumentiert ist (Typ »Aushandlung«).", 14, 232, 372, 40, 8.5, False, RGB(110, 110, 110)
    Feld f, a, 0, 8, "Budget des Auftraggebers", "v_Budget", "T"
    Feld f, a, 1, 0, "Zahlungsziel (Tage)", "v_ZahlungszielTage", "T"
    Feld f, a, 1, 1, "Anzahlung (%)", "v_AnzahlungProzent", "T"
    Feld f, a, 1, 2, "Anzahlung fällig am", "v_AnzahlungFaellig", "D"
    Feld f, a, 1, 3, "Angebot gültig bis", "v_AngebotGueltigBis", "D"
    Feld f, a, 1, 4, "Ort des Vertragsschlusses", "v_Abschlussort", "C", "In den Geschäftsräumen;Außerhalb (z. B. beim Kunden);Fernabsatz (Telefon/E-Mail)"
    Feld f, a, 1, 5, "Rabatt (%)", "v_RabattProzent", "T"
    f.State.Sets "sub", "1"
End Sub

Private Function MapOut(ByVal feld As String, ByVal wert As Variant) As String
    Dim i As Long
    Select Case feld
        Case "Typ"
            i = IIf(CStr(wert) = "B2B", 1, IIf(CStr(wert) = "OEFF", 2, 0))
            MapOut = Split("Privatkunde (Verbraucher);Geschäftskunde;Öffentliche Einrichtung", ";")(i)
        Case "Abschlussort"
            i = IIf(CStr(wert) = "AUSSERHALB", 1, IIf(CStr(wert) = "FERNABSATZ", 2, 0))
            MapOut = Split("In den Geschäftsräumen;Außerhalb (z. B. beim Kunden);Fernabsatz (Telefon/E-Mail)", ";")(i)
        Case "RaumID": MapOut = CStr(modDB.Lookup("tblRaeume", "ID", modUtil.ToNum(wert), "Name"))
        Case "Personen", "MindestPersonen", "ZahlungszielTage"
            If modUtil.ToNum(wert) > 0 Then MapOut = CStr(CLng(modUtil.ToNum(wert)))
        Case "AnzahlungProzent", "RabattProzent", "Budget"
            If modUtil.ToNum(wert) > 0 Then MapOut = modUtil.FmtNum(modUtil.ToNum(wert), IIf(modUtil.ToNum(wert) = Int(modUtil.ToNum(wert)), 0, 2))
        Case Else: MapOut = modUtil.Nz(wert)
    End Select
End Function

Private Function MapIn(ByVal feld As String, ByVal text As String) As Variant
    Select Case feld
        Case "Typ": MapIn = IIf(Left$(text, 1) = "G", "B2B", IIf(Left$(text, 1) = "Ö", "OEFF", "B2C"))
        Case "Abschlussort": MapIn = IIf(Left$(text, 1) = "A", "AUSSERHALB", IIf(Left$(text, 1) = "F", "FERNABSATZ", "GESCHAEFTSRAUM"))
        Case "RaumID": MapIn = modUtil.ToNum(modDB.Lookup("tblRaeume", "Name", text, "ID"))
        Case "Personen", "MindestPersonen", "ZahlungszielTage", "AnzahlungProzent", "RabattProzent", "Budget": MapIn = modUtil.ToNum(text)
        Case Else: MapIn = Trim$(text)
    End Select
End Function

Private Sub SetCbo(ByVal c As Object, ByVal wert As String)
    Dim i As Long
    If c.Style = 0 Then
        c.Text = wert
        Exit Sub
    End If
    c.ListIndex = -1
    For i = 0 To c.ListCount - 1
        If StrComp(CStr(c.List(i)), wert, vbTextCompare) = 0 Then
            c.ListIndex = i
            Exit Sub
        End If
    Next i
    If Len(wert) > 0 Then
        c.AddItem wert
        c.ListIndex = c.ListCount - 1
    End If
End Sub

Private Sub LoadAbsprache(ByVal f As Object)
    Dim v As clsDict, k As clsDict, c As Object, n As String, feld As String, d As clsDict, dt As Variant, df As Variant
    Set v = modAgreement.GetVorgang(Vid(f))
    Set k = modAgreement.KundeOf(Vid(f))
    modUI.Loading = True
    For Each c In f.Controls
        n = c.Name
        If (Left$(n, 2) = "v_" Or Left$(n, 2) = "k_") And InStr(3, n, "_") = 0 Then
            feld = Mid$(n, 3)
            If Left$(n, 2) = "v_" Then
                Set d = v
            Else
                Set d = k
            End If
            Select Case TypeName(c)
                Case "CheckBox": c.Value = (d.GetN(feld) = 1)
                Case "ComboBox": SetCbo c, MapOut(feld, d.Item(feld))
                Case "TextBox": c.Text = MapOut(feld, d.Item(feld))
            End Select
        End If
    Next c
    For Each df In Split(DATUMSFELDER, "|")
        dt = v.GetD(CStr(df))
        If IsEmpty(dt) Then
            modUI.Ctl(f, "v_" & CStr(df) & "_T").ListIndex = -1
            modUI.Ctl(f, "v_" & CStr(df) & "_M").ListIndex = -1
            modUI.Ctl(f, "v_" & CStr(df) & "_J").Text = ""
        Else
            modUI.Ctl(f, "v_" & CStr(df) & "_T").ListIndex = Day(dt) - 1
            modUI.Ctl(f, "v_" & CStr(df) & "_M").ListIndex = Month(dt) - 1
            modUI.Ctl(f, "v_" & CStr(df) & "_J").Text = CStr(Year(dt))
        End If
    Next df
    modUI.Loading = False
    ApplyMaske f
    ShowSub f, f.State.Gets("sub")
End Sub

' Dynamische Eingabemaske: blendet Feldgruppen abhaengig von Veranstaltungsart und Kundentyp ein/aus.
Private Sub ApplyMaske(ByVal f As Object)
    Dim c As Object, gruppen As String, b2b As Boolean, hinweis As String
    gruppen = modAgreement.EventGruppen(modUI.Ctl(f, "v_Veranstaltungsart").Text)
    b2b = (Left$(modUI.Ctl(f, "k_Typ").Text, 1) <> "P")
    For Each c In f.Controls
        If Len(c.Tag) > 0 Then
            If c.Tag = "B2B" Then
                c.Visible = b2b
            ElseIf modUtil.InList(c.Tag, "AUFBAU|TECHNIK|DEKO|MUSIK|PERSONAL") Then
                c.Visible = modUtil.InList(c.Tag, gruppen, ";")
            End If
        End If
    Next c
    hinweis = CStr(modDB.Lookup("tblEventTypen", "Art", modUI.Ctl(f, "v_Veranstaltungsart").Text, "Hinweis"))
    modUI.Ctl(f, "abshinweis").Caption = "Die Maske passt sich der Veranstaltungsart an." & IIf(Len(hinweis) > 0, vbLf & vbLf & "Hinweis: " & hinweis, "")
End Sub

Private Sub ShowSub(ByVal f As Object, ByVal nr As String)
    Dim i As Long
    If Len(nr) = 0 Then nr = "1"
    For i = 1 To 3
        modUI.Ctl(f, "abs_" & i).Visible = (CStr(i) = nr)
        modUI.Ctl(f, "sub_" & i).BackColor = IIf(CStr(i) = nr, RGB(214, 228, 240), RGB(255, 255, 255))
    Next i
    f.State.Sets "sub", nr
End Sub

Private Sub SaveAbsprache(ByVal f As Object)
    Dim v As clsDict, k As clsDict, c As Object, n As String, feld As String, df As Variant, t As String, m As String, j As String
    Dim geaendert As Collection, personenAlt As Double, dt As Variant, impact As String
    If Not modUI.HasCtl(f, "tab_ABS") Then Exit Sub
    Set v = modAgreement.GetVorgang(Vid(f))
    Set k = modAgreement.KundeOf(Vid(f))
    personenAlt = v.GetN("Personen")
    For Each c In f.Controls
        n = c.Name
        If (Left$(n, 2) = "v_" Or Left$(n, 2) = "k_") And InStr(3, n, "_") = 0 Then
            feld = Mid$(n, 3)
            Select Case TypeName(c)
                Case "CheckBox"
                    If Left$(n, 2) = "v_" Then
                        v.Sets feld, IIf(c.Value, 1, 0)
                    Else
                        k.Sets feld, IIf(c.Value, 1, 0)
                    End If
                Case "ComboBox", "TextBox"
                    If Left$(n, 2) = "v_" Then
                        v.Sets feld, MapIn(feld, c.Text)
                    Else
                        k.Sets feld, MapIn(feld, c.Text)
                    End If
            End Select
        End If
    Next c
    For Each df In Split(DATUMSFELDER, "|")
        t = modUI.Ctl(f, "v_" & CStr(df) & "_T").Text
        m = modUI.Ctl(f, "v_" & CStr(df) & "_M").Text
        j = modUI.Ctl(f, "v_" & CStr(df) & "_J").Text
        If Len(t) > 0 And Len(m) > 0 And Len(j) > 0 Then
            dt = modUtil.ParseDate(t & "." & m & "." & j)
            If IsEmpty(dt) Then Err.Raise modUtil.ERR_BASE + 990, "UI", "Ungültiges Datum im Feld »" & CStr(df) & "«: " & t & "." & m & "." & j
            v.Sets CStr(df), dt
        Else
            v.Sets CStr(df), ""
        End If
    Next df
    If k.Gets("Typ") = "OEFF" Then k.Sets "Kaufmann", 1
    modAgreement.ApplyEventDefaults v
    modAgreement.SaveKunde k
    Set geaendert = modAgreement.SaveVorgang(v)
    If v.GetN("Personen") <> personenAlt And v.GetN("Personen") > 0 Then modCatalog.SyncPersonen Vid(f), v.GetN("Personen")
    If geaendert.Count > 0 And modContract.LatestContractId(Vid(f)) > 0 And modSecurity.Can("INTERN_SEHEN") Then
        impact = modContract.ChangeImpactText(Vid(f))
        If Len(impact) > 0 Then
            modUI.Info "Vertragsrelevante Angaben wurden geändert. Folgende Vertragsbestandteile müssen angepasst werden:" & vbLf & vbLf & impact & vbLf & _
                       IIf(modContract.SignedContractId(Vid(f)) > 0, "Der unterzeichnete Vertrag bleibt unverändert; bitte einen Nachtrag erzeugen (Reiter Vertrag).", "Bitte eine neue Vertragsversion erzeugen (Reiter Vertrag).")
        End If
    End If
End Sub

' ================================================================ Leistungen (Beratungskatalog)
Private Sub BuildLei(ByVal f As Object)
    Dim p As Object, i As Long, t As Object, lb As Object, k As Variant
    Set p = modUI.Ctl(f, "tab_LEI")
    Set lb = modUI.Lst(f, p, "kat", 8, 6, 168, 340, 1, "", "KAT")
    lb.AddItem "Schnellwahl"
    lb.AddItem "Alle Leistungen"
    For Each k In Split(modCatalog.KATEGORIEN, "|")
        lb.AddItem CStr(k)
    Next k
    modUI.Lbl f, p, "Suche", 8, 352, 100, 14, 9
    modUI.Txt f, p, "ksuche", 8, 368, 168, 30, False, "KSUCHE"
    modUI.Btn f, p, "Bildschirmtastatur", "KEYBOARD", 8, 404, 168, 34
    For i = 0 To TILES - 1
        Set t = modUI.Frm(p, "tile" & i, 184 + (i Mod 2) * 262, 6 + (i \ 2) * 130, 256, 124, RGB(255, 255, 255), True)
        modUI.Lbl f, t, "", 8, 4, 180, 32, 10.5, True, modUI.ColNav(), "tn" & i
        modUI.Lbl f, t, "", 8, 38, 184, 44, 8.5, False, RGB(90, 90, 90), "td" & i
        modUI.Lbl f, t, "", 8, 90, 136, 28, 10.5, True, , "tp" & i
        modUI.Img f, t, "ti" & i, 196, 4, 54, 54
        modUI.Btn f, t, "+ Hinzufügen", "ADD", 148, 84, 102, 34, CStr(i), 1, "tb" & i
    Next i
    modUI.Btn f, p, "<  Zurück", "PREV", 184, 398, 100, 38
    modUI.Lbl f, p, "", 292, 408, 150, 20, 10, False, , "pageinfo"
    modUI.Btn f, p, "Weiter  >", "NEXT", 446, 398, 100, 38
    modUI.Lbl f, p, "", 184, 440, 520, 26, 9, False, modUI.ColWarn(), "khinweis"
    modUI.Lbl f, p, "Ihre Auswahl", 712, 6, 240, 18, 11, True, modUI.ColNav()
    modUI.Lst f, p, "pos", 712, 26, 242, 196, 4, "0;128;40;70"
    modUI.Btn f, p, "-", "MINUS", 712, 226, 56, 40
    modUI.Btn f, p, "+", "PLUS", 772, 226, 56, 40
    modUI.Btn f, p, "Entfernen", "REMOVE", 832, 226, 122, 40
    modUI.Lbl f, p, "", 712, 272, 242, 16, 9.5, False, , "sumNetto"
    modUI.Lbl f, p, "", 712, 288, 242, 16, 9.5, False, , "sumUst"
    modUI.Lbl f, p, "", 712, 306, 242, 26, 15, True, modUI.ColNav(), "sumBrutto"
    modUI.Lbl f, p, "", 712, 334, 242, 30, 9, False, , "mu"
    modUI.Lbl f, p, "", 712, 366, 242, 98, 9, False, , "intern"
End Sub

Private Function IstB2C(ByVal f As Object) As Boolean
    IstB2C = (modUtil.Nz(modAgreement.KundeOf(Vid(f)).Gets("Typ"), "B2C") = "B2C")
End Function

Private Sub RefreshLei(ByVal f As Object)
    RefreshTiles f
    RefreshAuswahl f
End Sub

Private Sub RefreshTiles(ByVal f As Object)
    Dim rows As Collection, kat As String, page As Long, pages As Long, i As Long, r As Long, idx As Long, b2c As Boolean, bild As String
    kat = f.State.Gets("kat")
    If Len(modUI.Ctl(f, "ksuche").Text) > 0 Then
        Set rows = modCatalog.CatalogRows("", modUI.Ctl(f, "ksuche").Text)
    ElseIf kat = "Schnellwahl" Then
        Set rows = modCatalog.CatalogRows("", "", True)
    ElseIf kat = "Alle Leistungen" Then
        Set rows = modCatalog.CatalogRows("")
    Else
        Set rows = modCatalog.CatalogRows(kat)
    End If
    pages = (rows.Count + TILES - 1) \ TILES
    If pages < 1 Then pages = 1
    page = CLng(f.State.GetN("page"))
    If page > pages - 1 Then page = pages - 1
    If page < 0 Then page = 0
    f.State.Sets "page", page
    b2c = IstB2C(f)
    For i = 0 To TILES - 1
        idx = page * TILES + i + 1
        If idx <= rows.Count Then
            r = CLng(rows.Item(idx))
            modUI.Ctl(f, "tile" & i).Visible = True
            modUI.Ctl(f, "tn" & i).Caption = modDB.GetS("tblKatalog", r, "Bezeichnung")
            modUI.Ctl(f, "td" & i).Caption = modDB.GetS("tblKatalog", r, "Beschreibung")
            If b2c Then
                modUI.Ctl(f, "tp" & i).Caption = modUtil.FmtEuro(modDB.GetN("tblKatalog", r, "BruttoVK")) & vbLf & "je " & modDB.GetS("tblKatalog", r, "Einheit")
            Else
                modUI.Ctl(f, "tp" & i).Caption = modUtil.FmtEuro(modDB.GetN("tblKatalog", r, "NettoVK")) & " netto" & vbLf & "je " & modDB.GetS("tblKatalog", r, "Einheit")
            End If
            f.State.Sets "tile" & i, CLng(modDB.GetN("tblKatalog", r, "ID"))
            bild = modDB.GetS("tblKatalog", r, "Bild")
            modUI.Ctl(f, "ti" & i).Visible = False
            If Len(bild) > 0 Then
                On Error Resume Next
                If Len(Dir$(bild)) > 0 Then
                    modUI.Ctl(f, "ti" & i).Picture = LoadPicture(bild)
                    modUI.Ctl(f, "ti" & i).Visible = (Err.Number = 0)
                End If
                On Error GoTo 0
            End If
        Else
            modUI.Ctl(f, "tile" & i).Visible = False
            f.State.Sets "tile" & i, 0
        End If
    Next i
    modUI.Ctl(f, "pageinfo").Caption = "Seite " & (page + 1) & " von " & pages & "  (" & rows.Count & ")"
End Sub

Private Sub RefreshAuswahl(ByVal f As Object)
    Dim lb As Object, rr As Variant, r As Long, t As clsDict, b2c As Boolean, v As clsDict, c As clsDict, sel As Long, summe As Double, s As Collection, i As Long, best As String
    Set lb = modUI.Ctl(f, "pos")
    sel = lb.ListIndex
    lb.Clear
    b2c = IstB2C(f)
    Set v = modAgreement.GetVorgang(Vid(f))
    For Each rr In modCatalog.Positions(Vid(f))
        r = CLng(rr)
        summe = modDB.GetN("tblPositionen", r, "Menge") * modDB.GetN("tblPositionen", r, "EinzelNetto") * (1 - v.GetN("RabattProzent") / 100)
        If b2c Then summe = summe * (1 + modDB.GetN("tblPositionen", r, "UStSatz") / 100)
        lb.AddItem CStr(CLng(modDB.GetN("tblPositionen", r, "ID")))
        lb.List(lb.ListCount - 1, 1) = modDB.GetS("tblPositionen", r, "Bezeichnung")
        lb.List(lb.ListCount - 1, 2) = CStr(modDB.GetN("tblPositionen", r, "Menge"))
        lb.List(lb.ListCount - 1, 3) = modUtil.FmtNum(summe, 2)
    Next rr
    If sel >= 0 And sel < lb.ListCount Then lb.ListIndex = sel
    Set t = modCatalog.Totals(Vid(f))
    modUI.Ctl(f, "sumNetto").Caption = "Summe netto: " & modUtil.FmtEuro(t.GetN("Netto"))
    modUI.Ctl(f, "sumUst").Caption = "Umsatzsteuer: " & modUtil.FmtEuro(t.GetN("USt"))
    modUI.Ctl(f, "sumBrutto").Caption = "Gesamt: " & modUtil.FmtEuro(t.GetN("Brutto"))
    If v.GetN("Mindestumsatz") > 0 Then
        modUI.Ctl(f, "mu").Caption = "Vereinbarter Mindestumsatz: " & modUtil.FmtEuro(v.GetN("Mindestumsatz")) & " netto"
    Else
        modUI.Ctl(f, "mu").Caption = ""
    End If
    ' interne Live-Kalkulation (nicht im Kundenmodus)
    If modSecurity.Can("INTERN_SEHEN") And t.GetN("Anzahl") > 0 Then
        Set c = modPricing.Calculate(Vid(f))
        best = ""
        If c.Gets("Bewertung") <> "RENTABEL" Then
            Set s = modPricing.Suggestions(Vid(f))
            best = vbLf & "Vorschlag: Raummiete " & modUtil.FmtEuro(s.Item(1).GetN("Raummiete")) & " oder Mindestumsatz " & modUtil.FmtEuro(s.Item(2).GetN("Mindestumsatz")) & " (Reiter Kalkulation)"
        End If
        modUI.Ctl(f, "intern").Caption = "INTERN  " & c.Gets("Bewertung") & vbLf & "Deckungsbeitrag " & modUtil.FmtEuro(c.GetN("DB3")) & " = " & modUtil.FmtPct(c.GetN("DBQuote")) & _
            " (Ziel " & modUtil.FmtPct(c.GetN("ZielQuote")) & ")" & best & IIf(Len(c.Gets("Warnung")) > 0, vbLf & c.Gets("Warnung"), "")
        modUI.Ctl(f, "intern").ForeColor = IIf(c.Gets("Bewertung") = "RENTABEL", modUI.ColStufe("GRUEN"), IIf(c.Gets("Bewertung") = "GRENZWERTIG", modUI.ColStufe("ORANGE"), modUI.ColStufe("ROT")))
    Else
        modUI.Ctl(f, "intern").Caption = ""
    End If
    RefreshHeader f
End Sub

' ================================================================ Kalkulation (intern)
Private Sub BuildKal(ByVal f As Object)
    Dim p As Object, c As Object
    Set p = modUI.Ctl(f, "tab_KAL")
    Set c = modUI.Txt(f, p, "kreport", 8, 6, 440, 300, True, "", True)
    c.Font.Name = "Consolas"
    modUI.Lbl f, p, "Unternehmensrichtlinien", 8, 310, 300, 16, 10, True
    modUI.Txt f, p, "kpolicy", 8, 328, 440, 134, True, "", True
    modUI.Lbl f, p, "Abrechnungsmodelle (Vorschläge der Kalkulationsengine)", 456, 6, 490, 16, 10, True
    modUI.Lst f, p, "ksug", 456, 24, 496, 150, 5, "22;232;122;64;48", "KSEL"
    modUI.Txt f, p, "kgrund", 456, 178, 496, 132, True, "", True
    modUI.Btn f, p, "Vorschlag übernehmen", "KAPPLY", 456, 316, 200, 42, "", 1
    modUI.Btn f, p, "Rabatt genehmigen (GF)", "KRABATT", 664, 316, 170, 42
    modUI.Txt f, p, "kempf", 456, 364, 496, 98, True, "", True
End Sub

Private Sub RefreshKal(ByVal f As Object)
    Dim lb As Object, s As Variant, e As clsDict, werte As String
    modUI.Ctl(f, "kreport").Text = Replace(modPricing.Report(Vid(f)), vbLf, vbCrLf)
    modUI.Ctl(f, "kpolicy").Text = Replace(modPolicy.AsText(Vid(f)), vbLf, vbCrLf)
    Set lb = modUI.Ctl(f, "ksug")
    modUI.Loading = True
    lb.Clear
    For Each s In modPricing.Suggestions(Vid(f))
        werte = ""
        If s.GetN("Raummiete") > 0 Then werte = "Miete " & modUtil.FmtNum(s.GetN("Raummiete"), 0)
        If s.GetN("Mindestumsatz") > 0 Then werte = werte & IIf(Len(werte) > 0, " / ", "") & "MU " & modUtil.FmtNum(s.GetN("Mindestumsatz"), 0)
        If s.GetN("PauschalePP") > 0 Then werte = modUtil.FmtNum(s.GetN("PauschalePP"), 2) & " p. P."
        If s.GetN("Machbar") <> 1 Then werte = "nicht empfohlen"
        lb.AddItem CStr(s.GetN("Modell"))
        lb.List(lb.ListCount - 1, 1) = s.Gets("Titel")
        lb.List(lb.ListCount - 1, 2) = werte
        lb.List(lb.ListCount - 1, 3) = modUtil.FmtNum(s.GetN("DB"), 0)
        lb.List(lb.ListCount - 1, 4) = modUtil.FmtPct(s.GetN("DBQuote"))
    Next s
    modUI.Loading = False
    modUI.Ctl(f, "kgrund").Text = "Modell antippen, um die wirtschaftliche Begründung anzuzeigen."
    Set e = modPricing.Empfehlungen(Vid(f))
    modUI.Ctl(f, "kempf").Text = e.Gets("AnzahlungText") & vbCrLf & e.Gets("VerlaengerungText") & vbCrLf & e.Gets("PersonalText") & vbCrLf & e.Gets("UntergrenzeText")
End Sub

' ================================================================ Vertrag
Private Sub BuildVer(ByVal f As Object)
    Dim p As Object, vi As Object
    Set p = modUI.Ctl(f, "tab_VER")
    modUI.Cbo f, p, "vver", "", 8, 6, 290, 30, "VSEL"
    modUI.Btn f, p, "Version speichern", "VSAVE", 304, 4, 128, 34, "", 1
    modUI.Btn f, p, "Prüfen", "VCHECK", 436, 4, 80, 34, "", 0, "btnVCHECK"
    modUI.Btn f, p, "Gegenprüfung", "VADV", 520, 4, 108, 34, "", 0, "btnVADV"
    modUI.Btn f, p, "Freigeben", "VAPPROVE", 632, 4, 92, 34, "", 0, "btnVAPPROVE"
    modUI.Btn f, p, "PDF-Entwurf", "VPDF", 728, 4, 104, 34
    modUI.Btn f, p, "Vergleichen", "VDIFF", 836, 4, 116, 34
    modUI.Lbl f, p, "", 8, 42, 944, 16, 9, True, modUI.ColWarn(), "vimpact"
    modUI.Txt f, p, "vtext", 8, 60, 520, 402, True, "", True
    Set vi = modUI.Frm(p, "vintern", 536, 60, 418, 402)
    modUI.Lst f, vi, "vfind", 0, 0, 416, 168, 3, "0;70;336", "VFIND"
    modUI.Btn f, vi, "Erläuterung ein/aus", "VTOGGLE", 0, 172, 136, 30
    modUI.Btn f, vi, "Alle Feststellungen", "VALL", 140, 172, 130, 30
    modUI.Btn f, vi, "Gegenprüfung", "VSHOWADV", 274, 172, 142, 30
    modUI.Txt f, vi, "vdetail", 0, 206, 416, 196, True, "", True
End Sub

' Aktuell gewaehlte Vertragsversion (0 = Live-Vorschau).
Private Function SelCid(ByVal f As Object) As Long
    SelCid = CLng(f.State.GetN("cid"))
End Function

Private Sub RefreshVer(ByVal f As Object, ByVal neuLaden As Boolean)
    Dim cb As Object, rr As Variant, r As Long, vid0 As String, ids As String, impact As String, i As Long, wahl As Long
    vid0 = Vid(f)
    Set cb = modUI.Ctl(f, "vver")
    If neuLaden Then
        modUI.Loading = True
        cb.Clear
        cb.AddItem "Live-Vorschau (aktueller Stand der Absprache)"
        ids = "0"
        For Each rr In modDB.RowsWhere("tblVertraege", "VorgangID", vid0)
            r = CLng(rr)
            cb.AddItem "Version " & modDB.GetS("tblVertraege", r, "Version") & " - " & modDB.GetS("tblVertraege", r, "Art") & " - " & modDB.GetS("tblVertraege", r, "Status")
            ids = ids & ";" & CLng(modDB.GetN("tblVertraege", r, "ID"))
        Next rr
        f.State.Sets "cids", ids
        wahl = 0
        For i = 0 To UBound(Split(ids, ";"))
            If CLng(Split(ids, ";")(i)) = SelCid(f) And SelCid(f) > 0 Then wahl = i
        Next i
        cb.ListIndex = wahl
        modUI.Loading = False
        f.State.Sets "cid", CLng(Split(ids, ";")(wahl))
    End If
    If SelCid(f) = 0 Then
        modUI.Ctl(f, "vtext").Text = Replace(modContract.VirtualText(vid0), vbLf, vbCrLf)
    Else
        modUI.Ctl(f, "vtext").Text = Replace(modContract.ContractText(SelCid(f)), vbLf, vbCrLf)
    End If
    modUI.Ctl(f, "vtext").SelStart = 0
    impact = modContract.ChangeImpactText(vid0)
    If Len(impact) > 0 Then
        modUI.Ctl(f, "vimpact").Caption = "Absprache weicht von der letzten Vertragsversion ab (" & modContract.ChangeImpact(vid0).Count & " Bestandteile) - neue Version bzw. Nachtrag speichern."
    Else
        modUI.Ctl(f, "vimpact").Caption = ""
    End If
    FillFindings f
End Sub

Private Sub FillFindings(ByVal f As Object)
    Dim lb As Object, rr As Variant, r As Long, cid As Long
    Set lb = modUI.Ctl(f, "vfind")
    modUI.Loading = True
    lb.Clear
    cid = SelCid(f)
    If cid > 0 Then
        For Each rr In modDB.RowsWhere("tblPruefung", "VertragID", cid)
            r = CLng(rr)
            If modDB.GetS("tblPruefung", r, "Instanz") = "VALIDIERUNG" Then
                lb.AddItem CStr(CLng(modDB.GetN("tblPruefung", r, "ID")))
                lb.List(lb.ListCount - 1, 1) = modDB.GetS("tblPruefung", r, "Stufe")
                lb.List(lb.ListCount - 1, 2) = IIf(modDB.GetN("tblPruefung", r, "KlauselNr") > 0, ChrW$(167) & " " & modDB.GetN("tblPruefung", r, "KlauselNr") & " ", "") & modDB.GetS("tblPruefung", r, "Titel")
            End If
        Next rr
    End If
    modUI.Loading = False
    If cid = 0 Then
        modUI.Ctl(f, "vdetail").Text = "Live-Vorschau: Zum Prüfen bitte zuerst eine Version speichern." & vbCrLf & vbCrLf & modLegalCheck.DISCLAIMER
    ElseIf lb.ListCount = 0 Then
        modUI.Ctl(f, "vdetail").Text = "Diese Version wurde noch nicht geprüft."
    Else
        modUI.Ctl(f, "vdetail").Text = "Gesamtergebnis: " & modLegalCheck.WorstLevel(cid) & vbCrLf & "Feststellung antippen für Begründung, Rechtsgrundlage, Angriffspunkte und Verbesserungsvorschlag." & vbCrLf & vbCrLf & modLegalCheck.DISCLAIMER
    End If
End Sub

Private Function FindingDetail(ByVal id As Long) As String
    Dim r As Long, s As String, kr As Long, cr As Variant, key As String
    r = modDB.FindRow("tblPruefung", "ID", id)
    If r = 0 Then Exit Function
    s = "[" & modDB.GetS("tblPruefung", r, "Stufe") & "] " & modDB.GetS("tblPruefung", r, "Titel") & vbCrLf & vbCrLf
    s = s & "Begründung: " & modDB.GetS("tblPruefung", r, "Begruendung") & vbCrLf
    s = s & "Rechtsgrundlage: " & modDB.GetS("tblPruefung", r, "Rechtsgrundlage") & vbCrLf
    If Len(modDB.GetS("tblPruefung", r, "Angriffspunkte")) > 0 Then s = s & "Angriffspunkte: " & modDB.GetS("tblPruefung", r, "Angriffspunkte") & vbCrLf
    If Len(modDB.GetS("tblPruefung", r, "Vorschlag")) > 0 Then s = s & "Verbesserung: " & modDB.GetS("tblPruefung", r, "Vorschlag") & vbCrLf
    If Len(modDB.GetS("tblPruefung", r, "Alternative")) > 0 Then s = s & "Alternative Formulierung: " & modDB.GetS("tblPruefung", r, "Alternative") & vbCrLf
    s = s & "Prüfdatum: " & modUtil.FmtDate(modDB.GetV("tblPruefung", r, "Pruefdatum")) & vbCrLf
    s = s & "Verifizierungsstatus: " & modDB.GetS("tblPruefung", r, "Verifizierung") & vbCrLf
    ' interne Erlaeuterung der Bibliotheksklausel
    For Each cr In modDB.RowsWhere("tblVertragsklauseln", "VertragID", modDB.GetN("tblPruefung", r, "VertragID"))
        If modDB.GetN("tblVertragsklauseln", CLng(cr), "Nr") = modDB.GetN("tblPruefung", r, "KlauselNr") Then key = modDB.GetS("tblVertragsklauseln", CLng(cr), "KlauselKey")
    Next cr
    If Len(key) > 0 Then
        kr = modDB.FindRow("tblKlauseln", "KlauselKey", key)
        If kr > 0 Then s = s & vbCrLf & "Erläuterung zur Klausel (" & key & "): " & modDB.GetS("tblKlauseln", kr, "Erlaeuterung") & vbCrLf
    End If
    FindingDetail = Replace(s & vbCrLf & modLegalCheck.DISCLAIMER, vbLf, vbCrLf)
    FindingDetail = Replace(FindingDetail, vbCr & vbCr, vbCr)
End Function

' ================================================================ Vorgangsakte
Private Sub BuildAkt(ByVal f As Object)
    Dim p As Object, i As Long, typen() As String
    Set p = modUI.Ctl(f, "tab_AKT")
    modUI.Lbl f, p, "Verlauf (Absprachen, Kommunikation, Versionen, Zahlungen)", 8, 4, 560, 16, 10, True
    modUI.Lst f, p, "jlist", 8, 22, 562, 236, 4, "0;116;96;340", "JSEL"
    modUI.Txt f, p, "jdetail", 8, 262, 562, 116, True, "", True
    typen = Split("Telefonat|E-Mail|Gesprächsnotiz|Aushandlung|Bestätigung", "|")
    For i = 0 To 4
        modUI.Btn f, p, "+ " & typen(i), "JADD", 8 + i * 113, 384, 109, 38, typen(i)
    Next i
    modUI.Btn f, p, "Stornierung erfassen", "JSTORNO", 8, 426, 180, 38, "", 3
    modUI.Btn f, p, "Akte exportieren", "JEXPORT", 194, 426, 150, 38
    modUI.Lbl f, p, "Dokumente des Vorgangs", 580, 4, 370, 16, 10, True
    modUI.Txt f, p, "dsuche", 580, 22, 250, 28, False, "DSUCHE"
    modUI.Btn f, p, "Öffnen", "DOPEN", 836, 22, 116, 28, "", 1
    modUI.Lst f, p, "dlist", 580, 54, 372, 170, 2, "0;366"
    modUI.Lbl f, p, "Zahlungen", 580, 232, 370, 16, 10, True
    modUI.Lst f, p, "zlist", 580, 250, 372, 128, 2, "0;366"
    modUI.Btn f, p, "Zahlung als erhalten buchen", "ZOK", 580, 384, 220, 38
End Sub

Private Sub RefreshAkt(ByVal f As Object)
    Dim lb As Object, rr As Variant, r As Long, d As Variant, i As Long, rows As Collection
    Set lb = modUI.Ctl(f, "jlist")
    modUI.Loading = True
    lb.Clear
    Set rows = modDB.RowsWhere("tblJournal", "VorgangID", Vid(f))
    For i = rows.Count To 1 Step -1
        r = CLng(rows.Item(i))
        lb.AddItem CStr(CLng(modDB.GetN("tblJournal", r, "ID")))
        lb.List(lb.ListCount - 1, 1) = modDB.GetS("tblJournal", r, "Zeit")
        lb.List(lb.ListCount - 1, 2) = modDB.GetS("tblJournal", r, "Typ")
        lb.List(lb.ListCount - 1, 3) = IIf(modDB.GetN("tblJournal", r, "Vertragsrelevant") = 1, "[!] ", "") & modDB.GetS("tblJournal", r, "Betreff")
    Next i
    Set lb = modUI.Ctl(f, "dlist")
    lb.Clear
    For Each d In modDocument.ListFiles(Vid(f), modUI.Ctl(f, "dsuche").Text)
        lb.AddItem CStr(d)
        lb.List(lb.ListCount - 1, 1) = Mid$(CStr(d), InStrRev(CStr(d), Application.PathSeparator) + 1)
    Next d
    Set lb = modUI.Ctl(f, "zlist")
    lb.Clear
    For Each rr In modDB.RowsWhere("tblZahlungen", "VorgangID", Vid(f))
        r = CLng(rr)
        lb.AddItem CStr(CLng(modDB.GetN("tblZahlungen", r, "ID")))
        lb.List(lb.ListCount - 1, 1) = modDB.GetS("tblZahlungen", r, "Art") & "  " & modUtil.FmtEuro(modDB.GetN("tblZahlungen", r, "Betrag")) & "  fällig " & _
            modUtil.FmtDate(modDB.GetV("tblZahlungen", r, "FaelligAm")) & "  " & modDB.GetS("tblZahlungen", r, "Status") & " " & modUtil.FmtDate(modDB.GetV("tblZahlungen", r, "ErhaltenAm"))
    Next rr
    modUI.Loading = False
End Sub

' ================================================================ Abschluss
Private Sub BuildAbl(ByVal f As Object)
    Dim p As Object
    Set p = modUI.Ctl(f, "tab_ABL")
    modUI.Txt f, p, "astatus", 8, 6, 462, 300, True, "", True
    modUI.Lbl f, p, "Hinweis zur Form: Die Unterschrift auf dem Touchscreen ist eine einfache elektronische Signatur. Sie ist keine qualifizierte elektronische Signatur und ersetzt nicht die gesetzliche Schriftform. " & _
        "Für die hier unterstützten Vertragstypen ist nach den hinterlegten Regeln keine gesetzliche Schriftform bekannt; im Zweifel anwaltlich klären. Zur Beweissicherung wird die Vertragskopie mit Prüfwert unmittelbar per E-Mail versendet.", _
        8, 312, 462, 150, 9, False, RGB(90, 90, 90)
    modUI.Btn f, p, "1   Vertragsvorschau (PDF) öffnen", "APDF", 480, 6, 472, 46
    modUI.Chk f, p, "abest", "2   Der Auftraggeber hat den Vertrag vollständig gelesen und bestätigt den Inhalt ausdrücklich.", 484, 58, 466, 42, "ABEST"
    modUI.Btn f, p, "3   Unterschrift Auftraggeber", "ASIG", 480, 106, 232, 52, "KUNDE", 1
    modUI.Btn f, p, "4   Unterschrift Unternehmen", "ASIG", 720, 106, 232, 52, "FIRMA", 1
    modUI.Btn f, p, "5   Vertrag abschließen (finale PDF mit Prüfwert)", "AFINAL", 480, 164, 472, 52, "", 2
    modUI.Btn f, p, "6   Vertrag per E-Mail senden", "AMAIL", 480, 222, 472, 46
    modUI.Btn f, p, "Unterzeichnete PDF öffnen", "AOPEN", 480, 276, 232, 40
    modUI.Btn f, p, "Integrität prüfen (SHA-256)", "AVERIFY", 720, 276, 232, 40
    modUI.Btn f, p, "Anzahlungsanforderung senden", "AANZ", 480, 322, 232, 40
    modUI.Btn f, p, "Erinnerung senden", "AERINN", 720, 322, 232, 40
End Sub

Private Sub RefreshAbl(ByVal f As Object)
    Dim cid As Long, c As clsDict, s As String
    cid = modContract.LatestContractId(Vid(f))
    modUI.Loading = True
    If cid = 0 Then
        s = "Es ist noch keine Vertragsversion gespeichert." & vbCrLf & "Bitte im Reiter »Vertrag« eine Version speichern, prüfen und freigeben."
        modUI.Ctl(f, "abest").Value = False
    Else
        Set c = modContract.GetContract(cid)
        s = c.Gets("Art") & " - Version " & c.Gets("Version") & vbCrLf
        s = s & "Status: " & c.Gets("Status") & IIf(c.GetN("Gesperrt") = 1, "  (gesperrt - Änderungen nur per Nachtrag)", "") & vbCrLf
        s = s & "Erstellt: " & modUtil.FmtDate(c.Item("ErstelltAm")) & " von " & c.Gets("ErstelltVon") & vbCrLf
        If modSecurity.Can("INTERN_SEHEN") Then
            If modLegalCheck.HasRun(cid) Then
                s = s & "Prüfergebnis: " & modLegalCheck.WorstLevel(cid) & vbCrLf
            Else
                s = s & "Prüfung: noch nicht durchgeführt" & vbCrLf
            End If
        End If
        s = s & "Freigabe: " & IIf(Len(c.Gets("FreigabeVon")) > 0, c.Gets("FreigabeVon") & " am " & modUtil.FmtDate(c.Item("FreigabeAm")), "ausstehend") & vbCrLf
        s = s & "Inhalt bestätigt: " & IIf(c.GetN("Bestaetigt") = 1, "ja", "nein") & vbCrLf
        s = s & "Unterschrift Auftraggeber: " & IIf(Len(c.Gets("SigKundeAm")) > 0, c.Gets("SigKundeName") & ", " & c.Gets("SigKundeAm"), "ausstehend") & vbCrLf
        s = s & "Unterschrift Unternehmen: " & IIf(Len(c.Gets("SigFirmaAm")) > 0, c.Gets("SigFirmaName") & ", " & c.Gets("SigFirmaAm"), "ausstehend") & vbCrLf
        s = s & "Signaturart: einfache elektronische Signatur" & vbCrLf & vbCrLf
        s = s & "Prüfwert Vertragstext (SHA-256):" & vbCrLf & c.Gets("TextHash") & vbCrLf
        If Len(c.Gets("PdfHash")) > 0 Then s = s & vbCrLf & "Abgeschlossen: " & c.Gets("AbgeschlossenAm") & vbCrLf & "Prüfwert PDF (SHA-256):" & vbCrLf & c.Gets("PdfHash") & vbCrLf & c.Gets("PdfPfad")
        modUI.Ctl(f, "abest").Value = (c.GetN("Bestaetigt") = 1)
    End If
    modUI.Loading = False
    modUI.Ctl(f, "astatus").Text = s
End Sub

Private Function NeedCid(ByVal f As Object) As Long
    NeedCid = modContract.LatestContractId(Vid(f))
    If NeedCid = 0 Then Err.Raise modUtil.ERR_BASE + 991, "UI", "Es ist noch keine Vertragsversion gespeichert (Reiter »Vertrag«)."
End Function

Private Sub SendMail(ByVal f As Object, ByVal vorlage As String, ByVal cid As Long, ByVal anhang As String)
    modScrDialog.MailPreview Vid(f), cid, vorlage, anhang
End Sub

' ================================================================ Ereignisse
Public Sub OnAction(ByVal f As Object, ByVal action As String, ByVal arg As String)
    Dim v As String, p() As String, c As Object, id As Long, hinweis As String, cid As Long, s As String, idx As Long, pfad As String
    Dim sug As Collection, alt As Long, i As Long, ids() As String, con As clsDict
    v = Vid(f)
    Select Case action
        Case "CLOSE"
            If f.State.Gets("tab") = "ABS" Then SaveAbsprache f
            modBackup.AutoSave True
            modUI.CloseForm f
        Case "TAB": ShowTab f, arg
        Case "KMODE"
            If modSecurity.Kundenmodus Then
                If modScrMain.DoLogin(modSecurity.UserName) Then modSecurity.Kundenmodus = False
            Else
                If f.State.Gets("tab") = "ABS" Then SaveAbsprache f
                modSecurity.Kundenmodus = True
            End If
            ApplyMode f
            ShowTab f, IIf(modUtil.InList(f.State.Gets("tab"), "KAL|AKT"), "LEI", f.State.Gets("tab"))

        ' ---------- Absprache
        Case "SUB": ShowSub f, arg
        Case "SAVE"
            SaveAbsprache f
            modBackup.AutoSave True
            RefreshHeader f
            modUI.Info "Absprache gespeichert."
        Case "MASKE": ApplyMaske f
        Case "STEP"
            p = Split(arg, "|")
            Set c = modUI.Ctl(f, p(0))
            c.Text = CStr(IIf(modUtil.ToNum(c.Text) + CLng(p(1)) < 0, 0, modUtil.ToNum(c.Text) + CLng(p(1))))

        ' ---------- Leistungen
        Case "KAT"
            f.State.Sets "kat", modUI.Sel(f, "kat")
            f.State.Sets "page", 0
            modUI.Loading = True
            modUI.Ctl(f, "ksuche").Text = ""
            modUI.Loading = False
            RefreshTiles f
        Case "KSUCHE"
            f.State.Sets "page", 0
            RefreshTiles f
        Case "PREV"
            f.State.Sets "page", f.State.GetN("page") - 1
            RefreshTiles f
        Case "NEXT"
            f.State.Sets "page", f.State.GetN("page") + 1
            RefreshTiles f
        Case "ADD"
            id = CLng(f.State.GetN("tile" & arg))
            If id > 0 Then
                modUI.Ctl(f, "khinweis").Caption = modCatalog.AddPosition(v, id)
                RefreshAuswahl f
            End If
        Case "PLUS", "MINUS"
            If Len(modUI.Sel(f, "pos")) > 0 Then
                id = CLng(modUI.Sel(f, "pos"))
                modCatalog.SetMenge id, modUtil.ToNum(modUI.Sel(f, "pos", 2)) + IIf(action = "PLUS", 1, -1)
                RefreshAuswahl f
            End If
        Case "REMOVE"
            If Len(modUI.Sel(f, "pos")) > 0 Then
                modCatalog.RemovePosition CLng(modUI.Sel(f, "pos"))
                RefreshAuswahl f
            End If

        ' ---------- Kalkulation
        Case "KSEL"
            idx = modUI.Ctl(f, "ksug").ListIndex
            If idx >= 0 Then modUI.Ctl(f, "kgrund").Text = modPricing.Suggestions(v).Item(idx + 1).Gets("Begruendung")
        Case "KAPPLY"
            idx = modUI.Ctl(f, "ksug").ListIndex
            If idx < 0 Then
                modUI.Info "Bitte zuerst ein Abrechnungsmodell auswählen."
            Else
                Set sug = modPricing.Suggestions(v)
                If modUI.Frage("Modell »" & sug.Item(idx + 1).Gets("Titel") & "« in den Vorgang übernehmen? Vorhandene Raummieten werden ersetzt.") Then
                    modPricing.ApplySuggestion v, sug.Item(idx + 1)
                    RefreshKal f
                    RefreshHeader f
                End If
            End If
        Case "KRABATT"
            modPolicy.RabattGenehmigen v
            RefreshKal f

        ' ---------- Vertrag
        Case "VSEL"
            ids = Split(f.State.Gets("cids"), ";")
            idx = modUI.Ctl(f, "vver").ListIndex
            If idx >= 0 And idx <= UBound(ids) Then f.State.Sets "cid", CLng(ids(idx))
            RefreshVer f, False
        Case "VSAVE"
            If modPolicy.HasBlocker(v) And modSecurity.Can("INTERN_SEHEN") Then
                modUI.Info "Hinweis: Es bestehen Verstöße gegen Unternehmensrichtlinien (siehe Reiter Kalkulation). Die Version wird gespeichert, die Freigabe ist jedoch eingeschränkt." & vbLf & vbLf & modPolicy.AsText(v)
            End If
            cid = modContract.CreateDraft(v)
            f.State.Sets "cid", cid
            modBackup.AutoSave True
            RefreshVer f, True
            RefreshHeader f
        Case "VCHECK"
            If SelCid(f) = 0 Then Err.Raise modUtil.ERR_BASE + 992, "UI", "Bitte zuerst eine gespeicherte Version auswählen (oder »Version speichern«)."
            s = modLegalCheck.Run(SelCid(f))
            RefreshVer f, True
            modUI.Info "Prüfung abgeschlossen. Gesamtergebnis: " & s & vbLf & vbLf & modLegalCheck.DISCLAIMER
        Case "VADV"
            If SelCid(f) = 0 Then Err.Raise modUtil.ERR_BASE + 992, "UI", "Bitte zuerst eine gespeicherte Version auswählen."
            i = modAdversarial.Run(SelCid(f))
            RefreshVer f, True
            modScrDialog.ShowText "Gegenprüfung (" & i & " Angriffspunkte) und Verbesserungsvorschläge", _
                "ANGRIFFSPUNKTE AUS SICHT DER GEGENSEITE" & vbLf & vbLf & modLegalCheck.Report(SelCid(f), "GEGENPRUEFUNG") & vbLf & vbLf & _
                "RECHTLICH ZULÄSSIGE VERBESSERUNGEN (ZWEITE INSTANZ)" & vbLf & vbLf & modLegalCheck.Report(SelCid(f), "VERBESSERUNG")
        Case "VSHOWADV"
            If SelCid(f) > 0 Then modUI.Ctl(f, "vdetail").Text = Replace(modUtil.Nz(modLegalCheck.Report(SelCid(f), "GEGENPRUEFUNG"), "Noch keine Gegenprüfung durchgeführt."), vbLf, vbCrLf)
        Case "VALL"
            If SelCid(f) > 0 Then modUI.Ctl(f, "vdetail").Text = Replace(modUtil.Nz(modLegalCheck.Report(SelCid(f), "VALIDIERUNG"), "Noch nicht geprüft."), vbLf, vbCrLf)
        Case "VFIND"
            If Len(modUI.Sel(f, "vfind")) > 0 Then modUI.Ctl(f, "vdetail").Text = FindingDetail(CLng(modUI.Sel(f, "vfind")))
        Case "VTOGGLE"
            modUI.Ctl(f, "vdetail").Visible = Not modUI.Ctl(f, "vdetail").Visible
        Case "VAPPROVE"
            If SelCid(f) = 0 Then Err.Raise modUtil.ERR_BASE + 992, "UI", "Bitte zuerst eine gespeicherte Version auswählen."
            If Not modLegalCheck.HasRun(SelCid(f)) Then modLegalCheck.Run SelCid(f)
            s = modLegalCheck.WorstLevel(SelCid(f))
            If modLegalCheck.Rank(s) >= 3 Or modPolicy.HasBlocker(v) Then
                hinweis = modScrDialog.Eingabe("Freigabe mit Risiko", "Prüfergebnis: " & s & IIf(modPolicy.HasBlocker(v), " / Richtlinienverstöße", "") & _
                          ". Bitte die Begründung der Freigabe dokumentieren (z. B. anwaltliche Freigabe, Entscheidung der Geschäftsführung):")
                If Len(hinweis) = 0 Then Exit Sub
            End If
            modContract.Approve SelCid(f), hinweis
            modBackup.AutoSave True
            RefreshVer f, True
            RefreshHeader f
            modUI.Info "Version freigegeben. Der Vertrag kann jetzt im Reiter »Abschluss« unterzeichnet werden."
        Case "VPDF"
            If SelCid(f) = 0 Then Err.Raise modUtil.ERR_BASE + 992, "UI", "Bitte zuerst eine gespeicherte Version auswählen."
            Set con = modContract.GetContract(SelCid(f))
            If con.GetN("Gesperrt") = 1 And Len(con.Gets("PdfPfad")) > 0 Then
                modDocument.OpenFile con.Gets("PdfPfad")
            Else
                modDocument.OpenFile modDocument.ExportPdf(SelCid(f), False)
            End If
        Case "VDIFF"
            If SelCid(f) = 0 Then
                cid = modContract.LatestContractId(v)
                If cid = 0 Then Err.Raise modUtil.ERR_BASE + 993, "UI", "Es gibt noch keine gespeicherte Version zum Vergleichen."
                modScrDialog.ShowText "Vergleich: letzte Version -> aktueller Stand", modContract.DiffAsText(modContract.ChangeImpact(v))
            Else
                ids = Split(f.State.Gets("cids"), ";")
                For i = 1 To UBound(ids)
                    If CLng(ids(i)) = SelCid(f) And i > 1 Then alt = CLng(ids(i - 1))
                Next i
                If alt = 0 Then Err.Raise modUtil.ERR_BASE + 993, "UI", "Zu dieser Version gibt es keine Vorgängerversion."
                modScrDialog.ShowText "Vergleich mit der Vorgängerversion", modContract.DiffAsText(modContract.DiffVersions(alt, SelCid(f)))
            End If

        ' ---------- Akte
        Case "JSEL"
            If Len(modUI.Sel(f, "jlist")) > 0 Then
                i = modDB.FindRow("tblJournal", "ID", CLng(modUI.Sel(f, "jlist")))
                If i > 0 Then modUI.Ctl(f, "jdetail").Text = modDB.GetS("tblJournal", i, "Typ") & " | " & modDB.GetS("tblJournal", i, "Benutzer") & " | " & modDB.GetS("tblJournal", i, "Zeit") & vbCrLf & _
                    modDB.GetS("tblJournal", i, "Betreff") & vbCrLf & vbCrLf & Replace(modDB.GetS("tblJournal", i, "Inhalt"), vbLf, vbCrLf)
            End If
        Case "JADD"
            If modScrDialog.Notiz(v, arg) Then RefreshAkt f
        Case "JSTORNO"
            If modUI.Frage("Stornierung für diesen Vorgang erfassen? Als Zugangsdatum wird das heutige Datum dokumentiert.") Then
                s = modAgreement.Stornieren(v, modScrDialog.Eingabe("Stornierung", "Grund / Erklärung des Auftraggebers (optional):"), Date)
                modDocument.ExportAkte v
                RefreshAkt f
                RefreshHeader f
                modUI.Info s
            End If
        Case "JEXPORT"
            modDocument.OpenFile modDocument.ExportAkte(v)
            RefreshAkt f
        Case "DSUCHE": RefreshAkt f
        Case "DOPEN"
            If Len(modUI.Sel(f, "dlist")) > 0 Then modDocument.OpenFile modUI.Sel(f, "dlist")
        Case "ZOK"
            If Len(modUI.Sel(f, "zlist")) > 0 Then
                modAgreement.ZahlungErhalten CLng(modUI.Sel(f, "zlist")), Date
                RefreshAkt f
            End If

        ' ---------- Abschluss
        Case "APDF"
            cid = NeedCid(f)
            Set con = modContract.GetContract(cid)
            If con.GetN("Gesperrt") = 1 Then
                modDocument.OpenFile con.Gets("PdfPfad")
            Else
                modDocument.OpenFile modDocument.ExportPdf(cid, False)
            End If
        Case "ABEST"
            cid = NeedCid(f)
            If Not modUtil.InList(modContract.GetContract(cid).Gets("Status"), "Freigegeben|Versendet") Then
                RefreshAbl f
                Err.Raise modUtil.ERR_BASE + 994, "UI", "Die Vertragsversion muss zuerst geprüft und freigegeben werden (Reiter »Vertrag«)."
            End If
            modContract.SetBestaetigt cid, modUI.Ctl(f, "abest").Value
            RefreshAbl f
        Case "ASIG"
            cid = NeedCid(f)
            modContract.AssertEditable cid
            If arg = "KUNDE" And modContract.GetContract(cid).GetN("Bestaetigt") <> 1 Then
                Err.Raise modUtil.ERR_BASE + 995, "UI", "Bitte zuerst die ausdrückliche Bestätigung des Vertragsinhalts durch den Auftraggeber einholen (Schritt 2)."
            End If
            If modScrDialog.Sign(cid, arg) Then RefreshAbl f
        Case "AFINAL"
            cid = NeedCid(f)
            If modUI.Frage("Vertrag jetzt abschließen? Die unterzeichnete Version wird als PDF gespeichert und gesperrt; spätere Änderungen sind nur über einen Nachtrag möglich.") Then
                pfad = modDocument.FinalizeSigned(cid)
                modBackup.AutoSave True
                RefreshAbl f
                RefreshHeader f
                If modUI.Frage("Vertrag abgeschlossen." & vbLf & pfad & vbLf & vbLf & "Jetzt per E-Mail an den Kunden senden?") Then SendMail f, "VERTRAG_UNTERZEICHNET", cid, pfad
                RefreshAbl f
            End If
        Case "AMAIL"
            cid = NeedCid(f)
            Set con = modContract.GetContract(cid)
            If con.GetN("Gesperrt") = 1 Then
                SendMail f, "VERTRAG_UNTERZEICHNET", cid, con.Gets("PdfPfad")
            Else
                SendMail f, "VERTRAG_ENTWURF", cid, modDocument.ExportPdf(cid, False)
            End If
            RefreshAbl f
        Case "AOPEN"
            cid = modContract.SignedContractId(v)
            If cid = 0 Then Err.Raise modUtil.ERR_BASE + 996, "UI", "Es liegt noch kein unterzeichneter Vertrag vor."
            modDocument.OpenFile modContract.GetContract(cid).Gets("PdfPfad")
        Case "AVERIFY"
            cid = modContract.SignedContractId(v)
            If cid = 0 Then Err.Raise modUtil.ERR_BASE + 996, "UI", "Es liegt noch kein unterzeichneter Vertrag vor."
            modUI.Info modContract.VerifyIntegrity(cid) & vbLf & vbLf & "Hinweis: Der Referenzwert liegt in dieser Arbeitsmappe und in der Begleitdatei *.sha256.txt. Für einen belastbaren Nachweis sollte er zusätzlich extern aufbewahrt werden (z. B. in der an den Kunden gesendeten E-Mail)."
        Case "AANZ": SendMail f, "ANZAHLUNG_ANFORDERUNG", NeedCid(f), ""
        Case "AERINN": SendMail f, "ERINNERUNG_UNTERSCHRIFT", NeedCid(f), ""
    End Select
End Sub
