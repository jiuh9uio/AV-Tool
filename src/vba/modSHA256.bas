Option Explicit
' SHA-256 (FIPS 180-4) in reinem VBA - keine externen Komponenten erforderlich.
' Konstanten als vorzeichenbehaftete 32-Bit-Dezimalwerte.

Private mK(0 To 63) As Long
Private mP2(0 To 30) As Long
Private mInit As Boolean
Private Const MSB As Long = -2147483647 - 1
Private Const K_CSV1 As String = "1116352408;1899447441;-1245643825;-373957723;961987163;1508970993;-1841331548;-1424204075;-670586216;310598401;607225278;1426881987;1925078388;-2132889090;-1680079193;-1046744716;-459576895;-272742522;264347078;604807628;770255983;1249150122;1555081692;1996064986;-1740746414;-1473132947;-1341970488;-1084653625;-958395405;-710438585;113926993;338241895"
Private Const K_CSV2 As String = "666307205;773529912;1294757372;1396182291;1695183700;1986661051;-2117940946;-1838011259;-1564481375;-1474664885;-1035236496;-949202525;-778901479;-694614492;-200395387;275423344;430227734;506948616;659060556;883997877;958139571;1322822218;1537002063;1747873779;1955562222;2024104815;-2067236844;-1933114872;-1866530822;-1538233109;-1090935817;-965641998"
Private Const H_CSV As String = "1779033703;-1150833019;1013904242;-1521486534;1359893119;-1694144372;528734635;1541459225"

Private Sub Init()
    Dim p() As String, i As Long
    If mInit Then Exit Sub
    p = Split(K_CSV1 & ";" & K_CSV2, ";")
    For i = 0 To 63
        mK(i) = CLng(p(i))
    Next i
    mP2(0) = 1
    For i = 1 To 30
        mP2(i) = mP2(i - 1) * 2
    Next i
    mInit = True
End Sub

Private Function Add32(ByVal a As Long, ByVal b As Long) As Long
    Dim lo As Long, hi As Long, r As Long
    lo = (a And 65535) + (b And 65535)
    hi = (((a And -65536) \ 65536) And 65535) + (((b And -65536) \ 65536) And 65535) + (lo \ 65536)
    r = ((hi And 32767) * 65536) Or (lo And 65535)
    If (hi And 32768) <> 0 Then r = r Or MSB
    Add32 = r
End Function

Private Function ShR(ByVal v As Long, ByVal n As Long) As Long
    If n = 0 Then
        ShR = v
    ElseIf v < 0 Then
        ShR = ((v And 2147483647) \ mP2(n)) Or mP2(31 - n)
    Else
        ShR = v \ mP2(n)
    End If
End Function

Private Function ShL(ByVal v As Long, ByVal n As Long) As Long
    Dim r As Long
    If n = 0 Then
        ShL = v
        Exit Function
    End If
    r = (v And (mP2(31 - n) - 1)) * mP2(n)
    If (v And mP2(31 - n)) <> 0 Then r = r Or MSB
    ShL = r
End Function

Private Function RotR(ByVal v As Long, ByVal n As Long) As Long
    RotR = ShR(v, n) Or ShL(v, 32 - n)
End Function

Private Function Hex8(ByVal v As Long) As String
    Hex8 = LCase$(Right$("0000000" & Hex$(v), 8))
End Function

