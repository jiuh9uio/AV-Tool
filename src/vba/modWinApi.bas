Option Explicit
' Windows-spezifische Funktionen (nur unter Microsoft Excel fuer Windows lauffaehig):
'  - Live-Zeichnen der Unterschrift per GDI auf dem Formularfenster
'  - Windows-Anmeldeinformationsverwaltung (Credential Manager) fuer das SMTP-Passwort
'  - Start der Bildschirmtastatur
' UNGETESTET in der Entwicklungsumgebung (kein Windows verfuegbar) - siehe Testprotokoll.

#If VBA7 Then
    Private Type CREDENTIALW
        Flags As Long
        CredType As Long
        TargetName As LongPtr
        Comment As LongPtr
        LastWrittenLo As Long
        LastWrittenHi As Long
        CredentialBlobSize As Long
        CredentialBlob As LongPtr
        Persist As Long
        AttributeCount As Long
        Attributes As LongPtr
        TargetAlias As LongPtr
        UserName As LongPtr
    End Type

    Private Declare PtrSafe Function FindWindowA Lib "user32" (ByVal lpClassName As String, ByVal lpWindowName As String) As LongPtr
    Private Declare PtrSafe Function FindWindowExA Lib "user32" (ByVal hWndParent As LongPtr, ByVal hWndChildAfter As LongPtr, ByVal lpszClass As String, ByVal lpszWindow As String) As LongPtr
    Private Declare PtrSafe Function GetDC Lib "user32" (ByVal hWnd As LongPtr) As LongPtr
    Private Declare PtrSafe Function ReleaseDC Lib "user32" (ByVal hWnd As LongPtr, ByVal hDC As LongPtr) As Long
    Private Declare PtrSafe Function GetDeviceCaps Lib "gdi32" (ByVal hDC As LongPtr, ByVal nIndex As Long) As Long
    Private Declare PtrSafe Function CreatePen Lib "gdi32" (ByVal nPenStyle As Long, ByVal nWidth As Long, ByVal crColor As Long) As LongPtr
    Private Declare PtrSafe Function SelectObject Lib "gdi32" (ByVal hDC As LongPtr, ByVal hObject As LongPtr) As LongPtr
    Private Declare PtrSafe Function DeleteObject Lib "gdi32" (ByVal hObject As LongPtr) As Long
    Private Declare PtrSafe Function MoveToEx Lib "gdi32" (ByVal hDC As LongPtr, ByVal x As Long, ByVal y As Long, ByVal lpPoint As LongPtr) As Long
    Private Declare PtrSafe Function LineTo Lib "gdi32" (ByVal hDC As LongPtr, ByVal x As Long, ByVal y As Long) As Long
    Private Declare PtrSafe Function CredWriteW Lib "advapi32" (ByRef Credential As CREDENTIALW, ByVal Flags As Long) As Long
    Private Declare PtrSafe Function CredReadW Lib "advapi32" (ByVal TargetName As LongPtr, ByVal CredType As Long, ByVal Flags As Long, ByRef pCredential As LongPtr) As Long
    Private Declare PtrSafe Function CredDeleteW Lib "advapi32" (ByVal TargetName As LongPtr, ByVal CredType As Long, ByVal Flags As Long) As Long
    Private Declare PtrSafe Sub CredFree Lib "advapi32" (ByVal Buffer As LongPtr)
    Private Declare PtrSafe Sub CopyMemory Lib "kernel32" Alias "RtlMoveMemory" (ByRef Destination As Any, ByVal Source As LongPtr, ByVal Length As LongPtr)
    Private Declare PtrSafe Function ShellExecuteA Lib "shell32" (ByVal hWnd As LongPtr, ByVal lpOperation As String, ByVal lpFile As String, ByVal lpParameters As String, ByVal lpDirectory As String, ByVal nShowCmd As Long) As LongPtr

    Private mHwnd As LongPtr
    Private mDC As LongPtr
    Private mPen As LongPtr
    Private mOldPen As LongPtr
#End If

Private mDpi As Double
Private mOffX As Double
Private mOffY As Double

