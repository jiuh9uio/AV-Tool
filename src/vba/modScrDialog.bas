Option Explicit
' Dialoge: Unterschrift auf dem Touchscreen, E-Mail-Vorschau, Journal-Eintrag, Textanzeige, Texteingabe.

Private mStrokes As Collection
Private mCur As String
Private mCnt As Long
Private mLastX As Double
Private mLastY As Double
Private mDrawing As Boolean
Private mBegun As Boolean
Private mSig As Object

' ---------------------------------------------------------------- Unterschrift
' Erfasst eine Unterschrift per Finger oder Stift. Rueckgabe True, wenn gespeichert.
Public Function Sign(ByVal cid As Long, ByVal rolle As String) As Boolean
    Dim f As Object, c As clsDict, k As clsDict, name As String, t As Object
    Set c = modContract.GetContract(cid)
    Set k = modAgreement.KundeOf(c.Gets("VorgangID"))
    If rolle = "KUNDE" Then
        name = Trim$(k.Gets("Vorname") & " " & k.Gets("Nachname"))
        If Len(k.Gets("Firma")) > 0 And Len(name) > 0 Then name = name & " (für " & k.Gets("Firma") & ")"
    Else
        name = modSecurity.UserName
    End If
    Set f = modUI.NewForm("SIGN", "Unterschrift", False, 820, 450)
    f.State.Sets "cid", cid
    f.State.Sets "rolle", rolle
    modUI.Lbl f, f, "Unterschrift " & IIf(rolle = "KUNDE", "Auftraggeber", "Unternehmensvertreter"), 20, 8, 500, 24, 15, True, modUI.ColNav()
    modUI.Lbl f, f, c.Gets("Art") & " Version " & c.Gets("Version") & " zu Vorgang " & c.Gets("VorgangID") & ". Mit der Unterschrift wird der Vertrag in der angezeigten Fassung angenommen. " & _
        "Bitte mit Finger oder Stift im weißen Feld unterschreiben.", 20, 34, 780, 30, 9
    modUI.Lbl f, f, "Name des Unterzeichnenden", 20, 68, 200, 14, 9
    Set t = modUI.Txt(f, f, "sname", 20, 84, 420, 28)
    t.Text = name
    modUI.Btn f, f, "Bildschirmtastatur", "KEYBOARD", 450, 84, 150, 28
    Set mSig = modUI.Img(f, f, "sig", 20, 120, 780, 220, True)
    modUI.Btn f, f, "Löschen und wiederholen", "SCLEAR", 20, 350, 220, 50
    modUI.Btn f, f, "Unterschrift übernehmen", "SOK", 330, 350, 250, 50, "", 1
    modUI.Btn f, f, "Abbrechen", "CLOSE", 590, 350, 210, 50
    Set mStrokes = New Collection
    mDrawing = False: mBegun = False
    Sign = (modUI.ShowModal(f) = "OK")
    modWinApi.DrawEnd
    Set mSig = Nothing
End Function

Private Function Pt(ByVal x As Double, ByVal y As Double) As String
    Pt = Replace(CStr(Int(x * 10 + 0.5) / 10), ",", ".") & "," & Replace(CStr(Int(y * 10 + 0.5) / 10), ",", ".")
End Function

' Maus-/Touch-/Stiftereignisse des Unterschriftsfelds (aus clsCtl).
Public Sub SigMouse(ByVal art As String, ByVal x As Double, ByVal y As Double)
    On Error Resume Next
    If mSig Is Nothing Then Exit Sub
    If x < 0 Then x = 0
    If y < 0 Then y = 0
    If x > mSig.Width Then x = mSig.Width
    If y > mSig.Height Then y = mSig.Height
    Select Case art
        Case "DOWN"
            If Not mBegun Then
                modWinApi.DrawBegin mSig.Parent.Caption, mSig.Left, mSig.Top
                mBegun = True
            End If
            mDrawing = True
            mCur = Pt(x, y)
            mCnt = 1
            mLastX = x: mLastY = y
            modWinApi.DrawLine x, y, x + 0.6, y + 0.6
        Case "MOVE"
            If mDrawing Then
                If Abs(x - mLastX) + Abs(y - mLastY) >= 0.7 Then
                    modWinApi.DrawLine mLastX, mLastY, x, y
                    mCur = mCur & ";" & Pt(x, y)
                    mCnt = mCnt + 1
                    mLastX = x: mLastY = y
                    If mCnt >= 1500 Then          ' Zellgrenze beachten: langen Strich teilen
                        mStrokes.Add mCur
                        mCur = Pt(x, y)
                        mCnt = 1
                    End If
                End If
            End If
        Case "UP"
            If mDrawing Then
                mStrokes.Add mCur
                mDrawing = False
            End If
    End Select
