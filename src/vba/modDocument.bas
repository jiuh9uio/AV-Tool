Option Explicit
' Document Engine: Ordnerstruktur, Rendern des Vertrags auf das Blatt "Dokument" (Firmenbriefpapier),
' PDF-Export (Excel ExportAsFixedFormat), Einbetten der Unterschriften, SHA-256-Pruefwert der finalen Datei.

Public Const BEREICHE As String = "Kunden|Absprachen|Angebote|Vertragsentwürfe|Unterzeichnete Verträge|Vertragsnachträge|Stornierungen|Rechtsdatenbank|Vorlagen|Versandprotokolle|Datensicherungen"
Private Const DOC As String = "Dokument"
Private Const C_LAST As Long = 5          ' Spalten A..E = Druckbereich
Private Const C_MESS As Long = 8          ' Hilfsspalte H zur Hoehenermittlung
Private Const C_MESS_A As Long = 9        ' Hilfsspalte I (Breite Spalte A)

Public Function BasePath() As String
    Dim p As String
    p = modDB.Cfg("PFAD_BASIS")
    If Len(p) = 0 Then p = ThisWorkbook.Path
    If Right$(p, 1) = Application.PathSeparator Then p = Left$(p, Len(p) - 1)
    BasePath = p & Application.PathSeparator & "Vertragsmanagement"
End Function

Private Sub MkDirSafe(ByVal p As String)
    On Error Resume Next
    If Len(Dir$(p, vbDirectory)) = 0 Then MkDir p
    On Error GoTo 0
End Sub

' Legt die Ordnerstruktur an (idempotent).
Public Sub EnsureFolders()
    Dim b As Variant
    If LCase$(Left$(BasePath(), 4)) = "http" Then
        Err.Raise modUtil.ERR_BASE + 901, "modDocument", "Die Excel-Datei liegt in einem Cloud-Ordner (" & ThisWorkbook.Path & "). " & _
            "Bitte die Datei in einen lokalen Ordner legen oder unter Einstellungen > Pfade einen lokalen Basisordner (PFAD_BASIS) eintragen."
    End If
    MkDirSafe BasePath()
    For Each b In Split(BEREICHE, "|")
        MkDirSafe BasePath() & Application.PathSeparator & CStr(b)
    Next b
End Sub

Public Function BereichsOrdner(ByVal bereich As String) As String
    EnsureFolders
    BereichsOrdner = BasePath() & Application.PathSeparator & bereich
End Function

Public Function VorgangsOrdnerName(ByVal vid As String, ByVal bereich As String) As String
    VorgangsOrdnerName = BasePath() & Application.PathSeparator & bereich & Application.PathSeparator & modUtil.SafeName(vid)
End Function

Public Function VorgangsOrdner(ByVal vid As String, ByVal bereich As String) As String
    EnsureFolders
    VorgangsOrdner = VorgangsOrdnerName(vid, bereich)
    MkDirSafe VorgangsOrdner
End Function

' Alle Dateien eines Vorgangs ueber alle Bereiche: Collection vollstaendiger Pfade.
Public Function ListFiles(ByVal vid As String, Optional ByVal suche As String = "") As Collection
    Dim res As Collection, b As Variant, p As String, f As String
    Set res = New Collection
    For Each b In Split(BEREICHE, "|")
        p = VorgangsOrdnerName(vid, CStr(b))
        If Len(Dir$(p, vbDirectory)) > 0 Then
            f = Dir$(p & Application.PathSeparator & "*.*")
            Do While Len(f) > 0
                If Len(suche) = 0 Or InStr(1, f, suche, vbTextCompare) > 0 Then res.Add p & Application.PathSeparator & f
                f = Dir$()
            Loop
        End If
    Next b
    Set ListFiles = res
End Function