' Bereitet das Live-Zeichnen vor. offX/offY: Position des Unterschriftsfelds im Formular (Punkt).
Public Function DrawBegin(ByVal formCaption As String, ByVal offX As Double, ByVal offY As Double) As Boolean
#If VBA7 Then
    Dim child As LongPtr
    On Error GoTo Fehler
    DrawEnd
    mHwnd = FindWindowA("ThunderDFrame", formCaption)
    If mHwnd = 0 Then Exit Function
    child = FindWindowExA(mHwnd, 0, vbNullString, vbNullString)
    If child <> 0 Then mHwnd = child
    mDC = GetDC(mHwnd)
    If mDC = 0 Then Exit Function
    mDpi = GetDeviceCaps(mDC, 88)       ' LOGPIXELSX
    If mDpi <= 0 Then mDpi = 96
    mPen = CreatePen(0, CLng(mDpi / 48), RGB(20, 20, 90))
    mOldPen = SelectObject(mDC, mPen)
    mOffX = offX: mOffY = offY
    DrawBegin = True
    Exit Function
Fehler:
    DrawBegin = False
#End If
End Function

Public Sub DrawLine(ByVal x1 As Double, ByVal y1 As Double, ByVal x2 As Double, ByVal y2 As Double)
#If VBA7 Then
    If mDC = 0 Then Exit Sub
    MoveToEx mDC, CLng((mOffX + x1) * mDpi / 72), CLng((mOffY + y1) * mDpi / 72), 0
    LineTo mDC, CLng((mOffX + x2) * mDpi / 72), CLng((mOffY + y2) * mDpi / 72)
#End If
End Sub

Public Sub DrawEnd()
#If VBA7 Then
    On Error Resume Next
    If mDC <> 0 Then
        If mOldPen <> 0 Then SelectObject mDC, mOldPen
        If mPen <> 0 Then DeleteObject mPen
        ReleaseDC mHwnd, mDC
    End If
    mDC = 0: mPen = 0: mOldPen = 0: mHwnd = 0
#End If
End Sub

' Speichert ein Geheimnis in der Windows-Anmeldeinformationsverwaltung (benutzergebunden, durch Windows verschluesselt).
Public Function CredWrite(ByVal target As String, ByVal benutzer As String, ByVal geheimnis As String) As Boolean
#If VBA7 Then
    Dim c As CREDENTIALW, blob() As Byte
    On Error GoTo Fehler
    blob = geheimnis                    ' UTF-16LE
    c.CredType = 1                      ' CRED_TYPE_GENERIC
    c.TargetName = StrPtr(target)
    c.CredentialBlobSize = UBound(blob) + 1
    c.CredentialBlob = VarPtr(blob(0))
    c.Persist = 2                       ' CRED_PERSIST_LOCAL_MACHINE
    c.UserName = StrPtr(benutzer)
    CredWrite = (CredWriteW(c, 0) <> 0)
    Erase blob
    Exit Function
Fehler:
    CredWrite = False
#End If
End Function

Public Function CredRead(ByVal target As String) As String
#If VBA7 Then
    Dim p As LongPtr, c As CREDENTIALW, blob() As Byte
    On Error GoTo Fehler
    If CredReadW(StrPtr(target), 1, 0, p) = 0 Then Exit Function
    CopyMemory c, p, LenB(c)
    If c.CredentialBlobSize > 0 Then
        ReDim blob(0 To c.CredentialBlobSize - 1)
        CopyMemory blob(0), c.CredentialBlob, c.CredentialBlobSize
        CredRead = blob
    End If
    CredFree p
    Exit Function
Fehler:
    CredRead = ""
#End If
End Function

Public Sub CredDelete(ByVal target As String)
#If VBA7 Then
    On Error Resume Next
    CredDeleteW StrPtr(target), 1, 0
#End If
End Sub

' Blendet die Windows-Bildschirmtastatur ein.
Public Sub ShowKeyboard()
#If VBA7 Then
    Dim p As String
    On Error Resume Next
    p = Environ$("CommonProgramFiles") & "\microsoft shared\ink\TabTip.exe"
    If Len(Dir$(p)) > 0 Then
        ShellExecuteA 0, "open", p, vbNullString, vbNullString, 1
    Else
        ShellExecuteA 0, "open", "osk.exe", vbNullString, vbNullString, 1
    End If
#End If
End Sub
