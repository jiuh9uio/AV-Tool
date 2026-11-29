Option Explicit
' Automatische lokale Datensicherung (Kopie der Arbeitsmappe mit Zeitstempel) sowie optionale
' Sicherung auf einen externen Datentraeger.

' Rueckgabe: Pfad der Sicherung. extern = True kopiert zusaetzlich in PFAD_BACKUP_EXTERN.
Public Function BackupNow(Optional ByVal extern As Boolean = True) As String
    Dim ziel As String, name As String, ext As String
    name = "AVTool_Sicherung_" & modUtil.FileStamp(Now) & ".xlsm"
    ziel = modDocument.BereichsOrdner("Datensicherungen") & Application.PathSeparator & name
    ThisWorkbook.SaveCopyAs ziel
    modDB.SetCfg "SYS_LETZTES_BACKUP", modUtil.IsoStamp(Now)
    BackupNow = ziel
    Prune
    ext = modDB.Cfg("PFAD_BACKUP_EXTERN")
    If extern And Len(ext) > 0 Then
        On Error GoTo ExternFehler
        If Len(Dir$(ext, vbDirectory)) = 0 Then Err.Raise modUtil.ERR_BASE + 950, "modBackup", "Externer Sicherungsordner nicht erreichbar"
        If Right$(ext, 1) <> Application.PathSeparator Then ext = ext & Application.PathSeparator
        FileCopy ziel, ext & name
        modAudit.LogEvent "BACKUP_EXTERN", "System", ext & name
    End If
    modAudit.LogEvent "BACKUP", "System", ziel
    Exit Function
ExternFehler:
    modAudit.LogEvent "BACKUP_EXTERN_FEHLER", "System", ext, Err.Description
    BackupNow = ziel & vbLf & "ACHTUNG: Externe Sicherung fehlgeschlagen (" & Err.Description & ")."
End Function

' Sicherung auf einen frei gewaehlten Datentraeger/Ordner.
Public Function BackupTo(ByVal ordner As String) As String
    If Len(Dir$(ordner, vbDirectory)) = 0 Then Err.Raise modUtil.ERR_BASE + 951, "modBackup", "Ordner nicht gefunden: " & ordner
    If Right$(ordner, 1) <> Application.PathSeparator Then ordner = ordner & Application.PathSeparator
    BackupTo = ordner & "AVTool_Sicherung_" & modUtil.FileStamp(Now) & ".xlsm"
    ThisWorkbook.SaveCopyAs BackupTo
    modAudit.LogEvent "BACKUP_EXTERN", "System", BackupTo
End Function

' Behaelt nur die juengsten n lokalen Sicherungen.
Private Sub Prune()
    Dim p As String, f As String, namen As Collection, n As Long, i As Long, j As Long, behalten As Long, arr() As String, t As String
    On Error GoTo Ende
    behalten = CLng(modDB.CfgN("POL_BACKUP_ANZAHL"))
    If behalten < 3 Then behalten = 3
    p = modDocument.BereichsOrdner("Datensicherungen") & Application.PathSeparator
    Set namen = New Collection
    f = Dir$(p & "AVTool_Sicherung_*.xlsm")
    Do While Len(f) > 0
        namen.Add f
        f = Dir$()
    Loop
    n = namen.Count
    If n <= behalten Then Exit Sub
    ReDim arr(1 To n)
    For i = 1 To n
        arr(i) = namen.Item(i)
    Next i
    For i = 1 To n - 1
        For j = i + 1 To n
            If arr(j) < arr(i) Then
                t = arr(i): arr(i) = arr(j): arr(j) = t
            End If
        Next j
    Next i
    For i = 1 To n - behalten
        Kill p & arr(i)
    Next i
Ende:
End Sub

' Taegliche automatische Sicherung beim Start.
Public Sub AutoBackupIfDue()
    Dim s As String
    s = modDB.Cfg("SYS_LETZTES_BACKUP")
    If Left$(s, 10) <> Left$(modUtil.IsoStamp(Now), 10) Then
        On Error Resume Next
        BackupNow True
        On Error GoTo 0
    End If
End Sub

' Automatische Zwischenspeicherung: sofort (sofort = True) oder hoechstens alle drei Minuten.
Public Sub AutoSave(Optional ByVal sofort As Boolean = False)
    Static letzte As Double
    On Error Resume Next
    If Not sofort Then
        If letzte > 0 And (Now - letzte) * 1440 < 3 Then Exit Sub
    End If
    If Not ThisWorkbook.ReadOnly Then ThisWorkbook.Save
    letzte = Now
    On Error GoTo 0
End Sub