Public Sub OpenFile(ByVal pfad As String)
    If Len(pfad) = 0 Then Err.Raise modUtil.ERR_BASE + 900, "modDocument", "Es ist keine Datei hinterlegt."
    If Len(Dir$(pfad)) = 0 Then Err.Raise modUtil.ERR_BASE + 900, "modDocument", "Datei nicht gefunden: " & pfad
    ThisWorkbook.FollowHyperlink pfad
End Sub

' ---------------------------------------------------------------- Rendern
Private Function MeasureHeight(ByVal ws As Object, ByVal text As String, ByVal groesse As Double, ByVal fett As Boolean, ByVal col As Long) As Double
    With ws.Cells(1, col)
        .Value = text
        .Font.Size = groesse
        .Font.Bold = fett
        .WrapText = True
        .VerticalAlignment = -4160      ' xlTop
    End With
    ws.Rows(1).AutoFit
    MeasureHeight = ws.Rows(1).RowHeight
    ws.Cells(1, col).ClearContents
    If MeasureHeight > 400 Then MeasureHeight = 400
    If MeasureHeight < groesse + 3 Then MeasureHeight = groesse + 3
End Function

Private Sub Para(ByVal ws As Object, ByRef r As Long, ByVal text As String, Optional ByVal groesse As Double = 10, _
                 Optional ByVal fett As Boolean = False, Optional ByVal ausrichtung As Long = -4131, Optional ByVal abstand As Double = 2)
    Dim h As Double
    h = MeasureHeight(ws, text, groesse, fett, C_MESS)
    With ws.Range(ws.Cells(r, 1), ws.Cells(r, C_LAST))
        .Merge
        .NumberFormat = "@"
        .Value = text
        .WrapText = True
        .Font.Size = groesse
        .Font.Bold = fett
        .HorizontalAlignment = ausrichtung
        .VerticalAlignment = -4160
    End With
    ws.Rows(r).RowHeight = h + abstand
    r = r + 1
End Sub

Private Sub PrepareSheet(ByVal ws As Object)
    Dim shp As Object, i As Long
    ws.Cells.UnMerge
    ws.Cells.Clear
    For i = ws.Shapes.Count To 1 Step -1
        ws.Shapes(i).Delete
    Next i
    ws.Cells.Font.Name = "Calibri"
    ws.Cells.Font.Size = 10
    ws.Columns(1).ColumnWidth = 44
    ws.Columns(2).ColumnWidth = 8
    ws.Columns(3).ColumnWidth = 9
    ws.Columns(4).ColumnWidth = 14
    ws.Columns(5).ColumnWidth = 14
    ws.Columns(C_MESS).ColumnWidth = 86       ' etwas schmaler als A..E zusammen -> Zeilenhoehe eher grosszuegig
    ws.Columns(C_MESS_A).ColumnWidth = 42
    ws.Rows(1).Hidden = False
    On Error Resume Next
    ws.ResetAllPageBreaks
    On Error GoTo 0
End Sub

Private Sub SetupPage(ByVal ws As Object, ByVal lastRow As Long, ByVal fuss As String, ByVal kopf As String)
    ' PageSetup benoetigt einen installierten Druckertreiber (z. B. "Microsoft Print to PDF").
    On Error Resume Next
    With ws.PageSetup
        .PrintArea = ws.Range(ws.Cells(2, 1), ws.Cells(lastRow, C_LAST)).Address
        .Orientation = 1                 ' xlPortrait
        .PaperSize = 9                   ' xlPaperA4
        .LeftMargin = Application.CentimetersToPoints(2.2)
        .RightMargin = Application.CentimetersToPoints(1.6)
        .TopMargin = Application.CentimetersToPoints(2)
        .BottomMargin = Application.CentimetersToPoints(2.3)
        .HeaderMargin = Application.CentimetersToPoints(0.9)
        .FooterMargin = Application.CentimetersToPoints(0.8)
        .Zoom = False
        .FitToPagesWide = 1
        .FitToPagesTall = False
        .RightHeader = "&8" & kopf
        .CenterFooter = "&7" & fuss
        .RightFooter = "&8Seite &P von &N"
    End With
    On Error GoTo 0
