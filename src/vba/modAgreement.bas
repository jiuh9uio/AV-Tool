Option Explicit
' Agreement Engine: Kunden, Vorgaenge (digitale Vorgangsakte), Journal, Zahlungen, Kennzahlen.

Public Const RELEVANT_FELDER As String = "Veranstaltungsart|Vertragstyp|Datum|Beginn|Ende|Personen|MindestPersonen|RaumID|Exklusiv|Serviceform|AufbauAb|AbbauBis|Sonderwuensche|Nebenabsprachen|ZahlungszielTage|AnzahlungProzent|AnzahlungFaellig|Mindestumsatz|Anrechnung|RabattProzent|Sonderoeffnung|Fremddienstleister|EigeneSpeisen|Musik|Abschlussort|RechnungName|RechnungStrasse|RechnungPLZ|RechnungOrt"

Public Function NewKunde(ByVal d As clsDict) As Long
    If Len(d.Gets("Typ")) = 0 Then d.Sets "Typ", "B2C"
    d.Sets "ID", modDB.NextId("tblKunden")
    d.Sets "AngelegtAm", Date
    d.Sets "LetzteAktivitaet", Date
    modDB.Insert "tblKunden", d
    NewKunde = CLng(d.GetN("ID"))
    modAudit.LogEvent "KUNDE_ANGELEGT", "Kunde", CStr(NewKunde), KundenName(d)
End Function

Public Sub SaveKunde(ByVal d As clsDict)
    Dim r As Long
    r = modDB.FindRow("tblKunden", "ID", d.Gets("ID"))
    If r = 0 Then Err.Raise modUtil.ERR_BASE + 200, "modAgreement", "Kunde nicht gefunden"
    d.Sets "LetzteAktivitaet", Date
    modDB.WriteRow "tblKunden", r, d
End Sub

Public Function GetKunde(ByVal id As Long) As clsDict
    Dim r As Long
    r = modDB.FindRow("tblKunden", "ID", id)
    If r = 0 Then
        Set GetKunde = New clsDict
    Else
        Set GetKunde = modDB.ReadRow("tblKunden", r)
    End If
End Function

Public Function KundenName(ByVal k As clsDict) As String
    If Len(k.Gets("Firma")) > 0 Then
        KundenName = k.Gets("Firma")
    Else
        KundenName = Trim$(k.Gets("Vorname") & " " & k.Gets("Nachname"))
    End If
End Function

Public Function KundenAnschrift(ByVal k As clsDict) As String
    KundenAnschrift = Trim$(k.Gets("Strasse"))
    If Len(Trim$(k.Gets("PLZ") & k.Gets("Ort"))) > 0 Then
        If Len(KundenAnschrift) > 0 Then KundenAnschrift = KundenAnschrift & ", "
        KundenAnschrift = KundenAnschrift & Trim$(k.Gets("PLZ") & " " & k.Gets("Ort"))
    End If
End Function

Public Function Anrede(ByVal k As clsDict) As String
    Select Case LCase$(k.Gets("Anrede"))
        Case "frau": Anrede = "Sehr geehrte Frau " & k.Gets("Nachname")
        Case "herr": Anrede = "Sehr geehrter Herr " & k.Gets("Nachname")
        Case Else: Anrede = "Sehr geehrte Damen und Herren"
    End Select
    If Len(k.Gets("Nachname")) = 0 Then Anrede = "Sehr geehrte Damen und Herren"
End Function

Private Function NextVorgangsNr() As String
    Dim r As Long, n As Long, m As Long, pre As String, s As String
    pre = "V-" & CStr(Year(Date)) & "-"
    n = modDB.LastRow("tblVorgaenge")
    For r = 2 To n
        s = modDB.GetS("tblVorgaenge", r, "ID")
        If Left$(s, Len(pre)) = pre Then
            If CLng(Val(Mid$(s, Len(pre) + 1))) > m Then m = CLng(Val(Mid$(s, Len(pre) + 1)))
        End If
    Next r
    NextVorgangsNr = pre & Right$("0000" & CStr(m + 1), 4)
