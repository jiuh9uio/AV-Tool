Option Explicit
' Basis fuer anwendungseigene Fehlernummern (entspricht modUtil.ERR_BASE).
Public Const ERR_BASE As Long = -2147221504
' Allgemeine Hilfsfunktionen. Formatierungen sind bewusst unabhaengig von den
' Ländereinstellungen des Systems implementiert (deterministische Vertragstexte).

Public Function ToNum(ByVal v As Variant) As Double
    Dim s As String
    On Error GoTo Fehler
    If IsNull(v) Or IsEmpty(v) Then Exit Function
    If VarType(v) = vbString Then
        s = Trim$(CStr(v))
        s = Replace(s, ChrW$(8364), "")
        s = Replace(s, "%", "")
        s = Replace(s, " ", "")
        If InStr(s, ",") > 0 Then
            s = Replace(s, ".", "")
            s = Replace(s, ",", ".")
        End If
        ToNum = Val(s)
    ElseIf VarType(v) = vbBoolean Then
        If v Then ToNum = 1
    ElseIf IsNumeric(v) Then
        ToNum = CDbl(v)
    End If
    Exit Function
Fehler:
    ToNum = 0
End Function

' Liefert ein Datum (Variant/Date) oder Empty.
Public Function ToDate(ByVal v As Variant) As Variant
    ToDate = Empty
    On Error GoTo Fehler
    If IsNull(v) Or IsEmpty(v) Then Exit Function
    If VarType(v) = vbDate Then
        ToDate = v
    ElseIf VarType(v) = vbString Then
        ToDate = ParseDate(CStr(v))
    ElseIf IsNumeric(v) Then
        If CDbl(v) > 1 Then ToDate = CDate(CDbl(v))
    End If
    Exit Function
Fehler:
    ToDate = Empty
End Function

' Akzeptiert TT.MM.JJJJ, TT.MM.JJ und JJJJ-MM-TT.
Public Function ParseDate(ByVal s As String) As Variant
    Dim p() As String, d As Long, m As Long, y As Long
    ParseDate = Empty
    On Error GoTo Fehler
    s = Trim$(s)
    If Len(s) = 0 Then Exit Function
    If InStr(s, " ") > 0 Then s = Left$(s, InStr(s, " ") - 1)
    If InStr(s, ".") > 0 Then
        p = Split(s, ".")
        If UBound(p) <> 2 Then Exit Function
        d = CLng(Val(p(0))): m = CLng(Val(p(1))): y = CLng(Val(p(2)))
    ElseIf InStr(s, "-") > 0 Then
        p = Split(s, "-")
        If UBound(p) <> 2 Then Exit Function
        y = CLng(Val(p(0))): m = CLng(Val(p(1))): d = CLng(Val(p(2)))
    Else
        Exit Function
    End If
    If y < 100 Then y = y + 2000
    If m < 1 Or m > 12 Or d < 1 Or d > 31 Or y < 1990 Or y > 2200 Then Exit Function
    ParseDate = DateSerial(y, m, d)
    If Day(ParseDate) <> d Then ParseDate = Empty
    Exit Function
Fehler:
    ParseDate = Empty
End Function

Public Function HasDate(ByVal v As Variant) As Boolean
    HasDate = Not IsEmpty(ToDate(v))
End Function

Public Function Pad2(ByVal n As Long) As String
    Pad2 = Right$("0" & CStr(n), 2)
End Function

Public Function FmtDate(ByVal v As Variant) As String
    Dim d As Variant
    d = ToDate(v)
    If IsEmpty(d) Then Exit Function
    FmtDate = Pad2(Day(d)) & "." & Pad2(Month(d)) & "." & CStr(Year(d))
End Function

Public Function IsoStamp(ByVal d As Date) As String
    IsoStamp = CStr(Year(d)) & "-" & Pad2(Month(d)) & "-" & Pad2(Day(d)) & " " & _
               Pad2(Hour(d)) & ":" & Pad2(Minute(d)) & ":" & Pad2(Second(d))
