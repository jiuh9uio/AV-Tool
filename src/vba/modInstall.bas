Option Explicit
' Erstinstallation: legt das generische Formular frmHost an (einmalig, benoetigt die Excel-Option
' "Zugriff auf das VBA-Projektobjektmodell vertrauen") und stellt den Einstiegspunkt bereit.
' Wird die Datei mit build/Build-AVTool.ps1 erzeugt, ist frmHost bereits enthalten.

Public Function HostCode() As String
    Dim s As String
    s = "Option Explicit" & vbCrLf
    s = s & "' Generisches Formular: alle Steuerelemente werden zur Laufzeit durch modUI erzeugt." & vbCrLf
    s = s & "Public ScreenName As String" & vbCrLf
    s = s & "Public Keep As Collection" & vbCrLf
    s = s & "Public State As Object" & vbCrLf
    s = s & "Public Result As String" & vbCrLf & vbCrLf
    s = s & "Private Sub UserForm_Initialize()" & vbCrLf
    s = s & "    Set Keep = New Collection" & vbCrLf
    s = s & "End Sub" & vbCrLf & vbCrLf
    s = s & "Private Sub UserForm_QueryClose(Cancel As Integer, CloseMode As Integer)" & vbCrLf
    s = s & "    If CloseMode = 0 Then" & vbCrLf
    s = s & "        Cancel = 1" & vbCrLf
    s = s & "        modUI.Dispatch Me, ""CLOSE"", """"" & vbCrLf
    s = s & "    End If" & vbCrLf
    s = s & "End Sub" & vbCrLf
    HostCode = s
End Function

Private Function HostExists() As Boolean
    Dim f As Object
    On Error GoTo Fehlt
    Set f = VBA.UserForms.Add("frmHost")
    Unload f
    HostExists = True
    Exit Function
Fehlt:
    HostExists = False
End Function

' Rueckgabe True, wenn die Anwendung startbereit ist.
Public Function EnsureInstalled() As Boolean
    Dim comp As Object
    If HostExists() Then
        EnsureInstalled = True
        Exit Function
    End If
    On Error GoTo KeinZugriff
    Set comp = ThisWorkbook.VBProject.VBComponents.Add(3)       ' vbext_ct_MSForm
    comp.Name = "frmHost"
    If comp.CodeModule.CountOfLines > 0 Then comp.CodeModule.DeleteLines 1, comp.CodeModule.CountOfLines
    comp.CodeModule.AddFromString HostCode()
    On Error Resume Next
    AddStartButton
    ThisWorkbook.Save
    On Error GoTo 0
    MsgBox "Die Ersteinrichtung ist abgeschlossen. Die Anwendung startet jetzt." & vbLf & vbLf & _
           "Die Option »Zugriff auf das VBA-Projektobjektmodell vertrauen« kann anschließend wieder deaktiviert werden.", vbInformation, modUI.APP_TITLE
    Application.OnTime Now + TimeSerial(0, 0, 1), "AVTool_Start"
    EnsureInstalled = False
    Exit Function
KeinZugriff:
    MsgBox "Ersteinrichtung erforderlich (einmalig):" & vbLf & vbLf & _
           "1. Datei > Optionen > Trust Center > Einstellungen für das Trust Center > Makroeinstellungen" & vbLf & _
           "2. »Zugriff auf das VBA-Projektobjektmodell vertrauen« aktivieren, OK" & vbLf & _
           "3. Makro »AVTool_Start« erneut ausführen (Alt+F8) oder die Datei neu öffnen." & vbLf & vbLf & _
           "Alternativ kann die Datei unter Windows mit build\Build-AVTool.ps1 vollständig vorgefertigt werden." & vbLf & vbLf & _
           "Technische Meldung: " & Err.Description, vbExclamation, modUI.APP_TITLE
    EnsureInstalled = False
End Function

Public Sub AddStartButton()
    Dim ws As Object, shp As Object
    Set ws = ThisWorkbook.Worksheets("Start")
    For Each shp In ws.Shapes
        If shp.Name = "btnStart" Then Exit Sub
    Next shp
    Set shp = ws.Shapes.AddShape(5, ws.Range("B18").Left, ws.Range("B18").Top, 260, 54)     ' msoShapeRoundedRectangle
    shp.Name = "btnStart"
    shp.TextFrame.Characters.Text = "Anwendung starten"
    shp.TextFrame.Characters.Font.Size = 16
    shp.TextFrame.HorizontalAlignment = -4108
    shp.TextFrame.VerticalAlignment = -4108
    shp.Fill.ForeColor.RGB = RGB(31, 58, 95)
    shp.OnAction = "AVTool_Start"
End Sub

' Einstiegspunkt (Alt+F8 > AVTool_Start oder Schaltflaeche auf dem Startblatt).
Public Sub AVTool_Start()
    On Error GoTo Fehler
    modScrMain.Start
    Exit Sub
Fehler:
    MsgBox "Die Anwendung konnte nicht gestartet werden: " & Err.Description, vbCritical, modUI.APP_TITLE
End Sub