End Sub

' ---------------------------------------------------------------- E-Mail-Vorschau
Public Sub MailPreview(ByVal vid As String, ByVal cid As Long, ByVal vorlage As String, ByVal anhang As String)
    Dim f As Object, k As clsDict, t As Object
    Set k = modAgreement.KundeOf(vid)
    Set f = modUI.NewForm("MAIL", "E-Mail-Vorschau", False, 780, 500)
    f.State.Sets "vid", vid
    f.State.Sets "cid", cid
    f.State.Sets "anhang", anhang
    modUI.Lbl f, f, "E-Mail an den Kunden", 20, 8, 400, 24, 15, True, modUI.ColNav()
    modUI.Lbl f, f, "An", 20, 42, 80, 16, 9
    Set t = modUI.Txt(f, f, "man", 110, 38, 650, 28)
    t.Text = k.Gets("Email")
    modUI.Lbl f, f, "Kopie (Blindkopie) an Unternehmen", 20, 72, 90, 28, 8
    Set t = modUI.Txt(f, f, "mcc", 110, 72, 650, 28)
    t.Text = modDB.Cfg("MAIL_KOPIE_AN")
    modUI.Lbl f, f, "Betreff", 20, 110, 80, 16, 9
    Set t = modUI.Txt(f, f, "mbetreff", 110, 106, 650, 28)
    t.Text = modMail.RenderTemplate(vorlage, vid, cid, True)
    Set t = modUI.Txt(f, f, "mtext", 20, 140, 740, 230, True)
    t.Text = Replace(modMail.RenderTemplate(vorlage, vid, cid, False), vbLf, vbCrLf)
    modUI.Lbl f, f, "Anhang: " & IIf(Len(anhang) > 0, Mid$(anhang, InStrRev(anhang, Application.PathSeparator) + 1), "(keiner)") & "     Versandweg: " & modDB.Cfg("MAIL_WEG"), 20, 376, 740, 16, 9
    modUI.Btn f, f, "Jetzt senden", "MSEND", 20, 400, 200, 50, "", 1
    modUI.Btn f, f, "In Warteschlange legen", "MQUEUE", 230, 400, 200, 50
    modUI.Btn f, f, "Bildschirmtastatur", "KEYBOARD", 440, 400, 150, 50
    modUI.Btn f, f, "Abbrechen", "CLOSE", 600, 400, 160, 50
    modUI.ShowModal f
End Sub

' ---------------------------------------------------------------- Journal-Eintrag
Public Function Notiz(ByVal vid As String, ByVal typ As String) As Boolean
    Dim f As Object, c As Object
    Set f = modUI.NewForm("NOTIZ", typ & " erfassen", False, 640, 440)
    f.State.Sets "vid", vid
    f.State.Sets "typ", typ
    modUI.Lbl f, f, typ & " dokumentieren", 20, 8, 400, 24, 15, True, modUI.ColNav()
    modUI.Lbl f, f, "Betreff", 20, 40, 200, 14, 9
    modUI.Txt f, f, "nbetreff", 20, 56, 600, 28
    modUI.Lbl f, f, IIf(typ = "Aushandlung", "Verhandlungsverlauf (Wunsch des Kunden, besprochene Alternativen, Ergebnis)", "Inhalt"), 20, 90, 600, 14, 9
    modUI.Txt f, f, "ninhalt", 20, 106, 600, 190, True
    Set c = modUI.Chk(f, f, "nrel", "Vertragsrelevante Absprache", 20, 302, 300, 30)
    c.Value = modUtil.InList(typ, "Telefonat|Aushandlung|Gesprächsnotiz")
    modUI.Btn f, f, "Speichern", "NOK", 20, 340, 200, 50, "", 1
    modUI.Btn f, f, "Bildschirmtastatur", "KEYBOARD", 230, 340, 180, 50
    modUI.Btn f, f, "Abbrechen", "CLOSE", 420, 340, 200, 50
    Notiz = (modUI.ShowModal(f) = "OK")