End Function

Public Function FileStamp(ByVal d As Date) As String
    FileStamp = CStr(Year(d)) & Pad2(Month(d)) & Pad2(Day(d)) & "_" & Pad2(Hour(d)) & Pad2(Minute(d)) & Pad2(Second(d))
End Function

' Deutsche Zahlendarstellung: 1.234,50
Public Function FmtNum(ByVal d As Double, Optional ByVal dec As Long = 2) As String
    Dim neg As Boolean, f As Double, ip As Double, fp As Double, s As String, r As String, i As Long
    neg = (d < 0)
    d = Abs(d)
    f = 10 ^ dec
    d = Int(d * f + 0.5 + 0.0000001) / f
    ip = Int(d)
    fp = Int((d - ip) * f + 0.5)
    If fp >= f Then
        ip = ip + 1
        fp = 0
    End If
    s = CStr(CDec0(ip))
    r = ""
    For i = Len(s) To 1 Step -1
        r = Mid$(s, i, 1) & r
        If (Len(s) - i + 1) Mod 3 = 0 And i > 1 Then r = "." & r
    Next i
    If dec > 0 Then r = r & "," & Right$(String$(dec, "0") & CStr(CLng(fp)), dec)
    If neg And (ip > 0 Or fp > 0) Then r = "-" & r
    FmtNum = r
End Function

Private Function CDec0(ByVal d As Double) As Long
    CDec0 = CLng(d)
End Function

Public Function FmtEuro(ByVal d As Double) As String
    FmtEuro = FmtNum(d, 2) & " " & ChrW$(8364)
End Function

Public Function FmtPct(ByVal d As Double) As String
    If Abs(d - Int(d)) < 0.005 Then
        FmtPct = CStr(CLng(d)) & " %"
    Else
        FmtPct = FmtNum(d, 1) & " %"
    End If
End Function

Public Function Ceil(ByVal x As Double) As Long
    Ceil = -Int(-(x - 0.0000001))
    If Ceil < 0 Then Ceil = 0
End Function

' Rundet auf das naechste Vielfache von schritt auf.
Public Function RoundUp(ByVal x As Double, ByVal schritt As Double) As Double
    If x <= 0 Then Exit Function
    RoundUp = -Int(-(x - 0.0000001) / schritt) * schritt
End Function

Public Function Round2(ByVal x As Double) As Double
    Round2 = Int(x * 100 + 0.5 + 0.0000001) / 100
End Function

' "18:30" -> Minuten seit Mitternacht; -1 wenn ungueltig
Public Function TimeMin(ByVal s As String) As Long
    Dim p() As String
    TimeMin = -1
    s = Trim$(Replace(s, ".", ":"))
    If Len(s) = 0 Then Exit Function
    If InStr(s, ":") = 0 Then s = s & ":00"
    p = Split(s, ":")
    If Not IsNumeric(p(0)) Or Not IsNumeric(p(1)) Then Exit Function
    If Val(p(0)) > 24 Or Val(p(1)) > 59 Then Exit Function
    TimeMin = CLng(Val(p(0))) * 60 + CLng(Val(p(1)))
End Function

' Dauer in Stunden; Ende nach Mitternacht wird beruecksichtigt.
Public Function DauerStd(ByVal von As String, ByVal bis As String) As Double
    Dim a As Long, b As Long
    a = TimeMin(von): b = TimeMin(bis)
    If a < 0 Or b < 0 Then Exit Function
    If b <= a Then b = b + 1440
    DauerStd = (b - a) / 60#
End Function

Public Function InList(ByVal wert As String, ByVal liste As String, Optional ByVal sep As String = "|") As Boolean
    Dim p() As String, i As Long
    If Len(liste) = 0 Then Exit Function
    p = Split(liste, sep)
    For i = LBound(p) To UBound(p)
        If StrComp(Trim$(p(i)), Trim$(wert), vbTextCompare) = 0 Then
            InList = True
            Exit Function
        End If
    Next i