End Sub

Private Function Fusszeile() As String
    Dim s As String
    s = modDB.Cfg("FIRMA_NAME")
    If Len(modDB.Cfg("FIRMA_ANSCHRIFT")) > 0 Then s = s & " | " & modDB.Cfg("FIRMA_ANSCHRIFT")
    If Len(modDB.Cfg("FIRMA_REGISTER")) > 0 Then s = s & Chr$(10) & modDB.Cfg("FIRMA_REGISTER")
    If Len(modDB.Cfg("FIRMA_UST_ID")) > 0 Then s = s & " | " & modDB.Cfg("FIRMA_UST_ID")
    If Len(modDB.Cfg("FIRMA_BANK")) > 0 Then s = s & Chr$(10) & modDB.Cfg("FIRMA_BANK")
    Fusszeile = Replace(s, "&", "&&")
End Function

' Rendert eine Vertragsversion auf das Dokumentblatt. final = True: mit Unterschriften und Signaturprotokoll.
Public Sub RenderContract(ByVal cid As Long, ByVal final As Boolean)
    Dim ws As Object, c As clsDict, v As clsDict, r As Long, d As Variant, zeilen() As String, i As Long, vid As String
    Dim col As Collection, sigRow As Long, logo As String, txt As String, teile() As String, j As Long, basis As clsDict, n As Long
    Set c = modContract.GetContract(cid)
    vid = c.Gets("VorgangID")
    Set v = modAgreement.GetVorgang(vid)
    Set ws = ThisWorkbook.Worksheets(DOC)
    PrepareSheet ws
    r = 2
    ' ---- Briefkopf
    Para ws, r, modUtil.Nz(modDB.Cfg("FIRMA_NAME"), "[Firmenname]"), 16, True
    Para ws, r, Trim$(modDB.Cfg("FIRMA_ANSCHRIFT") & IIf(Len(modDB.Cfg("FIRMA_TELEFON")) > 0, "  |  Tel. " & modDB.Cfg("FIRMA_TELEFON"), "") & _
                 IIf(Len(modDB.Cfg("FIRMA_EMAIL")) > 0, "  |  " & modDB.Cfg("FIRMA_EMAIL"), "")), 8.5, False, -4131, 6
    ws.Range(ws.Cells(r - 1, 1), ws.Cells(r - 1, C_LAST)).Borders(9).LineStyle = 1      ' xlEdgeBottom
    logo = modDB.Cfg("FIRMA_LOGO")
    If Len(logo) > 0 Then
        If Len(Dir$(logo)) > 0 Then
            On Error Resume Next
            With ws.Shapes.AddPicture(logo, False, True, ws.Cells(2, 4).Left, ws.Cells(2, 4).Top, -1, -1)
                .LockAspectRatio = True
                .Height = 42
                .Left = ws.Cells(2, C_LAST).Left + ws.Cells(2, C_LAST).Width - .Width
            End With
            On Error GoTo 0
        End If
    End If
    r = r + 1
    If Not final Then Para ws, r, "ENTWURF - nicht unterzeichnet - Version " & c.Gets("Version"), 9, True, -4152

    ' ---- Inhalt
    If c.Gets("Art") = "Nachtrag" Then
        txt = modContract.ContractText(cid)
        zeilen = Split(txt, vbLf)
        For i = LBound(zeilen) To UBound(zeilen)
            If i = LBound(zeilen) Then
                Para ws, r, zeilen(i), 14, True, -4108, 4
            ElseIf Len(Trim$(zeilen(i))) = 0 Then
                ws.Rows(r).RowHeight = 6: r = r + 1
            Else
                Para ws, r, zeilen(i), 10, (zeilen(i) Like "#. Die Regelung*" Or zeilen(i) Like "##. Die Regelung*")
            End If
        Next i
    Else
        Para ws, r, UCase$(modUtil.Nz(v.Gets("Vertragstyp"), "Veranstaltungsvertrag")), 15, True, -4108, 2
        Para ws, r, "Vorgangsnummer " & vid & "  -  Version " & c.Gets("Version"), 9, False, -4108, 10
        Set col = modContract.StoredClauses(cid)
        For Each d In col
            If d.Gets("KlauselKey") <> "ANLAGE_1" Then
                ws.Rows(r).RowHeight = 5: r = r + 1
                Para ws, r, ChrW$(167) & " " & d.Gets("Nr") & "  " & d.Gets("Titel"), 11, True, -4131, 3
                zeilen = Split(d.Gets("Text"), vbLf)
                For i = LBound(zeilen) To UBound(zeilen)
                    If Len(Trim$(zeilen(i))) > 0 Then Para ws, r, zeilen(i), 10, False, -4131, 3
                Next i
            End If
        Next d
    End If

    ' ---- Unterschriftsblock
    ws.Rows(r).RowHeight = 14: r = r + 1
    Para ws, r, modUtil.Nz(Mid$(modDB.Cfg("FIRMA_ANSCHRIFT"), InStrRev(modDB.Cfg("FIRMA_ANSCHRIFT"), " ") + 1), "Ort") & ", den " & _
                 IIf(final, modUtil.FmtDate(Date), "____________"), 10
    sigRow = r
    ws.Rows(r).RowHeight = 62
    ws.Range(ws.Cells(r, 1), ws.Cells(r, 1)).Borders(9).LineStyle = 1
    ws.Range(ws.Cells(r, 1), ws.Cells(r, 1)).Borders(9).Weight = 2
    ws.Range(ws.Cells(r, 3), ws.Cells(r, C_LAST)).Borders(9).LineStyle = 1
    ws.Range(ws.Cells(r, 3), ws.Cells(r, C_LAST)).Borders(9).Weight = 2
    r = r + 1
    ws.Cells(r, 1).Value = "Auftraggeber: " & c.Gets("SigKundeName")
    ws.Cells(r, 3).Value = "Auftragnehmer: " & c.Gets("SigFirmaName")
    ws.Range(ws.Cells(r, 1), ws.Cells(r, C_LAST)).Font.Size = 8.5
    r = r + 1
    If final Then
        modSignature.DrawOnSheet ws, cid, "KUNDE", ws.Cells(sigRow, 1).Left + 4, ws.Cells(sigRow, 1).Top + 3, ws.Cells(sigRow, 1).Width - 30, 56
        modSignature.DrawOnSheet ws, cid, "FIRMA", ws.Cells(sigRow, 3).Left + 4, ws.Cells(sigRow, 3).Top + 3, _
                                 ws.Cells(sigRow, 3).Width + ws.Cells(sigRow, 4).Width + ws.Cells(sigRow, 5).Width - 8, 56
        ws.Rows(r).RowHeight = 8: r = r + 1
        Para ws, r, "Signaturprotokoll: Vertragsversion " & c.Gets("Version") & " (" & c.Gets("Art") & ") zu Vorgang " & vid & ". " & _
            "Der Auftraggeber hat den Vertragsinhalt vor Unterzeichnung ausdrücklich bestätigt. " & _
            "Unterzeichnet auf einem elektronischen Eingabegerät: Auftraggeber " & c.Gets("SigKundeName") & " am " & c.Gets("SigKundeAm") & _
            "; Auftragnehmer " & c.Gets("SigFirmaName") & " am " & c.Gets("SigFirmaAm") & ". " & _
            "Es handelt sich um einfache elektronische Signaturen; sie sind keine qualifizierten elektronischen Signaturen und ersetzen nicht die gesetzliche Schriftform. " & _
            "Prüfwert des Vertragstextes (SHA-256): " & c.Gets("TextHash"), 7.5
    End If

    ' ---- Anlage 1 (Leistungsverzeichnis)
    If c.Gets("Art") <> "Nachtrag" Then
        ws.HPageBreaks.Add ws.Cells(r, 1)
        Para ws, r, "Anlage 1 - Leistungsverzeichnis", 13, True, -4131, 2
        Para ws, r, "zum " & modUtil.Nz(v.Gets("Vertragstyp"), "Vertrag") & ", Vorgangsnummer " & vid & ", Version " & c.Gets("Version"), 9, False, -4131, 8
        For Each d In col
            If d.Gets("KlauselKey") = "ANLAGE_1" Then
                zeilen = Split(d.Gets("Text"), vbLf)
                For i = LBound(zeilen) To UBound(zeilen)
                    teile = Split(zeilen(i), vbTab)
                    ws.Rows(r).RowHeight = MeasureHeight(ws, teile(0), 9.5, (i = LBound(zeilen)), C_MESS_A) + 3
                    For j = 0 To UBound(teile)
                        If j < C_LAST Then
                            With ws.Cells(r, j + 1)
                                .NumberFormat = "@"
                                .Value = teile(j)
                                .Font.Size = 9.5
                                .WrapText = True
                                .VerticalAlignment = -4160
                                .Font.Bold = (i = LBound(zeilen)) Or (UBound(teile) >= 4 And Len(teile(1)) = 0 And j = 0)
                                If j >= 1 Then .HorizontalAlignment = -4152
                            End With
                        End If
                    Next j
                    ws.Range(ws.Cells(r, 1), ws.Cells(r, C_LAST)).Borders(9).LineStyle = 1
                    ws.Range(ws.Cells(r, 1), ws.Cells(r, C_LAST)).Borders(9).Weight = IIf(i = LBound(zeilen), 2, 1)
                    r = r + 1
                Next i
            End If
        Next d
    End If
    ws.Rows(1).Hidden = True
    SetupPage ws, r, Fusszeile(), "Vorgang " & vid & " - Version " & c.Gets("Version") & IIf(final, "", " - ENTWURF")
