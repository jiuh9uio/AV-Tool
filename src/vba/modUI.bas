Option Explicit
' UI-Baukasten: erzeugt alle Oberflaechen zur Laufzeit auf dem generischen Formular frmHost
' (grosse, touch-geeignete Steuerelemente; Layout im Raster 960 x 540, skaliert auf die Bildschirmgroesse).
' Die Formulare enthalten keine Geschaeftslogik - sie rufen ausschliesslich die Engines auf.

Public Const APP_TITLE As String = "Smart Contract & Agreement Management"
Public Loading As Boolean
Private mSx As Double
Private mSy As Double
Private mCounter As Long

Public Function ColNav() As Long
    ColNav = RGB(31, 58, 95)
End Function
Public Function ColBg() As Long
    ColBg = RGB(245, 246, 248)
End Function
Public Function ColAccent() As Long
    ColAccent = RGB(0, 120, 110)
End Function
Public Function ColWarn() As Long
    ColWarn = RGB(176, 58, 46)
End Function
Public Function ColStufe(ByVal stufe As String) As Long
    Select Case stufe
        Case "ROT": ColStufe = RGB(192, 57, 43)
        Case "ORANGE": ColStufe = RGB(211, 120, 20)
        Case "GELB": ColStufe = RGB(170, 140, 0)
        Case "GRAU": ColStufe = RGB(120, 120, 120)
        Case Else: ColStufe = RGB(39, 140, 80)
    End Select
End Function

Private Sub InitScale()
    On Error Resume Next
    If Application.WindowState <> -4137 Then Application.WindowState = -4137     ' xlMaximized
    On Error GoTo 0
    ' Nutzflaeche = Fenster abzueglich Titelleiste und Rahmen des Formulars
    mSx = (Application.Width - 14) / 960
    mSy = (Application.Height - 34) / 540
    If mSx < 0.7 Then mSx = 0.7
    If mSy < 0.7 Then mSy = 0.7
End Sub

Private Function Fs(ByVal size As Double) As Double
    Dim s As Double
    s = IIf(mSx < mSy, mSx, mSy)
    If s > 1.5 Then s = 1.5
    Fs = Int(size * s * 2 + 0.5) / 2
End Function

' Neues Formular. vollbild = True: gesamte Excel-Flaeche; sonst zentrierter Dialog (w x h im Raster).
Public Function NewForm(ByVal screen As String, ByVal titel As String, Optional ByVal vollbild As Boolean = True, _
                        Optional ByVal w As Double = 960, Optional ByVal h As Double = 540) As Object
    Dim f As Object
    InitScale
    Set f = VBA.UserForms.Add("frmHost")
    f.ScreenName = screen
    f.Caption = APP_TITLE & " - " & titel
    f.BackColor = ColBg()
    f.StartUpPosition = 0
    If vollbild Then
        f.Left = Application.Left
        f.Top = Application.Top
        f.Width = Application.Width
        f.Height = Application.Height
    Else
        f.Width = w * mSx + 14
        f.Height = h * mSy + 34
        f.Left = Application.Left + (Application.Width - f.Width) / 2
        f.Top = Application.Top + (Application.Height - f.Height) / 2
    End If
    Set f.State = New clsDict
    Set NewForm = f
End Function

' Zeigt das Formular modal an und raeumt danach auf. Rueckgabe: f.Result.
Public Function ShowModal(ByVal f As Object) As String
    Dim c As Variant
    f.Show 1
    ShowModal = f.Result
    For Each c In f.Keep
        Set c.Host = Nothing
    Next c
    Unload f
End Function

Public Sub CloseForm(ByVal f As Object, Optional ByVal result As String = "")
    f.Result = result
    f.Hide
End Sub

Private Function NextName(ByVal name As String) As String
    If Len(name) > 0 Then
        NextName = name
    Else
        mCounter = mCounter + 1
        NextName = "c" & mCounter
    End If
End Function

Private Sub Place(ByVal c As Object, ByVal x As Double, ByVal y As Double, ByVal w As Double, ByVal h As Double)
    c.Left = x * mSx
    c.Top = y * mSy
    c.Width = w * mSx
    c.Height = h * mSy
End Sub

Private Function Reg(ByVal f As Object, ByVal action As String, ByVal arg As String) As clsCtl
    Dim k As clsCtl
    Set k = New clsCtl
    Set k.Host = f
    k.Action = action
    k.Arg = arg
    f.Keep.Add k
    Set Reg = k
End Function