End Function

' True, wenn text (ohne Gross-/Kleinschreibung) mindestens einen der mit | getrennten Begriffe enthaelt.
Public Function HasAny(ByVal text As String, ByVal begriffe As String) As Boolean
    Dim p() As String, i As Long, t As String
    t = LCase$(text)
    p = Split(begriffe, "|")
    For i = LBound(p) To UBound(p)
        If Len(p(i)) > 0 Then
            If InStr(t, LCase$(p(i))) > 0 Then
                HasAny = True
                Exit Function
            End If
        End If
    Next i
End Function

Public Function HasAll(ByVal text As String, ByVal begriffe As String) As Boolean
    Dim p() As String, i As Long, t As String
    t = LCase$(text)
    p = Split(begriffe, "|")
    HasAll = True
    For i = LBound(p) To UBound(p)
        If InStr(t, LCase$(p(i))) = 0 Then
            HasAll = False
            Exit Function
        End If
    Next i
End Function

' Groesste Zahl, die im Text unmittelbar vor einem Prozentzeichen steht (0, wenn keine).
Public Function MaxPercent(ByVal text As String) As Double
    Dim i As Long, j As Long, s As String, v As Double
    i = InStr(text, "%")
    Do While i > 0
        j = i - 1
        Do While j > 0
            If Mid$(text, j, 1) = " " Or Mid$(text, j, 1) = ChrW$(160) Then
                j = j - 1
            Else
                Exit Do
            End If
        Loop
        s = ""
        Do While j > 0
            If InStr("0123456789,", Mid$(text, j, 1)) > 0 Then
                s = Mid$(text, j, 1) & s
                j = j - 1
            Else
                Exit Do
            End If
        Loop
        If Len(s) > 0 Then
            v = ToNum(s)
            If v > MaxPercent Then MaxPercent = v
        End If
        i = InStr(i + 1, text, "%")
    Loop
End Function

Public Function WochentagDe(ByVal d As Date) As String
    WochentagDe = Split("Montag;Dienstag;Mittwoch;Donnerstag;Freitag;Samstag;Sonntag", ";")(Weekday(d, vbMonday) - 1)
End Function

Public Function SafeName(ByVal s As String) As String
    Dim i As Long, c As String, r As String
    For i = 1 To Len(s)
        c = Mid$(s, i, 1)
        If InStr("\/:*?""<>|", c) > 0 Then c = "_"
        r = r & c
    Next i
    SafeName = Trim$(r)
End Function

' UTF-8-Kodierung (BMP) fuer Hashberechnungen. Fuellt b und liefert die Anzahl der Bytes.
Public Function Utf8(ByVal s As String, ByRef b() As Byte) As Long
    Dim n As Long, i As Long, c As Long
    If Len(s) = 0 Then
        ReDim b(0 To 0)
        Utf8 = 0
        Exit Function
    End If
    ReDim b(0 To Len(s) * 3)
    For i = 1 To Len(s)
        c = AscW(Mid$(s, i, 1))
        If c < 0 Then c = c + 65536
        If c < 128 Then
            b(n) = c
            n = n + 1
        ElseIf c < 2048 Then
            b(n) = 192 Or (c \ 64)
            b(n + 1) = 128 Or (c And 63)
            n = n + 2
        Else
            b(n) = 224 Or (c \ 4096)
            b(n + 1) = 128 Or ((c \ 64) And 63)
            b(n + 2) = 128 Or (c And 63)
            n = n + 3
        End If
    Next i
    Utf8 = n
End Function

Public Function Nz(ByVal v As Variant, Optional ByVal ersatz As String = "") As String
    If IsNull(v) Or IsEmpty(v) Then
        Nz = ersatz
    ElseIf Len(CStr(v)) = 0 Then
        Nz = ersatz
    Else
        Nz = CStr(v)
    End If
End Function

Public Function NewDict() As clsDict
    Set NewDict = New clsDict
End Function