End Sub

Private Function PdfName(ByVal c As clsDict, ByVal final As Boolean) As String
    Dim bereich As String
    If final Then
        bereich = IIf(c.Gets("Art") = "Nachtrag", "Vertragsnachträge", "Unterzeichnete Verträge")
    Else
        bereich = "Vertragsentwürfe"
    End If
    PdfName = VorgangsOrdner(c.Gets("VorgangID"), bereich) & Application.PathSeparator & modUtil.SafeName(c.Gets("VorgangID")) & "_" & _
              IIf(c.Gets("Art") = "Nachtrag", "Nachtrag", "Vertrag") & "_v" & c.Gets("Version") & IIf(final, "_unterzeichnet", "_Entwurf_" & modUtil.FileStamp(Now)) & ".pdf"
End Function

' Exportiert die Version als PDF. Rueckgabe: Dateipfad.
Public Function ExportPdf(ByVal cid As Long, ByVal final As Boolean) As String
    Dim ws As Object, c As clsDict, pfad As String, vis As Long, su As Boolean
    Set c = modContract.GetContract(cid)
    pfad = PdfName(c, final)
    If final And Len(Dir$(pfad)) > 0 Then Err.Raise modUtil.ERR_BASE + 910, "modDocument", "Das unterzeichnete Dokument existiert bereits und wird nicht überschrieben: " & pfad
    su = Application.ScreenUpdating
    Application.ScreenUpdating = False
    Set ws = ThisWorkbook.Worksheets(DOC)
    On Error GoTo Fehler
    RenderContract cid, final
    vis = ws.Visible
    ws.Visible = -1                     ' xlSheetVisible (Export erfordert sichtbares Blatt)
    ws.ExportAsFixedFormat 0, pfad, 0, True, False, , , False
    ws.Visible = 0                      ' xlSheetHidden
    Application.ScreenUpdating = su
    ExportPdf = pfad
    modAudit.LogEvent "PDF_EXPORT", "Vertrag", CStr(cid), pfad
    Exit Function