Public Function Lbl(ByVal f As Object, ByVal p As Object, ByVal text As String, ByVal x As Double, ByVal y As Double, ByVal w As Double, ByVal h As Double, _
                    Optional ByVal size As Double = 10, Optional ByVal fett As Boolean = False, Optional ByVal farbe As Long = -1, _
                    Optional ByVal name As String = "", Optional ByVal action As String = "", Optional ByVal arg As String = "") As Object
    Dim c As Object, k As clsCtl
    Set c = p.Controls.Add("Forms.Label.1", NextName(name), True)
    Place c, x, y, w, h
    c.Caption = text
    c.Font.Name = "Segoe UI"
    c.Font.Size = Fs(size)
    c.Font.Bold = fett
    c.BackStyle = 0
    c.WordWrap = True
    If farbe >= 0 Then c.ForeColor = farbe
    If Len(action) > 0 Then
        Set k = Reg(f, action, arg)
        Set k.Lbl = c
    End If
    Set Lbl = c
End Function

' stil: 0 Standard, 1 Primaer, 2 Navigation, 3 Warnung
Public Function Btn(ByVal f As Object, ByVal p As Object, ByVal text As String, ByVal action As String, ByVal x As Double, ByVal y As Double, _
                    ByVal w As Double, ByVal h As Double, Optional ByVal arg As String = "", Optional ByVal stil As Long = 0, _
                    Optional ByVal name As String = "") As Object
    Dim c As Object, k As clsCtl
    Set c = p.Controls.Add("Forms.CommandButton.1", NextName(name), True)
    Place c, x, y, w, h
    c.Caption = text
    c.Font.Name = "Segoe UI"
    c.Font.Size = Fs(10.5)
    c.WordWrap = True
    c.TakeFocusOnClick = False
    Select Case stil
        Case 1: c.BackColor = ColAccent(): c.ForeColor = RGB(255, 255, 255): c.Font.Bold = True
        Case 2: c.BackColor = ColNav(): c.ForeColor = RGB(255, 255, 255)
        Case 3: c.BackColor = ColWarn(): c.ForeColor = RGB(255, 255, 255)
        Case Else: c.BackColor = RGB(255, 255, 255)
    End Select
    Set k = Reg(f, action, arg)
    Set k.Btn = c
    Set Btn = c
End Function

Public Function Txt(ByVal f As Object, ByVal p As Object, ByVal name As String, ByVal x As Double, ByVal y As Double, ByVal w As Double, ByVal h As Double, _
                    Optional ByVal mehrzeilig As Boolean = False, Optional ByVal action As String = "", Optional ByVal gesperrt As Boolean = False) As Object
    Dim c As Object, k As clsCtl
    Set c = p.Controls.Add("Forms.TextBox.1", NextName(name), True)
    Place c, x, y, w, h
    c.Font.Name = "Segoe UI"
    c.Font.Size = Fs(11)
    c.SelectionMargin = False
    If mehrzeilig Then
        c.MultiLine = True
        c.WordWrap = True
        c.ScrollBars = 2
        c.EnterKeyBehavior = True
        c.Font.Size = Fs(10)
    End If
    If gesperrt Then
        c.Locked = True
        c.BackColor = RGB(252, 252, 252)
    End If
    If Len(action) > 0 Then
        Set k = Reg(f, action, name)
        Set k.Txt = c
    End If
    Set Txt = c
End Function

' items: mit ; getrennte Eintraege
Public Function Cbo(ByVal f As Object, ByVal p As Object, ByVal name As String, ByVal items As String, ByVal x As Double, ByVal y As Double, _
                    ByVal w As Double, ByVal h As Double, Optional ByVal action As String = "", Optional ByVal frei As Boolean = False) As Object
    Dim c As Object, k As clsCtl, i As Variant
    Set c = p.Controls.Add("Forms.ComboBox.1", NextName(name), True)
    Place c, x, y, w, h
    c.Font.Name = "Segoe UI"
    c.Font.Size = Fs(11)
    c.Style = IIf(frei, 0, 2)
    c.ListRows = 12
    For Each i In Split(items, ";")
        c.AddItem CStr(i)
    Next i
    If Len(action) > 0 Then
        Set k = Reg(f, action, name)
        Set k.Cbo = c
    End If
    Set Cbo = c
End Function

Public Function Lst(ByVal f As Object, ByVal p As Object, ByVal name As String, ByVal x As Double, ByVal y As Double, ByVal w As Double, ByVal h As Double, _
                    Optional ByVal spalten As Long = 1, Optional ByVal breiten As String = "", Optional ByVal action As String = "") As Object
    Dim c As Object, k As clsCtl, b As Variant, s As String
    Set c = p.Controls.Add("Forms.ListBox.1", NextName(name), True)
    Place c, x, y, w, h
    c.Font.Name = "Segoe UI"
    c.Font.Size = Fs(10.5)
    c.ColumnCount = spalten
    c.IntegralHeight = False
    If Len(breiten) > 0 Then
        For Each b In Split(breiten, ";")
            s = s & IIf(Len(s) > 0, ";", "") & CStr(Int(Val(CStr(b)) * mSx)) & " pt"
        Next b
        c.ColumnWidths = s
    End If
    If Len(action) > 0 Then
        Set k = Reg(f, action, name)
        Set k.Lst = c
    End If
    Set Lst = c
