Option Explicit
' Unterschriftsfunktion: speichert auf dem Touchscreen erfasste Unterschriften (Strichfolgen als
' Koordinaten) versionsgebunden und bettet sie als Vektorgrafik in das Vertragsdokument ein.
' Rechtliche Einordnung: einfache elektronische Signatur (Art. 3 Nr. 10 eIDAS-VO) - KEINE
' fortgeschrittene oder qualifizierte elektronische Signatur; ersetzt nicht die Schriftform.

' strokes: Collection von Zeichenketten "x,y;x,y;..." (Punkte in Punkt-Einheiten relativ zum Unterschriftsfeld)
Public Sub SaveSignature(ByVal cid As Long, ByVal rolle As String, ByVal name As String, ByVal strokes As Collection, _
                         ByVal breite As Double, ByVal hoehe As Double)
    Dim r As Long, d As clsDict, s As Variant, sigId As Long, nr As Long, zeit As String, x As clsDict, rr As Variant, del As Collection, i As Long
    modContract.AssertEditable cid
    r = modContract.ContractRow(cid)
    If Not modUtil.InList(modDB.GetS("tblVertraege", r, "Status"), "Freigegeben|Versendet") Then
        Err.Raise modUtil.ERR_BASE + 700, "modSignature", "Nur freigegebene Vertragsversionen können unterzeichnet werden."
    End If
    If Len(Trim$(name)) = 0 Then Err.Raise modUtil.ERR_BASE + 701, "modSignature", "Bitte den Namen des Unterzeichnenden angeben."
    If strokes.Count = 0 Then Err.Raise modUtil.ERR_BASE + 702, "modSignature", "Die Unterschrift ist leer."
    rolle = UCase$(rolle)
    If rolle <> "KUNDE" And rolle <> "FIRMA" Then Err.Raise modUtil.ERR_BASE + 703, "modSignature", "Unbekannte Rolle"
    ' vorhandene Unterschrift derselben Rolle ersetzen (Wiederholen)
    Set del = New Collection
    For Each rr In modDB.RowsWhere("tblSignaturen", "VertragID", cid)
        If modDB.GetS("tblSignaturen", CLng(rr), "Rolle") = rolle Then del.Add CLng(modDB.GetN("tblSignaturen", CLng(rr), "ID"))
    Next rr
    For i = 1 To del.Count
        DeleteSignature CLng(del.Item(i))
    Next i
    zeit = modUtil.IsoStamp(Now)
    Set d = New clsDict
    sigId = modDB.NextId("tblSignaturen")
    d.Sets "ID", sigId
    d.Sets "VertragID", cid
    d.Sets "Rolle", rolle
    d.Sets "Name", name
    d.Sets "Zeit", zeit
    d.Sets "Breite", breite
    d.Sets "Hoehe", hoehe
    d.Sets "Benutzer", modSecurity.UserName
    modDB.Insert "tblSignaturen", d
    For Each s In strokes
        nr = nr + 1
        Set x = New clsDict
        x.Sets "ID", modDB.NextId("tblSigStriche")
        x.Sets "SignaturID", sigId
        x.Sets "Nr", nr
        x.Sets "Punkte", CStr(s)
        modDB.Insert "tblSigStriche", x
    Next s
    If rolle = "KUNDE" Then
        modDB.SetV "tblVertraege", r, "SigKundeName", name
        modDB.SetV "tblVertraege", r, "SigKundeAm", zeit
    Else
        modDB.SetV "tblVertraege", r, "SigFirmaName", name
        modDB.SetV "tblVertraege", r, "SigFirmaAm", zeit
    End If
    modAudit.LogEvent "UNTERSCHRIFT_ERFASST", "Vertrag", CStr(cid), rolle & ": " & name & " (" & nr & " Striche), Version " & modDB.GetS("tblVertraege", r, "Version")
End Sub

Private Sub DeleteSignature(ByVal sigId As Long)
    Dim r As Long
    For r = modDB.LastRow("tblSigStriche") To 2 Step -1
        If CLng(modDB.GetN("tblSigStriche", r, "SignaturID")) = sigId Then modDB.DeleteRow "tblSigStriche", r
    Next r
    r = modDB.FindRow("tblSignaturen", "ID", sigId)
    If r > 0 Then modDB.DeleteRow "tblSignaturen", r
End Sub

Public Function SignatureId(ByVal cid As Long, ByVal rolle As String) As Long
    Dim rr As Variant
    For Each rr In modDB.RowsWhere("tblSignaturen", "VertragID", cid)
        If modDB.GetS("tblSignaturen", CLng(rr), "Rolle") = UCase$(rolle) Then SignatureId = CLng(modDB.GetN("tblSignaturen", CLng(rr), "ID"))
    Next rr
End Function

' Zeichnet die gespeicherte Unterschrift als Freihandformen in das Blatt (Excel-Shapes, vektorbasiert).
Public Sub DrawOnSheet(ByVal ws As Object, ByVal cid As Long, ByVal rolle As String, ByVal zielLeft As Double, ByVal zielTop As Double, _
                       ByVal zielBreite As Double, ByVal zielHoehe As Double)
    Dim sigId As Long, sr As Long, rr As Variant, pts() As String, q() As String, i As Long, f As Double, fb As Object, shp As Object
    Dim w As Double, h As Double, x As Double, y As Double
    sigId = SignatureId(cid, rolle)
    If sigId = 0 Then Exit Sub
    sr = modDB.FindRow("tblSignaturen", "ID", sigId)
    w = modDB.GetN("tblSignaturen", sr, "Breite"): h = modDB.GetN("tblSignaturen", sr, "Hoehe")
    If w <= 0 Or h <= 0 Then Exit Sub
    f = zielBreite / w
    If zielHoehe / h < f Then f = zielHoehe / h
    For Each rr In modDB.RowsWhere("tblSigStriche", "SignaturID", sigId)
        pts = Split(modDB.GetS("tblSigStriche", CLng(rr), "Punkte"), ";")
        If UBound(pts) >= 0 Then
            q = Split(pts(0), ",")
            x = zielLeft + modUtil.ToNum(Replace(q(0), ".", ",")) * f
            y = zielTop + modUtil.ToNum(Replace(q(1), ".", ",")) * f
            Set fb = ws.Shapes.BuildFreeform(0, x, y)      ' msoEditingAuto
            If UBound(pts) = 0 Then
                fb.AddNodes 0, 0, x + 0.8, y + 0.8         ' Punkt
            Else
                For i = 1 To UBound(pts)
                    q = Split(pts(i), ",")
                    If UBound(q) = 1 Then
                        fb.AddNodes 0, 0, zielLeft + modUtil.ToNum(Replace(q(0), ".", ",")) * f, zielTop + modUtil.ToNum(Replace(q(1), ".", ",")) * f
                    End If
                Next i
            End If
            Set shp = fb.ConvertToShape
            shp.Fill.Visible = 0
            shp.Line.Weight = 1.25
            shp.Line.ForeColor.RGB = RGB(20, 20, 90)
            shp.Name = "Sig_" & rolle & "_" & CLng(rr)
        End If
    Next rr
End Sub
