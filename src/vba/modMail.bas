Option Explicit
' E-Mail-Anbindung mit lokaler Warteschlange (tblVersand).
' Versandwege: OUTLOOK (lokal installiertes Outlook; Authentifizierung inkl. OAuth 2.0 uebernimmt Outlook)
'              SMTP (CDO.Message, in Windows enthalten; implizites SSL/TLS, Benutzer/Passwort).
' NICHT implementiert: eigener OAuth-2.0-Ablauf fuer SMTP (offene Integrationsanforderung).
' Passwoerter werden nie in Tabellen oder Code gespeichert, sondern in der Windows-Anmeldeinformationsverwaltung.

Public Const CRED_TARGET As String = "AVTool/SMTP"

Public Function RenderTemplate(ByVal schluessel As String, ByVal vid As String, ByVal cid As Long, ByVal alsBetreff As Boolean) As String
    Dim r As Long, t As String, ctx As clsDict, k As clsDict, v As clsDict, c As clsDict, anz As String
    r = modDB.FindRow("tblVorlagen", "Schluessel", schluessel)
    If r = 0 Then Err.Raise modUtil.ERR_BASE + 800, "modMail", "E-Mail-Vorlage nicht gefunden: " & schluessel
    t = modDB.GetS("tblVorlagen", r, IIf(alsBetreff, "Betreff", "Text"))
    Set ctx = modContract.BuildContext(vid)
    Set k = modAgreement.KundeOf(vid)
    Set v = modAgreement.GetVorgang(vid)
    ctx.Sets "P_ANREDE", modAgreement.Anrede(k)
    ctx.Sets "P_FIRMA_BANK", modDB.Cfg("FIRMA_BANK")
    ctx.Sets "P_VERSION", ""
    ctx.Sets "P_PDF_HASH", ""
    ctx.Sets "P_DATUM", modUtil.FmtDate(v.Item("Datum"))
    If cid > 0 Then
        Set c = modContract.GetContract(cid)
        ctx.Sets "P_VERSION", c.Gets("Version")
        ctx.Sets "P_PDF_HASH", modUtil.Nz(c.Gets("PdfHash"), "(noch nicht abgeschlossen)")
    End If
    If ctx.GetN("ANZAHLUNG_BETRAG_NUM") > 0 Then
        anz = "Bitte überweisen Sie die vereinbarte Anzahlung von " & modUtil.FmtEuro(ctx.GetN("ANZAHLUNG_BETRAG_NUM")) & " bis zum " & _
              modUtil.FmtDate(v.Item("AnzahlungFaellig")) & " unter Angabe der Vorgangsnummer " & vid & "." & vbLf & vbLf
    End If
    ctx.Sets "P_ANZAHLUNG_TEXT", anz
    ctx.Sets "P_ANZAHLUNG_BETRAG", modUtil.FmtEuro(ctx.GetN("ANZAHLUNG_BETRAG_NUM"))
    RenderTemplate = modContract.FillText(t, ctx)
End Function

' Stellt eine E-Mail in die lokale Warteschlange. Rueckgabe: ID des Versandauftrags.
Public Function Enqueue(ByVal vid As String, ByVal cid As Long, ByVal an As String, ByVal kopie As String, ByVal betreff As String, _
                        ByVal text As String, ByVal anhang As String) As Long
    Dim d As clsDict
    If InStr(an, "@") = 0 Then Err.Raise modUtil.ERR_BASE + 801, "modMail", "Keine gültige Empfängeradresse hinterlegt."
    Set d = New clsDict
    d.Sets "ID", modDB.NextId("tblVersand")
    d.Sets "VorgangID", vid
    d.Sets "VertragID", cid
    d.Sets "An", an
    d.Sets "Kopie", kopie
    d.Sets "Betreff", betreff
    d.Sets "Text", text
    d.Sets "Anhang", anhang
    d.Sets "Status", "WARTEND"
    d.Sets "ErstelltAm", modUtil.IsoStamp(Now)
    d.Sets "Versuche", 0
    d.Sets "Weg", modDB.Cfg("MAIL_WEG")
    modDB.Insert "tblVersand", d
    Enqueue = CLng(d.GetN("ID"))
    modAudit.LogEvent "VERSAND_EINGEREIHT", "Vertrag", CStr(cid), an & " | " & betreff