End Function

Public Function NewVorgang(ByVal kundeId As Long, Optional ByVal art As String = "Veranstaltung") As String
    Dim d As clsDict, k As clsDict, typ As String
    Set k = GetKunde(kundeId)
    typ = k.Gets("Typ")
    If Len(typ) = 0 Then typ = "B2C"
    Set d = New clsDict
    d.Sets "ID", NextVorgangsNr()
    d.Sets "KundeID", kundeId
    d.Sets "Status", "Absprache"
    d.Sets "Veranstaltungsart", art
    d.Sets "Abschlussort", "GESCHAEFTSRAUM"
    d.Sets "Abrechnungsmodell", 7
    d.Sets "ZahlungszielTage", modDB.CfgN("POL_ZAHLUNGSZIEL_" & typ)
    d.Sets "AnzahlungProzent", 0
    d.Sets "AngebotGueltigBis", Date + CLng(modDB.CfgN("POL_ANGEBOT_GUELTIG_TAGE"))
    d.Sets "AngelegtVon", modSecurity.UserName
    d.Sets "AngelegtAm", Date
    d.Sets "GeaendertAm", Date
    ApplyEventDefaults d
    modDB.Insert "tblVorgaenge", d
    NewVorgang = d.Gets("ID")
    modAudit.LogEvent "VORGANG_ANGELEGT", "Vorgang", NewVorgang, art
    AddJournal NewVorgang, "System", "Vorgang angelegt", "Veranstaltungsart: " & art, 0
End Function

' Setzt Vertragstyp und Serviceform anhand der Veranstaltungsart (dynamische Maske).
Public Sub ApplyEventDefaults(ByVal d As clsDict)
    Dim r As Long
    r = modDB.FindRow("tblEventTypen", "Art", d.Gets("Veranstaltungsart"))
    If r = 0 Then Exit Sub
    d.Sets "Vertragstyp", modDB.GetS("tblEventTypen", r, "Vertragstyp")
    If Len(d.Gets("Serviceform")) = 0 Then d.Sets "Serviceform", modDB.GetS("tblEventTypen", r, "Serviceform")
End Sub

Public Function EventGruppen(ByVal art As String) As String
    EventGruppen = CStr(modDB.Lookup("tblEventTypen", "Art", art, "Gruppen"))
End Function

Public Function GetVorgang(ByVal vid As String) As clsDict
    Dim r As Long
    r = modDB.FindRow("tblVorgaenge", "ID", vid)
    If r = 0 Then Err.Raise modUtil.ERR_BASE + 201, "modAgreement", "Vorgang " & vid & " nicht gefunden"
    Set GetVorgang = modDB.ReadRow("tblVorgaenge", r)
End Function

Public Function KundeOf(ByVal vid As String) As clsDict
    Set KundeOf = GetKunde(CLng(modUtil.ToNum(modDB.Lookup("tblVorgaenge", "ID", vid, "KundeID"))))
End Function

Private Function Norm(ByVal v As Variant) As String
    If modUtil.HasDate(v) And VarType(v) = vbDate Then
        Norm = modUtil.FmtDate(v)
    ElseIf IsNumeric(v) And VarType(v) <> vbString Then
        Norm = CStr(CDbl(v))
    Else
        Norm = Trim$(modUtil.Nz(v))
        If Norm = "0" Then Norm = ""
    End If
    If Norm = "0" Then Norm = ""
End Function