Fehler:
    ws.Visible = 0
    Application.ScreenUpdating = su
    Err.Raise modUtil.ERR_BASE + 911, "modDocument", "PDF-Export fehlgeschlagen: " & Err.Description
End Function

' Finalisiert eine unterzeichnete Version: finale PDF mit eingebetteten Unterschriften, SHA-256, Sperre.
' Rueckgabe: Pfad der finalen PDF-Datei.
Public Function FinalizeSigned(ByVal cid As Long) As String
    Dim pfad As String, h As String, f As Integer, r As Long
    modContract.AssertEditable cid
    r = modContract.ContractRow(cid)
    If modDB.GetN("tblVertraege", r, "Bestaetigt") <> 1 Then Err.Raise modUtil.ERR_BASE + 521, "modDocument", "Die ausdrückliche Bestätigung des Vertragsinhalts fehlt."
    If Len(modDB.GetS("tblVertraege", r, "SigKundeAm")) = 0 Or Len(modDB.GetS("tblVertraege", r, "SigFirmaAm")) = 0 Then
        Err.Raise modUtil.ERR_BASE + 522, "modDocument", "Es fehlen Unterschriften (Auftraggeber und Unternehmensvertreter erforderlich)."
    End If
    pfad = ExportPdf(cid, True)
    h = modSHA256.HashFile(pfad)
    If Len(h) <> 64 Then Err.Raise modUtil.ERR_BASE + 912, "modDocument", "Der Prüfwert der PDF-Datei konnte nicht berechnet werden."
    modContract.MarkSigned cid, pfad, h
    ' Referenzwert zusaetzlich als Begleitdatei ablegen (Kopie extern/unveraenderlich aufbewahren)
    On Error Resume Next
    f = FreeFile
    Open pfad & ".sha256.txt" For Output As #f
    Print #f, h & "  " & Mid$(pfad, InStrRev(pfad, Application.PathSeparator) + 1)
    Print #f, "Erstellt: " & modUtil.IsoStamp(Now) & " | Vorgang " & modDB.GetS("tblVertraege", r, "VorgangID") & " | Version " & modDB.GetS("tblVertraege", r, "Version")
    Close #f
    SetAttr pfad, vbReadOnly
    On Error GoTo 0
    FinalizeSigned = pfad