End Function

' Sendet einen Auftrag. Rueckgabe True bei Uebergabe an Outlook/SMTP-Server.
' Hinweis: "GESENDET" dokumentiert die erfolgreiche Uebergabe, nicht den Zugang beim Empfaenger.
Public Function SendOne(ByVal id As Long) As Boolean
    Dim r As Long, weg As String, fehler As String
    r = modDB.FindRow("tblVersand", "ID", id)
    If r = 0 Then Exit Function
    If modDB.GetS("tblVersand", r, "Status") = "GESENDET" Then
        SendOne = True
        Exit Function
    End If
    weg = UCase$(modDB.Cfg("MAIL_WEG"))
    modDB.SetV "tblVersand", r, "Versuche", modDB.GetN("tblVersand", r, "Versuche") + 1
    modDB.SetV "tblVersand", r, "Weg", weg
    If Len(modDB.GetS("tblVersand", r, "Anhang")) > 0 Then
        If Len(Dir$(modDB.GetS("tblVersand", r, "Anhang"))) = 0 Then fehler = "Anhang nicht gefunden: " & modDB.GetS("tblVersand", r, "Anhang")
    End If
    If Len(fehler) = 0 Then
        If weg = "SMTP" Then
            fehler = SendSmtp(r)
        Else
            fehler = SendOutlook(r)
        End If
    End If
    If Len(fehler) = 0 Then
        modDB.SetV "tblVersand", r, "Status", "GESENDET"
        modDB.SetV "tblVersand", r, "GesendetAm", modUtil.IsoStamp(Now)
        modDB.SetV "tblVersand", r, "Fehler", ""
        modAgreement.AddJournal modDB.GetS("tblVersand", r, "VorgangID"), "E-Mail", "Versendet: " & modDB.GetS("tblVersand", r, "Betreff"), _
            "An: " & modDB.GetS("tblVersand", r, "An") & vbLf & "Weg: " & weg & vbLf & "Anhang: " & modDB.GetS("tblVersand", r, "Anhang"), 0
        If CLng(modDB.GetN("tblVersand", r, "VertragID")) > 0 Then MarkVersendet CLng(modDB.GetN("tblVersand", r, "VertragID"))
        SendOne = True
    Else
        modDB.SetV "tblVersand", r, "Status", "FEHLER"
        modDB.SetV "tblVersand", r, "Fehler", Left$(fehler, 500)
        modAudit.LogEvent "VERSAND_FEHLER", "Versand", CStr(id), fehler
    End If
    WriteProtokoll r
End Function

Private Sub MarkVersendet(ByVal cid As Long)
    Dim r As Long
    r = modContract.ContractRow(cid)
    If modDB.GetS("tblVertraege", r, "Status") = "Freigegeben" Then
        modDB.SetV "tblVertraege", r, "Status", "Versendet"
        modAgreement.SetStatus modDB.GetS("tblVertraege", r, "VorgangID"), "Versendet"
    End If
End Sub

Private Function SendOutlook(ByVal r As Long) As String
    Dim ol As Object, m As Object
    On Error GoTo Fehler
    Set ol = CreateObject("Outlook.Application")
    Set m = ol.CreateItem(0)
    m.To = modDB.GetS("tblVersand", r, "An")
    If Len(modDB.GetS("tblVersand", r, "Kopie")) > 0 Then m.BCC = modDB.GetS("tblVersand", r, "Kopie")
    m.Subject = modDB.GetS("tblVersand", r, "Betreff")
    m.Body = Replace(modDB.GetS("tblVersand", r, "Text"), vbLf, vbCrLf)
    If Len(modDB.GetS("tblVersand", r, "Anhang")) > 0 Then m.Attachments.Add modDB.GetS("tblVersand", r, "Anhang")
    m.Send
    Exit Function
Fehler:
    SendOutlook = "Outlook: " & Err.Number & " " & Err.Description
End Function