' Speichert den Vorgang. Liefert die Liste der geaenderten vertragsrelevanten Felder
' und protokolliert diese in Journal und Audit-Log.
Public Function SaveVorgang(ByVal d As clsDict) As Collection
    Dim r As Long, alt As clsDict, k As Variant, res As Collection, txt As String
    Set res = New Collection
    r = modDB.FindRow("tblVorgaenge", "ID", d.Gets("ID"))
    If r = 0 Then Err.Raise modUtil.ERR_BASE + 201, "modAgreement", "Vorgang nicht gefunden"
    Set alt = modDB.ReadRow("tblVorgaenge", r)
    For Each k In d.Keys
        If modUtil.InList(CStr(k), RELEVANT_FELDER) Then
            If Norm(alt.Item(CStr(k))) <> Norm(d.Item(CStr(k))) Then
                res.Add CStr(k)
                txt = txt & CStr(k) & ": »" & Norm(alt.Item(CStr(k))) & "« -> »" & Norm(d.Item(CStr(k))) & "«" & vbLf
            End If
        End If
    Next k
    d.Sets "GeaendertAm", Date
    modDB.WriteRow "tblVorgaenge", r, d
    If res.Count > 0 Then
        modAudit.LogEvent "VORGANG_GEAENDERT", "Vorgang", d.Gets("ID"), txt
        If modContract.LatestContractId(d.Gets("ID")) > 0 Then
            AddJournal d.Gets("ID"), "Änderung", "Vertragsrelevante Änderung (" & res.Count & " Feld/er)", txt, 1
        End If
    End If
    Set SaveVorgang = res
End Function

Public Sub SetStatus(ByVal vid As String, ByVal status As String)
    Dim r As Long
    r = modDB.FindRow("tblVorgaenge", "ID", vid)
    If r = 0 Then Exit Sub
    If modDB.GetS("tblVorgaenge", r, "Status") = status Then Exit Sub
    modDB.SetV "tblVorgaenge", r, "Status", status
    modAudit.LogEvent "STATUS", "Vorgang", vid, status
End Sub

Public Function AddJournal(ByVal vid As String, ByVal typ As String, ByVal betreff As String, ByVal inhalt As String, _
                           Optional ByVal relevant As Long = 0) As Long
    Dim d As clsDict
    Set d = New clsDict
    d.Sets "ID", modDB.NextId("tblJournal")
    d.Sets "VorgangID", vid
    d.Sets "Zeit", modUtil.IsoStamp(Now)
    d.Sets "Typ", typ
    d.Sets "Betreff", betreff
    d.Sets "Inhalt", inhalt
    d.Sets "Benutzer", modSecurity.UserName
    d.Sets "Vertragsrelevant", relevant
    modDB.Insert "tblJournal", d
    AddJournal = CLng(d.GetN("ID"))
    If typ <> "System" Then modAudit.LogEvent "JOURNAL", "Vorgang", vid, typ & ": " & betreff
End Function

' ---------------------------------------------------------------- Stornierung
' Staffel-Format: "Tage:Prozent;..." absteigend, z. B. 90:10;60:30;0:90
Public Function StornoProzent(ByVal kundentyp As String, ByVal tageVorher As Long) As Double
    Dim p() As String, i As Long, q() As String
    p = Split(StornoStaffel(kundentyp), ";")
    StornoProzent = 0
    For i = LBound(p) To UBound(p)
        q = Split(p(i), ":")
        If UBound(q) = 1 Then
            StornoProzent = modUtil.ToNum(q(1))
            If tageVorher >= CLng(Val(q(0))) Then Exit Function
        End If
    Next i
End Function

Public Function StornoStaffel(ByVal kundentyp As String) As String
    If kundentyp = "B2C" Then
        StornoStaffel = modDB.Cfg("POL_STORNO_B2C")
    Else
        StornoStaffel = modDB.Cfg("POL_STORNO_B2B")
    End If
End Function

Public Function StornoStaffelText(ByVal kundentyp As String) As String
    Dim p() As String, i As Long, q() As String, vorTage As Long, t As String, tage As Long
    p = Split(StornoStaffel(kundentyp), ";")
    For i = LBound(p) To UBound(p)
        q = Split(p(i), ":")
        If UBound(q) = 1 Then
            tage = CLng(Val(q(0)))
            If i = LBound(p) Then
                t = t & "- bei Zugang der Stornierung bis einschließlich " & tage & " Tage vor Veranstaltungsbeginn: " & modUtil.FmtPct(modUtil.ToNum(q(1)))
            ElseIf tage = 0 Then
                t = t & "- bei Zugang ab " & (vorTage - 1) & " Tage vor Veranstaltungsbeginn bis zum Veranstaltungstag: " & modUtil.FmtPct(modUtil.ToNum(q(1)))
            Else
                t = t & "- bei Zugang " & (vorTage - 1) & " bis " & tage & " Tage vor Veranstaltungsbeginn: " & modUtil.FmtPct(modUtil.ToNum(q(1)))
            End If
            If i < UBound(p) Then t = t & vbLf
            vorTage = tage
        End If
    Next i
    StornoStaffelText = t
