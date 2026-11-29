Option Explicit
' Einfaches Schluessel-Wert-Objekt (ohne Abhaengigkeit von Scripting.Dictionary).
' Schluessel sind nicht case-sensitiv; Werte sind Skalare (Text, Zahl, Datum).

Private mKeys As Collection
Private mVals As Collection

Private Sub Class_Initialize()
    Set mKeys = New Collection
    Set mVals = New Collection
End Sub

Public Sub Sets(ByVal k As String, ByVal v As Variant)
    Dim u As String
    u = UCase$(k)
    If Has(k) Then
        mVals.Remove u
    Else
        mKeys.Add k, u
    End If
    mVals.Add v, u
End Sub

Public Function Has(ByVal k As String) As Boolean
    Dim t As Variant
    On Error GoTo Fehlt
    t = mKeys.Item(UCase$(k))
    Has = True
    Exit Function
Fehlt:
    Has = False
End Function

Public Function Item(ByVal k As String) As Variant
    If Has(k) Then
        Item = mVals.Item(UCase$(k))
    Else
        Item = ""
    End If
End Function

Public Function Gets(ByVal k As String) As String
    Dim v As Variant
    v = Item(k)
    If IsNull(v) Or IsEmpty(v) Then
        Gets = ""
    ElseIf IsError(v) Then
        Gets = ""
    Else
        Gets = CStr(v)
    End If
End Function

Public Function GetN(ByVal k As String) As Double
    GetN = modUtil.ToNum(Item(k))
End Function

Public Function GetD(ByVal k As String) As Variant
    GetD = modUtil.ToDate(Item(k))
End Function

Public Function Keys() As Collection
    Set Keys = mKeys
End Function

Public Property Get Count() As Long
    Count = mKeys.Count
End Property