Private Function SendSmtp(ByVal r As Long) As String
    Dim m As Object, cfg As Object, pw As String
    Const S As String = "http://schemas.microsoft.com/cdo/configuration/"
    On Error GoTo Fehler
    If Len(modDB.Cfg("SMTP_HOST")) = 0 Then
        SendSmtp = "SMTP-Server ist nicht konfiguriert."
        Exit Function
    End If
    pw = modWinApi.CredRead(CRED_TARGET)
    If Len(pw) = 0 Then
        SendSmtp = "Kein SMTP-Passwort in der Windows-Anmeldeinformationsverwaltung hinterlegt (Einstellungen > E-Mail)."
        Exit Function
    End If
    Set m = CreateObject("CDO.Message")
    Set cfg = CreateObject("CDO.Configuration")
    cfg.Fields.Item(S & "sendusing") = 2
    cfg.Fields.Item(S & "smtpserver") = modDB.Cfg("SMTP_HOST")
    cfg.Fields.Item(S & "smtpserverport") = CLng(modDB.CfgN("SMTP_PORT"))
    cfg.Fields.Item(S & "smtpauthenticate") = 1
    cfg.Fields.Item(S & "smtpusessl") = True
    cfg.Fields.Item(S & "sendusername") = modDB.Cfg("SMTP_BENUTZER")
    cfg.Fields.Item(S & "sendpassword") = pw
    cfg.Fields.Item(S & "smtpconnectiontimeout") = 30
    cfg.Fields.Update
    Set m.Configuration = cfg
    m.From = modDB.Cfg("MAIL_ABSENDER")
    m.To = modDB.GetS("tblVersand", r, "An")
    If Len(modDB.GetS("tblVersand", r, "Kopie")) > 0 Then m.BCC = modDB.GetS("tblVersand", r, "Kopie")
    m.Subject = modDB.GetS("tblVersand", r, "Betreff")
    m.BodyPart.Charset = "utf-8"
    m.TextBody = Replace(modDB.GetS("tblVersand", r, "Text"), vbLf, vbCrLf)
    If Len(modDB.GetS("tblVersand", r, "Anhang")) > 0 Then m.AddAttachment modDB.GetS("tblVersand", r, "Anhang")
    m.Send
    pw = ""
    Exit Function
Fehler:
    pw = ""
    SendSmtp = "SMTP: " & Err.Number & " " & Err.Description & " (Internetverbindung, Serverdaten und Passwort prüfen)"
End Function

' Sendet alle wartenden und fehlgeschlagenen Auftraege erneut. Rueckgabe: Zusammenfassung.
Public Function SendQueued() As String
    Dim r As Long, n As Long, ok As Long, fehl As Long, ids As Collection, i As Long
    Set ids = New Collection
    n = modDB.LastRow("tblVersand")
    For r = 2 To n
        If modUtil.InList(modDB.GetS("tblVersand", r, "Status"), "WARTEND|FEHLER") Then ids.Add CLng(modDB.GetN("tblVersand", r, "ID"))
    Next r
    For i = 1 To ids.Count
        If SendOne(CLng(ids.Item(i))) Then ok = ok + 1 Else fehl = fehl + 1
    Next i
    SendQueued = ok & " gesendet, " & fehl & " fehlgeschlagen (verbleiben in der Warteschlange)."
End Function

Public Function QueueCount() As Long
    Dim r As Long, n As Long
    n = modDB.LastRow("tblVersand")
    For r = 2 To n
        If modUtil.InList(modDB.GetS("tblVersand", r, "Status"), "WARTEND|FEHLER") Then QueueCount = QueueCount + 1
    Next r
End Function

' Versandprotokoll als Textdatei im Ordner Versandprotokolle.
Private Sub WriteProtokoll(ByVal r As Long)
    Dim f As Integer, pfad As String
    On Error GoTo Ende
    pfad = modDocument.BereichsOrdner("Versandprotokolle") & Application.PathSeparator & "Versand_" & Format$(Date, "yyyy-mm") & ".log"
    f = FreeFile
    Open pfad For Append As #f
    Print #f, modUtil.IsoStamp(Now) & vbTab & modDB.GetS("tblVersand", r, "VorgangID") & vbTab & modDB.GetS("tblVersand", r, "Status") & vbTab & _
              modDB.GetS("tblVersand", r, "An") & vbTab & modDB.GetS("tblVersand", r, "Betreff") & vbTab & modDB.GetS("tblVersand", r, "Anhang") & vbTab & modDB.GetS("tblVersand", r, "Fehler")
    Close #f
Ende:
End Sub