End Function

' Erfasst eine Stornierung; liefert den Hinweistext mit der pauschalierten Forderung laut Staffel.
Public Function Stornieren(ByVal vid As String, ByVal grund As String, ByVal zugang As Date) As String
    Dim v As clsDict, k As clsDict, tage As Long, pct As Double, t As clsDict, basis As Double, txt As String
    Set v = GetVorgang(vid)
    Set k = KundeOf(vid)
    Set t = modCatalog.Totals(vid)
    If modUtil.HasDate(v.Item("Datum")) Then tage = CLng(CDate(v.GetD("Datum")) - zugang)
    If tage < 0 Then tage = 0
    basis = t.GetN("Brutto")
    If modContract.SignedContractId(vid) > 0 Then
        pct = StornoProzent(k.Gets("Typ"), tage)
        txt = "Stornierung zugegangen am " & modUtil.FmtDate(zugang) & " (" & tage & " Tage vor Veranstaltung). " & _
              "Pauschale laut vertraglicher Staffel: " & modUtil.FmtPct(pct) & " von " & modUtil.FmtEuro(basis) & " = " & _
              modUtil.FmtEuro(modUtil.Round2(basis * pct / 100)) & ". Ersparte Aufwendungen/anderweitige Verwendung und " & _
              "Gegenbeweis eines geringeren Schadens beachten."
    Else
        txt = "Stornierung zugegangen am " & modUtil.FmtDate(zugang) & ". Es liegt kein unterzeichneter Vertrag vor - " & _
              "Anspruch auf Stornopauschale nicht gesichert."
    End If
    If Len(grund) > 0 Then txt = txt & vbLf & "Grund: " & grund
    AddJournal vid, "Stornierung", "Stornierung erfasst", txt, 1
    SetStatus vid, "Storniert"
    Stornieren = txt
End Function

' ---------------------------------------------------------------- Zahlungen
Public Function AddZahlung(ByVal vid As String, ByVal art As String, ByVal betrag As Double, ByVal faellig As Variant) As Long
    Dim d As clsDict
    Set d = New clsDict
    d.Sets "ID", modDB.NextId("tblZahlungen")
    d.Sets "VorgangID", vid
    d.Sets "Art", art
    d.Sets "Betrag", betrag
    If modUtil.HasDate(faellig) Then d.Sets "FaelligAm", modUtil.ToDate(faellig)
    d.Sets "Status", "OFFEN"
    modDB.Insert "tblZahlungen", d
    AddZahlung = CLng(d.GetN("ID"))
    modAudit.LogEvent "ZAHLUNG_ANGEFORDERT", "Vorgang", vid, art & " " & modUtil.FmtEuro(betrag)
End Function

Public Sub ZahlungErhalten(ByVal zahlungId As Long, ByVal am As Date)
    Dim r As Long
    r = modDB.FindRow("tblZahlungen", "ID", zahlungId)
    If r = 0 Then Exit Sub
    modDB.SetV "tblZahlungen", r, "ErhaltenAm", am
    modDB.SetV "tblZahlungen", r, "Status", "ERHALTEN"
    AddJournal modDB.GetS("tblZahlungen", r, "VorgangID"), "Zahlung", modDB.GetS("tblZahlungen", r, "Art") & " erhalten", _
               modUtil.FmtEuro(modDB.GetN("tblZahlungen", r, "Betrag")) & " am " & modUtil.FmtDate(am), 0
End Sub