End Function

' Exportiert die Vorgangsakte (Journal) als Textdatei in den Ordner Absprachen.
Public Function ExportAkte(ByVal vid As String) As String
    Dim f As Integer, pfad As String, rr As Variant, r As Long
    pfad = VorgangsOrdner(vid, "Absprachen") & Application.PathSeparator & modUtil.SafeName(vid) & "_Akte_" & modUtil.FileStamp(Now) & ".txt"
    f = FreeFile
    Open pfad For Output As #f
    Print #f, "Vorgangsakte " & vid & " - exportiert " & modUtil.IsoStamp(Now)
    For Each rr In modDB.RowsWhere("tblJournal", "VorgangID", vid)
        r = CLng(rr)
        Print #f, String$(70, "-")
        Print #f, modDB.GetS("tblJournal", r, "Zeit") & " | " & modDB.GetS("tblJournal", r, "Typ") & " | " & modDB.GetS("tblJournal", r, "Benutzer") & _
                  IIf(modDB.GetN("tblJournal", r, "Vertragsrelevant") = 1, " | VERTRAGSRELEVANT", "")
        Print #f, modDB.GetS("tblJournal", r, "Betreff")
        Print #f, Replace(modDB.GetS("tblJournal", r, "Inhalt"), vbLf, vbCrLf)
    Next rr
    Close #f
    ExportAkte = pfad
End Function
