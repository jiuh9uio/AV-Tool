Option Explicit
' Rollen- und Rechteverwaltung, Anmeldung, Kundenmodus.
' Rollen: ADMIN (alles), GF (Geschaeftsfuehrung: Freigaben, Richtlinien), MA (Mitarbeiter).
' Hinweis: Excel bietet keinen starken Zugriffsschutz. Wirksamer Schutz entsteht erst durch
' Windows-Benutzerkonten, Datentraegerverschluesselung (BitLocker) und ein Dateikennwort
' (siehe Sicherheitskonzept).

Public UserName As String
Public UserRole As String
Public Kundenmodus As Boolean

Public Function PinHash(ByVal salt As String, ByVal pin As String) As String
    PinHash = modSHA256.HashText(salt & pin)
End Function

Public Function Login(ByVal benutzer As String, ByVal pin As String) As Boolean
    Dim r As Long
    r = modDB.FindRow("tblBenutzer", "Name", benutzer)
    If r = 0 Then Exit Function
    If modDB.GetN("tblBenutzer", r, "Aktiv") <> 1 Then Exit Function
    If PinHash(modDB.GetS("tblBenutzer", r, "PinSalt"), pin) <> modDB.GetS("tblBenutzer", r, "PinHash") Then
        UserName = benutzer
        modAudit.LogEvent "ANMELDUNG_FEHLGESCHLAGEN", "Benutzer", benutzer
        UserName = ""
        Exit Function
    End If
    UserName = benutzer
    UserRole = modDB.GetS("tblBenutzer", r, "Rolle")
    Kundenmodus = False
    modAudit.LogEvent "ANMELDUNG", "Benutzer", benutzer
    Login = True
End Function

Public Sub SetPin(ByVal benutzer As String, ByVal pin As String)
    Dim r As Long, salt As String
    r = modDB.FindRow("tblBenutzer", "Name", benutzer)
    If r = 0 Then Err.Raise modUtil.ERR_BASE + 110, "modSecurity", "Benutzer nicht gefunden"
    If Len(pin) < 4 Then Err.Raise modUtil.ERR_BASE + 111, "modSecurity", "Die PIN muss mindestens 4 Zeichen haben"
    Randomize
    salt = LCase$(Hex$(CLng(Rnd * 2000000000#))) & LCase$(Hex$(CLng(Timer * 100)))
    modDB.SetV "tblBenutzer", r, "PinSalt", salt
    modDB.SetV "tblBenutzer", r, "PinHash", PinHash(salt, pin)
    modAudit.LogEvent "PIN_GEAENDERT", "Benutzer", benutzer
End Sub

Public Function IsDefaultPin(ByVal benutzer As String) As Boolean
    Dim r As Long
    r = modDB.FindRow("tblBenutzer", "Name", benutzer)
    If r = 0 Then Exit Function
    IsDefaultPin = (PinHash(modDB.GetS("tblBenutzer", r, "PinSalt"), "0000") = modDB.GetS("tblBenutzer", r, "PinHash"))
End Function

' Berechtigungsmatrix.
Public Function Can(ByVal recht As String) As Boolean
    Select Case UCase$(recht)
        Case "INTERN_SEHEN"           ' Kalkulation, Margen, Risikobewertung
            Can = (Not Kundenmodus) And Len(UserName) > 0
        Case "VORGANG_BEARBEITEN", "VERTRAG_ERSTELLEN", "VERSAND"
            Can = Len(UserName) > 0
        Case "FREIGABE_STANDARD"
            Can = Len(UserName) > 0 And Not Kundenmodus
        Case "FREIGABE_RISIKO", "RABATT_GENEHMIGEN", "RICHTLINIEN", "KATALOG_PFLEGEN", "KLAUSELN_PFLEGEN", "RECHT_PFLEGEN"
            Can = (UserRole = "ADMIN" Or UserRole = "GF") And Not Kundenmodus
        Case "BENUTZER", "TABELLEN_ANZEIGEN", "LOESCHEN", "FREIGABE_ROT"
            Can = (UserRole = "ADMIN") And Not Kundenmodus
        Case Else
            Can = False
    End Select
End Function

Public Sub Require(ByVal recht As String)
    If Not Can(recht) Then Err.Raise modUtil.ERR_BASE + 120, "modSecurity", "Keine Berechtigung für diese Aktion (" & recht & ")."
End Sub