' ---------------------------------------------------------------- Kennzahlen (Dashboard)
Private Function Aktiv(ByVal status As String) As Boolean
    Aktiv = Not modUtil.InList(status, "Storniert|Durchgeführt")
End Function

' Liefert Eintraege "VorgangsID|Beschreibung" zu einer Kennzahl.
Public Function KpiList(ByVal code As String) As Collection
    Dim res As Collection, r As Long, n As Long, vid As String, st As String, dt As Variant, info As String
    Dim cid As Long, cr As Long, tage As Long, c As clsDict
    Set res = New Collection
    n = modDB.LastRow("tblVorgaenge")
    For r = 2 To n
        vid = modDB.GetS("tblVorgaenge", r, "ID")
        If Len(vid) > 0 Then
            st = modDB.GetS("tblVorgaenge", r, "Status")
            dt = modUtil.ToDate(modDB.GetV("tblVorgaenge", r, "Datum"))
            tage = 9999
            If Not IsEmpty(dt) Then tage = CLng(CDate(dt) - Date)
            info = vid & "|" & vid & "  " & modUtil.FmtDate(dt) & "  " & modDB.GetS("tblVorgaenge", r, "Veranstaltungsart") & "  " & _
                   KundenName(GetKunde(CLng(modDB.GetN("tblVorgaenge", r, "KundeID")))) & "  [" & st & "]"
            cid = modContract.LatestContractId(vid)
            Select Case code
                Case "OFFENE_ABSPRACHEN"
                    If st = "Absprache" Then res.Add info
                Case "UNBESTAETIGT"
                    If modUtil.InList(st, "Angebot|Vertragsentwurf|Freigegeben|Versendet") And tage >= 0 Then res.Add info
                Case "UNTERSCHRIFT_OFFEN"
                    If modUtil.InList(st, "Freigegeben|Versendet") Then res.Add info
                Case "ANSTEHEND"
                    If st = "Unterzeichnet" And tage >= 0 And tage <= 30 Then res.Add info
                Case "ANGEBOT_LAEUFT_AB"
                    If modUtil.InList(st, "Angebot|Vertragsentwurf|Freigegeben|Versendet") Then
                        If modUtil.HasDate(modDB.GetV("tblVorgaenge", r, "AngebotGueltigBis")) Then
                            If CLng(CDate(modUtil.ToDate(modDB.GetV("tblVorgaenge", r, "AngebotGueltigBis"))) - Date) <= 7 Then res.Add info
                        End If
                    End If
                Case "RECHT_WARNUNG"
                    If Aktiv(st) And cid > 0 Then
                        If modUtil.InList(modLegalCheck.WorstLevel(cid), "ROT|ORANGE") Then res.Add info & "  Prüfergebnis: " & modLegalCheck.WorstLevel(cid)
                    End If
                Case "UNRENTABEL"
                    If Aktiv(st) And modCatalog.Positions(vid).Count > 0 Then
                        Set c = modPricing.Calculate(vid)
                        If c.Gets("Bewertung") <> "RENTABEL" Then res.Add info & "  DB " & modUtil.FmtPct(c.GetN("DBQuote")) & " (" & c.Gets("Bewertung") & ")"
                    End If
                Case "UMSATZ"
                    If Aktiv(st) And tage >= 0 And tage < 9999 Then res.Add info & "  " & modUtil.FmtEuro(modCatalog.Totals(vid).GetN("Netto")) & " netto"
                Case "RISIKO"
                    If Aktiv(st) And st <> "Unterzeichnet" And tage >= 0 And tage <= 30 Then
                        res.Add info & "  Veranstaltung in " & tage & " Tagen ohne unterzeichneten Vertrag"
                    End If
            End Select
        End If
    Next r
    If code = "ANZAHLUNG_OFFEN" Or code = "RISIKO" Then
        n = modDB.LastRow("tblZahlungen")
        For r = 2 To n
            If modDB.GetS("tblZahlungen", r, "Status") = "OFFEN" Then
                vid = modDB.GetS("tblZahlungen", r, "VorgangID")
                info = vid & "|" & vid & "  " & modDB.GetS("tblZahlungen", r, "Art") & " " & modUtil.FmtEuro(modDB.GetN("tblZahlungen", r, "Betrag")) & _
                       "  fällig " & modUtil.FmtDate(modDB.GetV("tblZahlungen", r, "FaelligAm"))
                If code = "ANZAHLUNG_OFFEN" Then
                    res.Add info
                ElseIf modUtil.HasDate(modDB.GetV("tblZahlungen", r, "FaelligAm")) Then
                    If CDate(modUtil.ToDate(modDB.GetV("tblZahlungen", r, "FaelligAm"))) < Date Then res.Add info & "  ÜBERFÄLLIG"
                End If
            End If
        Next r
    End If
    If code = "RECHT_WARNUNG" Then
        n = modLegalKB.CountOutdated()
        If n > 0 Then res.Add "|" & n & " Rechtsgrundlage(n) nicht verifiziert oder Prüfung veraltet (Rechtsdatenbank öffnen)"
    End If
    Set KpiList = res
