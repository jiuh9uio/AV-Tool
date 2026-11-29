Option Explicit
' Audit Engine: revisionsnachvollziehbares Aenderungsprotokoll mit Hash-Verkettung.
' Jeder Eintrag enthaelt den Hash des Vorgaengers; nachtraegliche Aenderungen an
' frueheren Eintraegen werden durch VerifyChain erkannt.

Public Sub LogEvent(ByVal aktion As String, ByVal objekt As String, ByVal objektId As String, Optional ByVal details As String = "")
    Dim d As clsDict, n As Long, vor As String, zeit As String, id As Long
    n = modDB.LastRow("tblAudit")
    If n >= 2 Then vor = modDB.GetS("tblAudit", n, "Hash")
    id = modDB.NextId("tblAudit")
    zeit = modUtil.IsoStamp(Now)
    If Len(details) > 2000 Then details = Left$(details, 2000) & " [...]"
    Set d = New clsDict
    d.Sets "ID", id
    d.Sets "Zeit", zeit
    d.Sets "Benutzer", modSecurity.UserName
    d.Sets "Aktion", aktion
    d.Sets "Objekt", objekt
    d.Sets "ObjektID", objektId
    d.Sets "Details", details
    d.Sets "VorHash", vor
    d.Sets "Hash", EntryHash(vor, id, zeit, modSecurity.UserName, aktion, objekt, objektId, details)
    modDB.Insert "tblAudit", d
End Sub

Private Function EntryHash(ByVal vor As String, ByVal id As Long, ByVal zeit As String, ByVal benutzer As String, _
                           ByVal aktion As String, ByVal objekt As String, ByVal objektId As String, ByVal details As String) As String
    EntryHash = modSHA256.HashText(vor & "|" & CStr(id) & "|" & zeit & "|" & benutzer & "|" & aktion & "|" & objekt & "|" & objektId & "|" & details)
End Function

' Liefert 0, wenn die Kette unversehrt ist, sonst die ID des ersten fehlerhaften Eintrags.
Public Function VerifyChain() As Long
    Dim r As Long, n As Long, vor As String, h As String
    n = modDB.LastRow("tblAudit")
    For r = 2 To n
        If modDB.GetS("tblAudit", r, "VorHash") <> vor Then
            VerifyChain = CLng(modDB.GetN("tblAudit", r, "ID"))
            Exit Function
        End If
        h = EntryHash(vor, CLng(modDB.GetN("tblAudit", r, "ID")), modDB.GetS("tblAudit", r, "Zeit"), _
                      modDB.GetS("tblAudit", r, "Benutzer"), modDB.GetS("tblAudit", r, "Aktion"), _
                      modDB.GetS("tblAudit", r, "Objekt"), modDB.GetS("tblAudit", r, "ObjektID"), _
                      modDB.GetS("tblAudit", r, "Details"))
        If h <> modDB.GetS("tblAudit", r, "Hash") Then
            VerifyChain = CLng(modDB.GetN("tblAudit", r, "ID"))
            Exit Function
        End If
        vor = h
    Next r
End Function
