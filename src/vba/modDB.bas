Option Explicit
' Datenzugriffsschicht: jede Tabelle ist ein Blatt, Zeile 1 enthaelt die Feldnamen,
' Spalte 1 den Primaerschluessel. Alle Module greifen ausschliesslich hierueber zu.

Private mCols As Collection
Public Const DB_PW As String = "avtool"   ' Blattschutz gegen versehentliche Aenderung (kein Sicherheitsmerkmal)

Public Function Sh(ByVal tbl As String) As Object
    Set Sh = ThisWorkbook.Worksheets(tbl)
End Function

Public Function ColIdx(ByVal tbl As String, ByVal feld As String) As Long
    Dim k As String, ws As Object, c As Long
    If mCols Is Nothing Then Set mCols = New Collection
    k = UCase$(tbl & "|" & feld)
    On Error Resume Next
    ColIdx = mCols.Item(k)
    On Error GoTo 0
    If ColIdx > 0 Then Exit Function
    Set ws = Sh(tbl)
    c = 1
    Do While Len(CStr(ws.Cells(1, c).Value)) > 0
        If StrComp(CStr(ws.Cells(1, c).Value), feld, vbTextCompare) = 0 Then
            ColIdx = c
            mCols.Add c, k
            Exit Function
        End If
        c = c + 1
    Loop
    Err.Raise modUtil.ERR_BASE + 100, "modDB", "Unbekanntes Feld '" & feld & "' in Tabelle '" & tbl & "'"
End Function

Public Function ColCount(ByVal tbl As String) As Long
    Dim ws As Object, c As Long
    Set ws = Sh(tbl)
    c = 1
    Do While Len(CStr(ws.Cells(1, c).Value)) > 0
        c = c + 1
    Loop
    ColCount = c - 1
End Function

Public Function FieldName(ByVal tbl As String, ByVal c As Long) As String
    FieldName = CStr(Sh(tbl).Cells(1, c).Value)
End Function

Public Function LastRow(ByVal tbl As String) As Long
    Dim ws As Object
    Dim n As Long
    Set ws = Sh(tbl)
    ' UsedRange statt End(xlUp): funktioniert auch auf ausgeblendeten Blaettern zuverlaessig
    n = ws.UsedRange.Row + ws.UsedRange.Rows.Count - 1
    Do While n > 1
        If Len(CStr(ws.Cells(n, 1).Value)) > 0 Then Exit Do
        n = n - 1
    Loop
    If n < 1 Then n = 1
    LastRow = n
End Function

Public Function NextId(ByVal tbl As String) As Long
    Dim ws As Object, r As Long, m As Double, n As Long
    Set ws = Sh(tbl)
    n = LastRow(tbl)
    For r = 2 To n
        If modUtil.ToNum(ws.Cells(r, 1).Value) > m Then m = modUtil.ToNum(ws.Cells(r, 1).Value)
    Next r
    NextId = CLng(m) + 1
End Function

Public Function GetV(ByVal tbl As String, ByVal r As Long, ByVal feld As String) As Variant
    GetV = Sh(tbl).Cells(r, ColIdx(tbl, feld)).Value
End Function

Public Function GetS(ByVal tbl As String, ByVal r As Long, ByVal feld As String) As String
    GetS = modUtil.Nz(Sh(tbl).Cells(r, ColIdx(tbl, feld)).Value)
End Function

Public Function GetN(ByVal tbl As String, ByVal r As Long, ByVal feld As String) As Double
    GetN = modUtil.ToNum(Sh(tbl).Cells(r, ColIdx(tbl, feld)).Value)
End Function

Public Sub SetV(ByVal tbl As String, ByVal r As Long, ByVal feld As String, ByVal v As Variant)
    Sh(tbl).Cells(r, ColIdx(tbl, feld)).Value = v
End Sub

' Erste Zeile, in der feld = wert (Textvergleich); 0, wenn nicht vorhanden.
Public Function FindRow(ByVal tbl As String, ByVal feld As String, ByVal wert As Variant) As Long
    Dim ws As Object, r As Long, c As Long, n As Long, w As String
    Set ws = Sh(tbl)
    c = ColIdx(tbl, feld)
    n = LastRow(tbl)
    w = CStr(wert)
    For r = 2 To n
        If StrComp(CStr(ws.Cells(r, c).Value), w, vbTextCompare) = 0 Then
            FindRow = r
            Exit Function
        End If
    Next r
End Function