End Function

Public Function ErwarteterUmsatz() As Double
    Dim r As Long, n As Long, dt As Variant
    n = modDB.LastRow("tblVorgaenge")
    For r = 2 To n
        If Len(modDB.GetS("tblVorgaenge", r, "ID")) > 0 Then
            If Aktiv(modDB.GetS("tblVorgaenge", r, "Status")) Then
                dt = modUtil.ToDate(modDB.GetV("tblVorgaenge", r, "Datum"))
                If Not IsEmpty(dt) Then
                    If CDate(dt) >= Date Then ErwarteterUmsatz = ErwarteterUmsatz + modCatalog.Totals(modDB.GetS("tblVorgaenge", r, "ID")).GetN("Netto")
                End If
            End If
        End If
    Next r
End Function

' Datenschutzgerechtes Loeschkonzept: anonymisiert Kunden, deren letzte Veranstaltung
' laenger als die Aufbewahrungsfrist zurueckliegt. Liefert die Anzahl.
Public Function AnonymisiereAbgelaufene(ByVal ausfuehren As Boolean) As Long
    Dim r As Long, n As Long, kid As Long, grenze As Date, rr As Variant, juengstes As Date, dt As Variant, f As Variant
    modSecurity.Require "LOESCHEN"
    grenze = DateSerial(Year(Date) - CLng(modDB.CfgN("POL_AUFBEWAHRUNG_JAHRE")), Month(Date), Day(Date))
    n = modDB.LastRow("tblKunden")
    For r = 2 To n
        kid = CLng(modDB.GetN("tblKunden", r, "ID"))
        If kid > 0 And modDB.GetN("tblKunden", r, "Anonymisiert") <> 1 Then
            juengstes = 0
            dt = modUtil.ToDate(modDB.GetV("tblKunden", r, "LetzteAktivitaet"))
            If Not IsEmpty(dt) Then juengstes = CDate(dt)
            For Each rr In modDB.RowsWhere("tblVorgaenge", "KundeID", kid)
                dt = modUtil.ToDate(modDB.GetV("tblVorgaenge", CLng(rr), "Datum"))
                If Not IsEmpty(dt) Then
                    If CDate(dt) > juengstes Then juengstes = CDate(dt)
                End If
            Next rr
            If juengstes < grenze Then
                AnonymisiereAbgelaufene = AnonymisiereAbgelaufene + 1
                If ausfuehren Then
                    For Each f In Split("Firma|Vorname|Nachname|Vertreter|Strasse|PLZ|Ort|Email|Telefon|UStID", "|")
                        modDB.SetV "tblKunden", r, CStr(f), ""
                    Next f
                    modDB.SetV "tblKunden", r, "Nachname", "[anonymisiert]"
                    modDB.SetV "tblKunden", r, "Anonymisiert", 1
                    modAudit.LogEvent "KUNDE_ANONYMISIERT", "Kunde", CStr(kid), "Aufbewahrungsfrist abgelaufen"
                End If
            End If
        End If
    Next r
End Function
