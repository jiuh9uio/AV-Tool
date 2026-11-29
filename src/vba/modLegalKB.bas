Option Explicit
' Legal Knowledge Base: lokal gespeicherte, erweiterbare Rechtsdatenbank (tblRecht, tblRechtsprechung).
' Die Erstbefuellung ist NICHT verifiziert. Eine Rechtsgrundlage gilt erst als verifiziert, wenn ein
' Benutzer sie gegen die amtliche Quelle geprueft und dies hier dokumentiert hat. Das System nimmt
' selbst keine Verifizierung vor und behauptet keine.

Public Const ST_UNVERIFIZIERT As String = "NICHT_VERIFIZIERT"
Public Const ST_GEPRUEFT As String = "MANUELL_GEPRUEFT"

Public Function Exists(ByVal id As String) As Boolean
    Exists = (modDB.FindRow("tblRecht", "ID", id) > 0)
End Function

' Status einer Rechtsgrundlage: OK | UNVERIFIZIERT | VERALTET | FEHLT
Public Function Status(ByVal id As String) As String
    Dim r As Long, dt As Variant
    r = modDB.FindRow("tblRecht", "ID", id)
    If r = 0 Then
        Status = "FEHLT"
    ElseIf modDB.GetS("tblRecht", r, "Verifiziert") <> ST_GEPRUEFT Then
        Status = "UNVERIFIZIERT"
    Else
        dt = modUtil.ToDate(modDB.GetV("tblRecht", r, "LetztePruefung"))
        If IsEmpty(dt) Then
            Status = "UNVERIFIZIERT"
        ElseIf CLng(Date - CDate(dt)) > CLng(modDB.CfgN("POL_RECHT_PRUEFINTERVALL_TAGE")) Then
            Status = "VERALTET"
        Else
            Status = "OK"
        End If
    End If
End Function

' Schlechtester Status einer mit ; getrennten Liste von Rechtsgrundlagen.
Public Function StatusOfList(ByVal ids As String) As String
    Dim p As Variant, s As String, worst As String
    worst = "OK"
    If Len(Trim$(ids)) = 0 Then
        StatusOfList = "KEINE"
        Exit Function
    End If
    For Each p In Split(ids, ";")
        If Len(Trim$(CStr(p))) > 0 Then
            s = Status(Trim$(CStr(p)))
            If s = "FEHLT" Then
                worst = "FEHLT"
            ElseIf s = "UNVERIFIZIERT" And worst <> "FEHLT" Then
                worst = "UNVERIFIZIERT"
            ElseIf s = "VERALTET" And worst = "OK" Then
                worst = "VERALTET"
            End If
        End If
    Next p
    StatusOfList = worst
End Function

Public Function Zitat(ByVal id As String) As String
    Dim r As Long
    r = modDB.FindRow("tblRecht", "ID", id)
    If r = 0 Then
        Zitat = id & " (nicht in Rechtsdatenbank)"
    Else
        Zitat = Trim$(modDB.GetS("tblRecht", r, "Paragraf") & " " & modDB.GetS("tblRecht", r, "Absatz")) & " " & modDB.GetS("tblRecht", r, "Gesetz")
    End If
End Function

Public Function ZitatListe(ByVal ids As String) As String
    Dim p As Variant, s As String
    For Each p In Split(ids, ";")
        If Len(Trim$(CStr(p))) > 0 Then s = s & IIf(Len(s) > 0, "; ", "") & Zitat(Trim$(CStr(p)))
    Next p
    ZitatListe = s
End Function

Public Function CountOutdated() As Long
    Dim r As Long, n As Long
    n = modDB.LastRow("tblRecht")
    For r = 2 To n
        If Len(modDB.GetS("tblRecht", r, "ID")) > 0 Then
            If Status(modDB.GetS("tblRecht", r, "ID")) <> "OK" Then CountOutdated = CountOutdated + 1
        End If
    Next r
End Function

' Dokumentiert die manuelle Pruefung einer Rechtsgrundlage gegen die amtliche Quelle.
Public Sub MarkVerified(ByVal id As String, ByVal stand As String)
    Dim r As Long
    modSecurity.Require "RECHT_PFLEGEN"
    r = modDB.FindRow("tblRecht", "ID", id)
    If r = 0 Then Err.Raise modUtil.ERR_BASE + 600, "modLegalKB", "Rechtsgrundlage nicht gefunden: " & id
    If Len(Trim$(stand)) = 0 Then Err.Raise modUtil.ERR_BASE + 601, "modLegalKB", "Bitte den geprüften Gültigkeitsstand angeben (z. B. Datum der letzten Gesetzesänderung laut amtlicher Quelle)."
    modDB.SetV "tblRecht", r, "Verifiziert", ST_GEPRUEFT
    modDB.SetV "tblRecht", r, "LetztePruefung", Date
    modDB.SetV "tblRecht", r, "Stand", stand
    modDB.SetV "tblRecht", r, "GeprueftVon", modSecurity.UserName
    modAudit.LogEvent "RECHT_VERIFIZIERT", "Recht", id, "Stand: " & stand
End Sub

' Manueller Import aktualisierter Rechtsinformationen aus einer CSV-Datei (Semikolon-getrennt, UTF-8 oder ANSI,
' Kopfzeile mit Feldnamen wie in tblRecht). Importierte Eintraege sind stets NICHT_VERIFIZIERT.
' Rueckgabe: Anzahl importierter/aktualisierter Eintraege.
Public Function ImportCsv(ByVal pfad As String) As Long
    Dim f As Integer, zeile As String, kopf() As String, p() As String, i As Long, d As clsDict, r As Long, erste As Boolean
    modSecurity.Require "RECHT_PFLEGEN"
    If Len(Dir$(pfad)) = 0 Then Err.Raise modUtil.ERR_BASE + 602, "modLegalKB", "Datei nicht gefunden: " & pfad
    f = FreeFile
    Open pfad For Input As #f
    erste = True
    Do While Not EOF(f)
        Line Input #f, zeile
        If Len(Trim$(zeile)) > 0 Then
            If erste Then
                If Left$(zeile, 3) = Chr$(239) & Chr$(187) & Chr$(191) Then zeile = Mid$(zeile, 4)
                kopf = Split(zeile, ";")
                erste = False
            Else
                p = Split(zeile, ";")
                Set d = New clsDict
                For i = LBound(kopf) To UBound(kopf)
                    If i <= UBound(p) Then
                        If modUtil.InList(Trim$(kopf(i)), "ID|Gesetz|Paragraf|Absatz|Rechtsgebiet|Kurzinhalt|Anwendungsbereich|Quelle|Rechtsprechung") Then
                            d.Sets Trim$(kopf(i)), Trim$(p(i))
                        End If
                    End If
                Next i
                If Len(d.Gets("ID")) > 0 And Len(d.Gets("Quelle")) > 0 Then
                    d.Sets "Verifiziert", ST_UNVERIFIZIERT
                    d.Sets "Stand", ""
                    d.Sets "GeprueftVon", ""
                    r = modDB.FindRow("tblRecht", "ID", d.Gets("ID"))
                    If r > 0 Then
                        modDB.WriteRow "tblRecht", r, d
                        modDB.SetV "tblRecht", r, "LetztePruefung", ""
                    Else
                        modDB.Insert "tblRecht", d
                    End If
                    ImportCsv = ImportCsv + 1
                End If
            End If
        End If
    Loop
    Close #f
    modAudit.LogEvent "RECHT_IMPORT", "Recht", pfad, ImportCsv & " Einträge (nicht verifiziert)"
End Function