End Function

' ---------------------------------------------------------------- Textanzeige / Eingabe
Public Sub ShowText(ByVal titel As String, ByVal text As String)
    Dim f As Object, t As Object
    Set f = modUI.NewForm("TEXT", titel)
    modUI.Lbl f, f, titel, 16, 8, 800, 24, 14, True, modUI.ColNav()
    Set t = modUI.Txt(f, f, "ttext", 16, 38, 928, 430, True, "", True)
    t.Text = Replace(Replace(text, vbCrLf, vbLf), vbLf, vbCrLf)
    t.SelStart = 0
    modUI.Btn f, f, "Schließen", "CLOSE", 774, 476, 170, 44, "", 1
    modUI.ShowModal f
End Sub

Public Function Eingabe(ByVal titel As String, ByVal frage As String) As String
    Dim f As Object
    Set f = modUI.NewForm("EINGABE", titel, False, 640, 330)
    modUI.Lbl f, f, frage, 20, 10, 600, 60, 10
    modUI.Txt f, f, "etext", 20, 74, 600, 130, True
    modUI.Btn f, f, "OK", "EOK", 20, 216, 200, 50, "", 1
    modUI.Btn f, f, "Bildschirmtastatur", "KEYBOARD", 230, 216, 180, 50
    modUI.Btn f, f, "Abbrechen", "CLOSE", 420, 216, 200, 50
    Eingabe = modUI.ShowModal(f)
End Function

Public Sub OnAction(ByVal f As Object, ByVal action As String, ByVal arg As String)
    Dim id As Long
    If action = "CLOSE" Then
        modUI.CloseForm f, ""
        Exit Sub
    End If
    Select Case f.ScreenName
        Case "SIGN"
            Select Case action
                Case "SCLEAR"
                    Set mStrokes = New Collection
                    mDrawing = False
                    f.Repaint
                Case "SOK"
                    modSignature.SaveSignature CLng(f.State.GetN("cid")), f.State.Gets("rolle"), modUI.Ctl(f, "sname").Text, mStrokes, mSig.Width, mSig.Height
                    modUI.CloseForm f, "OK"
            End Select
        Case "MAIL"
            If action = "MSEND" Or action = "MQUEUE" Then
                id = modMail.Enqueue(f.State.Gets("vid"), CLng(f.State.GetN("cid")), modUI.Ctl(f, "man").Text, modUI.Ctl(f, "mcc").Text, _
                                     modUI.Ctl(f, "mbetreff").Text, Replace(modUI.Ctl(f, "mtext").Text, vbCrLf, vbLf), f.State.Gets("anhang"))
                If action = "MSEND" Then
                    If modMail.SendOne(id) Then
                        modUI.Info "E-Mail wurde übergeben (" & modDB.Cfg("MAIL_WEG") & "). Versandzeitpunkt und Status sind in der Vorgangsakte dokumentiert."
                    Else
                        modUI.Info "Der Versand ist fehlgeschlagen. Die E-Mail verbleibt in der lokalen Warteschlange und kann später erneut gesendet werden." & vbLf & vbLf & _
                                   modDB.GetS("tblVersand", modDB.FindRow("tblVersand", "ID", id), "Fehler")
                    End If
                Else
                    modUI.Info "E-Mail in die Warteschlange gelegt."
                End If
                modUI.CloseForm f, "OK"
            End If
        Case "NOTIZ"
            If action = "NOK" Then
                If Len(Trim$(modUI.Ctl(f, "nbetreff").Text)) = 0 Then Err.Raise modUtil.ERR_BASE + 980, "UI", "Bitte einen Betreff angeben."
                modAgreement.AddJournal f.State.Gets("vid"), f.State.Gets("typ"), modUI.Ctl(f, "nbetreff").Text, _
                    Replace(modUI.Ctl(f, "ninhalt").Text, vbCrLf, vbLf), IIf(modUI.Ctl(f, "nrel").Value, 1, 0)
                modUI.CloseForm f, "OK"
            End If
        Case "EINGABE"
            If action = "EOK" Then modUI.CloseForm f, Trim$(modUI.Ctl(f, "etext").Text)
    End Select
End Sub
