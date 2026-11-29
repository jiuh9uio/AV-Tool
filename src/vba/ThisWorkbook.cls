Option Explicit

Private Sub Workbook_Open()
    ' Start verzoegert, damit Excel das Oeffnen vollstaendig abschliesst.
    On Error Resume Next
    Application.OnTime Now + TimeSerial(0, 0, 1), "AVTool_Start"
End Sub

Private Sub Workbook_BeforeClose(Cancel As Boolean)
    On Error Resume Next
    modDB.ShowTables False
    ThisWorkbook.Worksheets("Start").Activate
End Sub