' Alle Zeilennummern mit feld = wert.
Public Function RowsWhere(ByVal tbl As String, ByVal feld As String, ByVal wert As Variant) As Collection
    Dim ws As Object, r As Long, c As Long, n As Long, w As String, res As Collection
    Set res = New Collection
    Set ws = Sh(tbl)
    c = ColIdx(tbl, feld)
    n = LastRow(tbl)
    w = CStr(wert)
    For r = 2 To n
        If StrComp(CStr(ws.Cells(r, c).Value), w, vbTextCompare) = 0 Then res.Add r
    Next r
    Set RowsWhere = res
End Function

Public Function Lookup(ByVal tbl As String, ByVal keyFeld As String, ByVal keyWert As Variant, ByVal feld As String) As Variant
    Dim r As Long
    r = FindRow(tbl, keyFeld, keyWert)
    If r > 0 Then
        Lookup = GetV(tbl, r, feld)
    Else
        Lookup = ""
    End If
End Function

Public Function ReadRow(ByVal tbl As String, ByVal r As Long) As clsDict
    Dim d As clsDict, c As Long, n As Long, ws As Object
    Set d = New clsDict
    Set ws = Sh(tbl)
    n = ColCount(tbl)
    For c = 1 To n
        d.Sets CStr(ws.Cells(1, c).Value), ws.Cells(r, c).Value
    Next c
    Set ReadRow = d
End Function

Public Sub WriteRow(ByVal tbl As String, ByVal r As Long, ByVal d As clsDict)
    Dim k As Variant
    For Each k In d.Keys
        Sh(tbl).Cells(r, ColIdx(tbl, CStr(k))).Value = d.Item(CStr(k))
    Next k
End Sub

' Fuegt einen Datensatz an. Fehlt der Primaerschluessel, wird eine laufende Nummer vergeben.
Public Function Insert(ByVal tbl As String, ByVal d As clsDict) As Long
    Dim r As Long, pk As String
    pk = FieldName(tbl, 1)
    If Len(d.Gets(pk)) = 0 Then d.Sets pk, NextId(tbl)
    r = LastRow(tbl) + 1
    If r = 2 And Len(CStr(Sh(tbl).Cells(2, 1).Value)) > 0 Then r = 3
    WriteRow tbl, r, d
    Insert = r
End Function

Public Sub DeleteRow(ByVal tbl As String, ByVal r As Long)
    If r >= 2 Then Sh(tbl).Rows(r).Delete
End Sub

' ---------------------------------------------------------------- Konfiguration
Public Function Cfg(ByVal schluessel As String) As String
    Dim r As Long
    r = FindRow("tblConfig", "Schluessel", schluessel)
    If r > 0 Then Cfg = GetS("tblConfig", r, "Wert")
End Function

Public Function CfgN(ByVal schluessel As String) As Double
    CfgN = modUtil.ToNum(Cfg(schluessel))
End Function

Public Sub SetCfg(ByVal schluessel As String, ByVal wert As String)
    Dim r As Long, d As clsDict
    r = FindRow("tblConfig", "Schluessel", schluessel)
    If r > 0 Then
        SetV "tblConfig", r, "Wert", wert
    Else
        Set d = New clsDict
        d.Sets "Schluessel", schluessel
        d.Sets "Wert", wert
        d.Sets "Gruppe", "System"
        Insert "tblConfig", d
    End If
End Sub

' ---------------------------------------------------------------- Schutz
' Blattschutz mit UserInterfaceOnly: Benutzer koennen Tabellen nicht versehentlich aendern,
' VBA darf schreiben. Muss bei jedem Oeffnen neu gesetzt werden (Excel speichert die Option nicht).
Public Sub ProtectAll()
    Dim ws As Object
    On Error Resume Next
    For Each ws In ThisWorkbook.Worksheets
        If Left$(ws.Name, 3) = "tbl" Then
            ws.Protect Password:=DB_PW, UserInterfaceOnly:=True
            ws.Visible = xlSheetVeryHidden
        End If
    Next ws
    On Error GoTo 0
End Sub

Public Sub ShowTables(ByVal sichtbar As Boolean)
    Dim ws As Object
    For Each ws In ThisWorkbook.Worksheets
        If Left$(ws.Name, 3) = "tbl" Then
            If sichtbar Then
                ws.Visible = xlSheetVisible
            Else
                ws.Visible = xlSheetVeryHidden
            End If
        End If
    Next ws
End Sub