' Hash eines Bytefeldes (0-basiert, n = Anzahl gueltiger Bytes).
Public Function HashBytes(ByRef data() As Byte, ByVal n As Long) As String
    Dim h(0 To 7) As Long, w(0 To 63) As Long, p() As String
    Dim total As Long, blocks As Long, bi As Long, t As Long, i As Long, off As Long
    Dim a As Long, b As Long, c As Long, d As Long, e As Long, f As Long, g As Long, hh As Long
    Dim s0 As Long, s1 As Long, t1 As Long, t2 As Long, ch As Long, mj As Long
    Dim m() As Byte, bitsHi As Long, bitsLo As Double
    Init
    p = Split(H_CSV, ";")
    For i = 0 To 7
        h(i) = CLng(p(i))
    Next i
    total = n + 9
    If total Mod 64 <> 0 Then total = total + (64 - total Mod 64)
    ReDim m(0 To total - 1)
    For i = 0 To n - 1
        m(i) = data(i)
    Next i
    m(n) = 128
    ' Laenge in Bit (bis 512 MB ausreichend)
    bitsLo = CDbl(n) * 8#
    m(total - 1) = CByte(bitsLo - Int(bitsLo / 256#) * 256#)
    bitsLo = Int(bitsLo / 256#)
    m(total - 2) = CByte(bitsLo - Int(bitsLo / 256#) * 256#)
    bitsLo = Int(bitsLo / 256#)
    m(total - 3) = CByte(bitsLo - Int(bitsLo / 256#) * 256#)
    bitsLo = Int(bitsLo / 256#)
    m(total - 4) = CByte(bitsLo - Int(bitsLo / 256#) * 256#)
    bitsLo = Int(bitsLo / 256#)
    m(total - 5) = CByte(bitsLo)
    blocks = total \ 64
    For bi = 0 To blocks - 1
        off = bi * 64
        For t = 0 To 15
            i = off + t * 4
            w(t) = ((m(i) And 127) * 16777216) Or (CLng(m(i + 1)) * 65536) Or (CLng(m(i + 2)) * 256) Or CLng(m(i + 3))
            If (m(i) And 128) <> 0 Then w(t) = w(t) Or MSB
        Next t
        For t = 16 To 63
            s0 = RotR(w(t - 15), 7) Xor RotR(w(t - 15), 18) Xor ShR(w(t - 15), 3)
            s1 = RotR(w(t - 2), 17) Xor RotR(w(t - 2), 19) Xor ShR(w(t - 2), 10)
            w(t) = Add32(Add32(Add32(w(t - 16), s0), w(t - 7)), s1)
        Next t
        a = h(0): b = h(1): c = h(2): d = h(3): e = h(4): f = h(5): g = h(6): hh = h(7)
        For t = 0 To 63
            s1 = RotR(e, 6) Xor RotR(e, 11) Xor RotR(e, 25)
            ch = (e And f) Xor ((Not e) And g)
            t1 = Add32(Add32(Add32(Add32(hh, s1), ch), mK(t)), w(t))
            s0 = RotR(a, 2) Xor RotR(a, 13) Xor RotR(a, 22)
            mj = (a And b) Xor (a And c) Xor (b And c)
            t2 = Add32(s0, mj)
            hh = g: g = f: f = e
            e = Add32(d, t1)
            d = c: c = b: b = a
            a = Add32(t1, t2)
        Next t
        h(0) = Add32(h(0), a): h(1) = Add32(h(1), b): h(2) = Add32(h(2), c): h(3) = Add32(h(3), d)
        h(4) = Add32(h(4), e): h(5) = Add32(h(5), f): h(6) = Add32(h(6), g): h(7) = Add32(h(7), hh)
    Next bi
    HashBytes = Hex8(h(0)) & Hex8(h(1)) & Hex8(h(2)) & Hex8(h(3)) & Hex8(h(4)) & Hex8(h(5)) & Hex8(h(6)) & Hex8(h(7))
End Function

' Hash einer Zeichenkette (UTF-8).
Public Function HashText(ByVal s As String) As String
    Dim b() As Byte, n As Long
    n = modUtil.Utf8(s, b)
    HashText = HashBytes(b, n)
End Function

' Hash einer Datei; leere Zeichenkette, wenn die Datei nicht gelesen werden kann.
Public Function HashFile(ByVal pfad As String) As String
    Dim f As Integer, n As Long, b() As Byte
    On Error GoTo Fehler
    If Len(Dir$(pfad)) = 0 Then Exit Function
    f = FreeFile
    Open pfad For Binary Access Read As #f
    n = LOF(f)
    If n = 0 Then
        Close #f
        ReDim b(0 To 0)
        HashFile = HashBytes(b, 0)
        Exit Function
    End If
    ReDim b(0 To n - 1)
    Get #f, 1, b
    Close #f
    HashFile = HashBytes(b, n)
    Exit Function
Fehler:
    On Error Resume Next
    Close #f
    HashFile = ""
End Function