End Function

Public Function Chk(ByVal f As Object, ByVal p As Object, ByVal name As String, ByVal text As String, ByVal x As Double, ByVal y As Double, _
                    ByVal w As Double, ByVal h As Double, Optional ByVal action As String = "") As Object
    Dim c As Object, k As clsCtl
    Set c = p.Controls.Add("Forms.CheckBox.1", NextName(name), True)
    Place c, x, y, w, h
    c.Caption = text
    c.Font.Name = "Segoe UI"
    c.Font.Size = Fs(10.5)
    c.BackStyle = 0
    c.WordWrap = True
    If Len(action) > 0 Then
        Set k = Reg(f, action, name)
        Set k.Chk = c
    End If
    Set Chk = c
End Function

Public Function Frm(ByVal p As Object, ByVal name As String, ByVal x As Double, ByVal y As Double, ByVal w As Double, ByVal h As Double, _
                    Optional ByVal farbe As Long = -1, Optional ByVal rahmen As Boolean = False) As Object
    Dim c As Object
    Set c = p.Controls.Add("Forms.Frame.1", NextName(name), True)
    Place c, x, y, w, h
    c.Caption = ""
    c.SpecialEffect = 0
    c.BorderStyle = IIf(rahmen, 1, 0)
    c.BorderColor = RGB(205, 208, 214)
    If farbe >= 0 Then
        c.BackColor = farbe
    Else
        c.BackColor = ColBg()
    End If
    Set Frm = c
End Function

Public Function Img(ByVal f As Object, ByVal p As Object, ByVal name As String, ByVal x As Double, ByVal y As Double, ByVal w As Double, ByVal h As Double, _
                    Optional ByVal mitMaus As Boolean = False) As Object
    Dim c As Object, k As clsCtl
    Set c = p.Controls.Add("Forms.Image.1", NextName(name), True)
    Place c, x, y, w, h
    c.BackColor = RGB(255, 255, 255)
    c.BorderStyle = 1
    c.PictureSizeMode = 3
    If mitMaus Then
        Set k = Reg(f, "SIG", "")
        Set k.Img = c
    End If
    Set Img = c
End Function

Public Function Ctl(ByVal f As Object, ByVal name As String) As Object
    Set Ctl = f.Controls(name)
End Function

Public Function HasCtl(ByVal f As Object, ByVal name As String) As Boolean
    Dim c As Object
    On Error Resume Next
    Set c = f.Controls(name)
    HasCtl = Not (c Is Nothing)
End Function

' Ausgewaehlter Wert einer ListBox-Spalte ("" wenn nichts gewaehlt).
Public Function Sel(ByVal f As Object, ByVal name As String, Optional ByVal spalte As Long = 0) As String
    Dim c As Object
    Set c = f.Controls(name)
    If c.ListIndex >= 0 Then Sel = modUtil.Nz(c.List(c.ListIndex, spalte))
End Function

Public Sub Info(ByVal text As String)
    MsgBox text, vbInformation, APP_TITLE
End Sub

Public Function Frage(ByVal text As String) As Boolean
    Frage = (MsgBox(text, vbQuestion + vbYesNo, APP_TITLE) = vbYes)
End Function

' Zentrale Ereignisverteilung. Fehler der Engines werden dem Benutzer verstaendlich angezeigt.
Public Sub Dispatch(ByVal f As Object, ByVal action As String, ByVal arg As String)
    If f Is Nothing Then Exit Sub
    On Error GoTo Fehler
    If action = "KEYBOARD" Then
        modWinApi.ShowKeyboard
        Exit Sub
    End If
    Select Case f.ScreenName
        Case "LOGIN", "PIN": modScrMain.OnLogin f, action, arg
        Case "DASHBOARD": modScrMain.OnDashboard f, action, arg
        Case "LISTE": modScrMain.OnListe f, action, arg
        Case "NEU": modScrMain.OnNeu f, action, arg
        Case "VORGANG": modScrVorgang.OnAction f, action, arg
        Case "TABELLE": modScrStamm.OnTabelle f, action, arg
        Case "MENUE": modScrStamm.OnMenue f, action, arg
        Case "SIGN", "MAIL", "NOTIZ", "TEXT", "EINGABE": modScrDialog.OnAction f, action, arg
    End Select
    Exit Sub
Fehler:
    Loading = False
    If Err.Number < 0 Then
        MsgBox Err.Description, vbExclamation, APP_TITLE
    Else
        MsgBox "Unerwarteter Fehler " & Err.Number & ": " & Err.Description & vbLf & "(Aktion " & action & ")", vbCritical, APP_TITLE
        On Error Resume Next
        modAudit.LogEvent "FEHLER", "UI", action, Err.Description
    End If
End Sub
