Option Explicit
' Contract Engine: erzeugt Vertraege deterministisch aus Absprachen, Leistungen und der
' versionierten Klauselbibliothek. Es werden ausschliesslich hinterlegte Textbausteine
' kombiniert und mit Daten des Vorgangs befuellt - keine frei generierten Formulierungen.
' Unterzeichnete Versionen sind gesperrt; Aenderungen erfolgen als versionierter Nachtrag.

Public Const FEHLT As String = "[ANGABE FEHLT: "

Private Function Betrag(ByVal netto As Double, ByVal brutto As Double, ByVal typ As String) As String
    If typ = "B2C" Then
        Betrag = modUtil.FmtEuro(brutto) & " inkl. USt"
    Else
        Betrag = modUtil.FmtEuro(netto) & " zzgl. gesetzlicher USt"
    End If
End Function

Private Sub PutP(ByVal ctx As clsDict, ByVal name As String, ByVal wert As String, Optional ByVal pflicht As Boolean = False, Optional ByVal ersatz As String = "")
    If Len(Trim$(wert)) = 0 Then
        If pflicht Then
            wert = FEHLT & name & "]"
        Else
            wert = ersatz
        End If
    End If
    ctx.Sets "P_" & name, wert
End Sub

' Kontext eines Vorgangs: Variablen fuer Klauselbedingungen (ohne Praefix) und Platzhalterwerte (Praefix P_).
Public Function BuildContext(ByVal vid As String) As clsDict
    Dim ctx As clsDict, v As clsDict, k As clsDict, t As clsDict, typ As String, ust As Double, s As String
    Dim raumN As Double, raumB As Double, mu As Double, anzB As Double, tage As Long, verl As Double, kr As Long, rr As Variant
    Dim sonderStd As Double, kork As Double, rechn As String
    Set ctx = New clsDict
    Set v = modAgreement.GetVorgang(vid)
    Set k = modAgreement.KundeOf(vid)
    Set t = modCatalog.Totals(vid)
    typ = k.Gets("Typ")
    If Len(typ) = 0 Then typ = "B2C"
    ust = modDB.CfgN("KALK_UST_STANDARD")
    raumN = t.GetN("NettoRaum"): raumB = t.GetN("BruttoRaum")
    mu = v.GetN("Mindestumsatz")
    If modUtil.HasDate(v.Item("Datum")) Then tage = CLng(CDate(v.GetD("Datum")) - Date)

    ' ---- Variablen fuer Bedingungen
    ctx.Sets "KUNDENTYP", typ
    ctx.Sets "KAUFMANN", IIf(typ = "OEFF" Or (typ = "B2B" And k.GetN("Kaufmann") = 1), 1, 0)
    ctx.Sets "ART", v.Gets("Veranstaltungsart")
    ctx.Sets "EXKLUSIV", CLng(v.GetN("Exklusiv"))
    ctx.Sets "PERSONEN", v.GetN("Personen")
    ctx.Sets "MINDESTPERSONEN", v.GetN("MindestPersonen")
    ctx.Sets "MINDESTUMSATZ", mu
    ctx.Sets "RAUMMIETE", raumN
    ctx.Sets "PAUSCHALE_PP", t.GetN("PauschalePPNetto")
    ctx.Sets "ANZAHLUNG", v.GetN("AnzahlungProzent")
    ctx.Sets "SONDEROEFFNUNG", IIf(v.GetN("Sonderoeffnung") = 1 Or t.GetN("NettoSonder") > 0, 1, 0)
    ctx.Sets "FREMDDIENSTLEISTER", IIf(v.GetN("Fremddienstleister") = 1 Or modCatalog.HasKategorie(vid, "Fremdleistungen"), 1, 0)
    ctx.Sets "EIGENE_SPEISEN", CLng(v.GetN("EigeneSpeisen"))
    ctx.Sets "MUSIK", CLng(v.GetN("Musik"))
    ctx.Sets "ABSCHLUSSORT", modUtil.Nz(v.Gets("Abschlussort"), "GESCHAEFTSRAUM")
    ctx.Sets "ANRECHNUNG", CLng(v.GetN("Anrechnung"))
    ctx.Sets "NEBENABSPRACHEN", IIf(Len(Trim$(v.Gets("Nebenabsprachen"))) > 0, 1, 0)
    ctx.Sets "MODELL", CLng(v.GetN("Abrechnungsmodell"))
    ctx.Sets "TAGE_BIS_EVENT", tage
    ctx.Sets "BRUTTO", t.GetN("Brutto")
    ctx.Sets "NETTO", t.GetN("Netto")

    ' ---- Platzhalter
    PutP ctx, "FIRMA_NAME", modDB.Cfg("FIRMA_NAME"), True
    PutP ctx, "FIRMA_ANSCHRIFT", modDB.Cfg("FIRMA_ANSCHRIFT"), True
    PutP ctx, "FIRMA_VERTRETER", modDB.Cfg("FIRMA_VERTRETER"), True
    PutP ctx, "FIRMA_EMAIL", modDB.Cfg("FIRMA_EMAIL"), True
    PutP ctx, "GERICHTSSTAND_ORT", modDB.Cfg("GERICHTSSTAND_ORT"), True
    PutP ctx, "KUNDE_NAME", modAgreement.KundenName(k), True
    PutP ctx, "KUNDE_ANSCHRIFT", modAgreement.KundenAnschrift(k), True
    PutP ctx, "KUNDE_VERTRETER", k.Gets("Vertreter"), (typ <> "B2C")
    rechn = Trim$(v.Gets("RechnungName"))
    If Len(rechn) > 0 Then
        rechn = rechn & ", " & v.Gets("RechnungStrasse") & ", " & Trim$(v.Gets("RechnungPLZ") & " " & v.Gets("RechnungOrt"))
    Else
        rechn = modAgreement.KundenName(k) & ", " & modAgreement.KundenAnschrift(k)
    End If
    PutP ctx, "RECHNUNGSANSCHRIFT", rechn, True
    PutP ctx, "ANSPRECHPARTNER", modUtil.Nz(v.Gets("Ansprechpartner"), Trim$(k.Gets("Vorname") & " " & k.Gets("Nachname"))), True
    PutP ctx, "VORGANGSNR", vid, True
    PutP ctx, "VERTRAGSTYP", v.Gets("Vertragstyp"), False, "Veranstaltungsvertrag"
    PutP ctx, "VERANSTALTUNGSART", v.Gets("Veranstaltungsart"), True
    s = modUtil.FmtDate(v.Item("Datum"))
    If Len(s) > 0 Then s = modUtil.WochentagDe(CDate(v.GetD("Datum"))) & ", " & s
    PutP ctx, "DATUM", s, True
    PutP ctx, "BEGINN", v.Gets("Beginn"), True
    PutP ctx, "ENDE", v.Gets("Ende"), True
    PutP ctx, "AUFBAU_AB", modUtil.Nz(v.Gets("AufbauAb"), v.Gets("Beginn")), True
    PutP ctx, "ABBAU_BIS", modUtil.Nz(v.Gets("AbbauBis"), v.Gets("Ende")), True
    PutP ctx, "RAUM", CStr(modDB.Lookup("tblRaeume", "ID", v.GetN("RaumID"), "Name")), True
    PutP ctx, "PERSONEN", IIf(v.GetN("Personen") > 0, CStr(v.GetN("Personen")), ""), True
    PutP ctx, "MINDESTPERSONEN", IIf(v.GetN("MindestPersonen") > 0, CStr(v.GetN("MindestPersonen")), ""), True
    PutP ctx, "MELDEFRIST_TAGE", modDB.Cfg("POL_MELDEFRIST_TAGE"), True
    PutP ctx, "TOLERANZ_PROZENT", modDB.Cfg("POL_TOLERANZ_PROZENT"), True
    PutP ctx, "SERVICEFORM", v.Gets("Serviceform"), False, "nach Absprache"
    PutP ctx, "RAUMMIETE", IIf(raumN > 0, Betrag(raumN, raumB, typ), ""), True
    PutP ctx, "MINDESTUMSATZ", IIf(mu > 0, Betrag(mu, modUtil.Round2(mu * (1 + ust / 100)), typ), ""), True
    PutP ctx, "PAUSCHALE_PP", IIf(t.GetN("PauschalePPNetto") > 0, Betrag(t.GetN("PauschalePPNetto"), t.GetN("PauschalePPBrutto"), typ), ""), True
    If typ = "B2C" Then
        PutP ctx, "GESAMTPREIS", IIf(t.GetN("Brutto") > 0, modUtil.FmtEuro(t.GetN("Brutto")) & " inkl. USt", ""), True
    Else
        PutP ctx, "GESAMTPREIS", IIf(t.GetN("Netto") > 0, modUtil.FmtEuro(t.GetN("Netto")) & " zzgl. gesetzlicher USt (" & modUtil.FmtEuro(t.GetN("Brutto")) & " brutto)", ""), True
    End If
    anzB = modUtil.Round2(t.GetN("Brutto") * v.GetN("AnzahlungProzent") / 100)
    ctx.Sets "ANZAHLUNG_BETRAG_NUM", anzB
    PutP ctx, "ANZAHLUNG_PROZENT", IIf(v.GetN("AnzahlungProzent") > 0, modUtil.FmtNum(v.GetN("AnzahlungProzent"), 0), ""), True
    PutP ctx, "ANZAHLUNG_BETRAG", IIf(anzB > 0, modUtil.FmtEuro(anzB) & " (einschließlich Umsatzsteuer)", ""), True
    PutP ctx, "ANZAHLUNG_FAELLIG", modUtil.FmtDate(v.Item("AnzahlungFaellig")), True
    PutP ctx, "ZAHLUNGSZIEL_TAGE", IIf(v.GetN("ZahlungszielTage") > 0, CStr(v.GetN("ZahlungszielTage")), ""), True
    PutP ctx, "STORNO_STAFFEL", modAgreement.StornoStaffelText(typ), True
    ' Verlaengerungsstunde: gebuchte Position, sonst Katalogpreis
    For Each rr In modCatalog.CatalogRows("Verlängerungsstunden")
        If verl = 0 Then verl = modDB.GetN("tblKatalog", CLng(rr), "NettoVK")
    Next rr
    PutP ctx, "VERLAENGERUNG_PREIS", IIf(verl > 0, Betrag(verl, modUtil.Round2(verl * (1 + ust / 100)), typ), ""), True
    PutP ctx, "VERLAENGERUNG_BIS", modDB.Cfg("POL_VERLAENGERUNG_BIS"), True
    If t.GetN("NettoSonder") > 0 Then
        PutP ctx, "SONDEROEFFNUNG_ZUSCHLAG", Betrag(t.GetN("NettoSonder"), modUtil.Round2(t.GetN("NettoSonder") * (1 + ust / 100)), typ)
    Else
        sonderStd = modDB.CfgN("POL_SONDEROEFFNUNG_ZUSCHLAG_STUNDE")
        PutP ctx, "SONDEROEFFNUNG_ZUSCHLAG", IIf(sonderStd > 0, Betrag(sonderStd, modUtil.Round2(sonderStd * (1 + ust / 100)), typ) & " je angefangene Stunde außerhalb der regulären Öffnungszeit", ""), True
    End If
    kork = modDB.CfgN("POL_KORKGELD")
    PutP ctx, "KORKGELD", IIf(kork > 0, Betrag(modUtil.Round2(kork / (1 + ust / 100)), kork, typ) & " je Flasche (0,75 l)", ""), True
    PutP ctx, "NEBENABSPRACHEN", Trim$(v.Gets("Nebenabsprachen")), True
    s = Trim$(v.Gets("Sonderwuensche"))
    If Len(Trim$(v.Gets("Dekoration"))) > 0 Then s = s & IIf(Len(s) > 0, "; ", "") & "Dekoration: " & Trim$(v.Gets("Dekoration"))
    If Len(Trim$(v.Gets("Technik"))) > 0 Then s = s & IIf(Len(s) > 0, "; ", "") & "Technik: " & Trim$(v.Gets("Technik"))
    If Len(Trim$(v.Gets("Personalbedarf"))) > 0 Then s = s & IIf(Len(s) > 0, "; ", "") & "Personal: " & Trim$(v.Gets("Personalbedarf"))
    PutP ctx, "SONDERWUENSCHE", s, False, "keine"
    PutP ctx, "ANGEBOT_GUELTIG_BIS", modUtil.FmtDate(v.Item("AngebotGueltigBis")), True
    Set BuildContext = ctx
End Function

' Wertet eine Bedingung aus: "VAR op WERT" mit ; als UND, bei = Alternativen mit |.
Public Function EvalCond(ByVal cond As String, ByVal ctx As clsDict) As Boolean
    Dim parts() As String, i As Long, p As String, op As String, pos As Long, lhs As String, rhs As String, ist As String, o As Variant
    EvalCond = True
    If Len(Trim$(cond)) = 0 Then Exit Function
    parts = Split(cond, ";")
    For i = LBound(parts) To UBound(parts)
        p = Trim$(parts(i))
        If Len(p) > 0 Then
            op = ""
            For Each o In Array(">=", "<=", "<>", ">", "<", "=")
                pos = InStr(p, CStr(o))
                If pos > 0 Then
                    op = CStr(o)
                    Exit For
                End If
            Next o
            If Len(op) = 0 Then
                EvalCond = False
                Exit Function
            End If
            lhs = Trim$(Left$(p, pos - 1))
            rhs = Trim$(Mid$(p, pos + Len(op)))
            ist = ctx.Gets(lhs)
            Select Case op
                Case "=": If Not modUtil.InList(ist, rhs) Then EvalCond = False
                Case "<>": If modUtil.InList(ist, rhs) Then EvalCond = False
                Case ">": If Not (modUtil.ToNum(ist) > modUtil.ToNum(rhs)) Then EvalCond = False
                Case "<": If Not (modUtil.ToNum(ist) < modUtil.ToNum(rhs)) Then EvalCond = False
                Case ">=": If Not (modUtil.ToNum(ist) >= modUtil.ToNum(rhs)) Then EvalCond = False
                Case "<=": If Not (modUtil.ToNum(ist) <= modUtil.ToNum(rhs)) Then EvalCond = False
            End Select
            If Not EvalCond Then Exit Function
        End If
    Next i
End Function

Public Function FillText(ByVal text As String, ByVal ctx As clsDict) As String
    Dim a As Long, b As Long, name As String, res As String, pos As Long
    pos = 1
    Do
        a = InStr(pos, text, "{{")
        If a = 0 Then Exit Do
        b = InStr(a, text, "}}")
        If b = 0 Then Exit Do
        name = Mid$(text, a + 2, b - a - 2)
        res = res & Mid$(text, pos, a - pos)
        If ctx.Has("P_" & name) Then
            res = res & ctx.Gets("P_" & name)
        Else
            res = res & "{{" & name & "}}"
        End If
        pos = b + 2
    Loop
    FillText = res & Mid$(text, pos)
End Function

Private Function ZielgruppeOk(ByVal zg As String, ByVal typ As String) As Boolean
    Select Case UCase$(zg)
        Case "", "ALLE": ZielgruppeOk = True
        Case "B2C": ZielgruppeOk = (typ = "B2C")
        Case "B2B": ZielgruppeOk = (typ <> "B2C")
        Case Else: ZielgruppeOk = (UCase$(zg) = typ)
    End Select
End Function

' Zeilen der Klauselbibliothek, die fuer den Kontext anzuwenden sind (sortiert).
Public Function SelectClauses(ByVal ctx As clsDict) As Collection
    Dim res As Collection, r As Long, n As Long, i As Long, s As Double, eingefuegt As Boolean
    Set res = New Collection
    n = modDB.LastRow("tblKlauseln")
    For r = 2 To n
        If modDB.GetN("tblKlauseln", r, "Aktiv") = 1 Then
            If ZielgruppeOk(modDB.GetS("tblKlauseln", r, "Zielgruppe"), ctx.Gets("KUNDENTYP")) Then
                If EvalCond(modDB.GetS("tblKlauseln", r, "Bedingung"), ctx) Then
                    If Len(modDB.GetS("tblKlauseln", r, "Ausschluss")) = 0 Or Not EvalCond(modDB.GetS("tblKlauseln", r, "Ausschluss"), ctx) Then
                        s = modDB.GetN("tblKlauseln", r, "Sort")
                        eingefuegt = False
                        For i = 1 To res.Count
                            If modDB.GetN("tblKlauseln", CLng(res.Item(i)), "Sort") > s Then
                                res.Add r, , i
                                eingefuegt = True
                                Exit For
                            End If
                        Next i
                        If Not eingefuegt Then res.Add r
                    End If
                End If
            End If
        End If
    Next r
    Set SelectClauses = res
End Function

Private Function Leistungsverzeichnis(ByVal vid As String, ByVal typ As String) As String
    Dim rr As Variant, r As Long, s As String, f As Double, einzel As Double, zeile As Double, t As clsDict, u As Double, v As clsDict
    Set v = modAgreement.GetVorgang(vid)
    f = 1 - v.GetN("RabattProzent") / 100
    s = "Leistung" & vbTab & "Menge" & vbTab & "Einheit" & vbTab & IIf(typ = "B2C", "Einzelpreis inkl. USt", "Einzelpreis netto") & vbTab & IIf(typ = "B2C", "Gesamt inkl. USt", "Gesamt netto")
    For Each rr In modCatalog.Positions(vid)
        r = CLng(rr)
        u = modDB.GetN("tblPositionen", r, "UStSatz")
        einzel = modDB.GetN("tblPositionen", r, "EinzelNetto") * f
        zeile = modUtil.Round2(modDB.GetN("tblPositionen", r, "Menge") * einzel)
        If typ = "B2C" Then
            einzel = einzel * (1 + u / 100)
            zeile = zeile + modUtil.Round2(zeile * u / 100)
        End If
        s = s & vbLf & modDB.GetS("tblPositionen", r, "Bezeichnung")
        If Len(modDB.GetS("tblPositionen", r, "Hinweis")) > 0 Then s = s & " - " & modDB.GetS("tblPositionen", r, "Hinweis")
        s = s & vbTab & modUtil.FmtNum(modDB.GetN("tblPositionen", r, "Menge"), IIf(modDB.GetN("tblPositionen", r, "Menge") = Int(modDB.GetN("tblPositionen", r, "Menge")), 0, 1)) & _
            vbTab & modDB.GetS("tblPositionen", r, "Einheit") & vbTab & modUtil.FmtEuro(einzel) & vbTab & modUtil.FmtEuro(zeile)
    Next rr
    Set t = modCatalog.Totals(vid)
    If v.GetN("RabattProzent") > 0 Then s = s & vbLf & "In den Preisen berücksichtigter Nachlass: " & modUtil.FmtPct(v.GetN("RabattProzent")) & vbTab & vbTab & vbTab & vbTab
    s = s & vbLf & "Summe netto" & vbTab & vbTab & vbTab & vbTab & modUtil.FmtEuro(t.GetN("Netto"))
    s = s & vbLf & "Umsatzsteuer" & vbTab & vbTab & vbTab & vbTab & modUtil.FmtEuro(t.GetN("USt"))
    s = s & vbLf & "Voraussichtliche Gesamtvergütung (brutto)" & vbTab & vbTab & vbTab & vbTab & modUtil.FmtEuro(t.GetN("Brutto"))
    Leistungsverzeichnis = s
End Function

' Erzeugt den vollstaendigen Vertragsinhalt (ohne zu speichern): Collection von clsDict je Klausel.
Public Function GenerateVirtual(ByVal vid As String) As Collection
    Dim res As Collection, ctx As clsDict, rr As Variant, r As Long, d As clsDict, nr As Long, text As String
    Set res = New Collection
    Set ctx = BuildContext(vid)
    For Each rr In SelectClauses(ctx)
        r = CLng(rr)
        nr = nr + 1
        text = modDB.GetS("tblKlauseln", r, "Text")
        If ctx.Gets("KUNDENTYP") = "B2C" And Len(ctx.Gets("P_KUNDE_VERTRETER")) = 0 Then
            text = Replace(text, ", vertreten durch {{KUNDE_VERTRETER}}", "")
        End If
        Set d = New clsDict
        d.Sets "Nr", nr
        d.Sets "KlauselKey", modDB.GetS("tblKlauseln", r, "KlauselKey")
        d.Sets "KlauselVersion", modDB.GetN("tblKlauseln", r, "Version")
        d.Sets "Thema", modDB.GetS("tblKlauseln", r, "Thema")
        d.Sets "Titel", modDB.GetS("tblKlauseln", r, "Titel")
        d.Sets "Text", FillText(text, ctx)
        d.Sets "Individuell", IIf(modDB.GetS("tblKlauseln", r, "Thema") = "Individuelle Nebenabsprachen", 1, 0)
        d.Sets "Rechtsgrundlagen", modDB.GetS("tblKlauseln", r, "Rechtsgrundlagen")
        res.Add d
    Next rr
    Set d = New clsDict
    d.Sets "Nr", 900
    d.Sets "KlauselKey", "ANLAGE_1"
    d.Sets "KlauselVersion", 0
    d.Sets "Thema", "Anlage"
    d.Sets "Titel", "Anlage 1 - Leistungsverzeichnis"
    d.Sets "Text", Leistungsverzeichnis(vid, ctx.Gets("KUNDENTYP"))
    d.Sets "Individuell", 0
    d.Sets "Rechtsgrundlagen", ""
    res.Add d
    Set GenerateVirtual = res
End Function

Private Function ClauseAsText(ByVal d As clsDict) As String
    If d.Gets("KlauselKey") = "ANLAGE_1" Then
        ClauseAsText = d.Gets("Titel") & vbLf & Replace(d.Gets("Text"), vbTab, "   ")
    Else
        ClauseAsText = ChrW$(167) & " " & d.Gets("Nr") & " " & d.Gets("Titel") & vbLf & d.Gets("Text")
    End If
End Function

Public Function VirtualText(ByVal vid As String) As String
    Dim d As Variant, s As String, v As clsDict
    Set v = modAgreement.GetVorgang(vid)
    s = UCase$(modUtil.Nz(v.Gets("Vertragstyp"), "Veranstaltungsvertrag")) & vbLf & "Vorgangsnummer " & vid & vbLf
    For Each d In GenerateVirtual(vid)
        s = s & vbLf & ClauseAsText(d) & vbLf
    Next d
    VirtualText = s
End Function

' ---------------------------------------------------------------- Versionen
Public Function LatestContractId(ByVal vid As String) As Long
    Dim rr As Variant, best As Double
    For Each rr In modDB.RowsWhere("tblVertraege", "VorgangID", vid)
        If modDB.GetN("tblVertraege", CLng(rr), "Version") > best Then
            best = modDB.GetN("tblVertraege", CLng(rr), "Version")
            LatestContractId = CLng(modDB.GetN("tblVertraege", CLng(rr), "ID"))
        End If
    Next rr
End Function

' Juengste unterzeichnete (gesperrte) Version; 0 wenn keine.
Public Function SignedContractId(ByVal vid As String) As Long
    Dim rr As Variant, best As Double
    For Each rr In modDB.RowsWhere("tblVertraege", "VorgangID", vid)
        If modDB.GetN("tblVertraege", CLng(rr), "Gesperrt") = 1 And modDB.GetN("tblVertraege", CLng(rr), "Version") > best Then
            best = modDB.GetN("tblVertraege", CLng(rr), "Version")
            SignedContractId = CLng(modDB.GetN("tblVertraege", CLng(rr), "ID"))
        End If
    Next rr
End Function

Public Function ContractRow(ByVal cid As Long) As Long
    ContractRow = modDB.FindRow("tblVertraege", "ID", cid)
    If ContractRow = 0 Then Err.Raise modUtil.ERR_BASE + 500, "modContract", "Vertragsversion " & cid & " nicht gefunden"
End Function

Public Function GetContract(ByVal cid As Long) As clsDict
    Set GetContract = modDB.ReadRow("tblVertraege", ContractRow(cid))
End Function

Public Function IsLocked(ByVal cid As Long) As Boolean
    IsLocked = (modDB.GetN("tblVertraege", ContractRow(cid), "Gesperrt") = 1)
End Function

Public Sub AssertEditable(ByVal cid As Long)
    If IsLocked(cid) Then
        Err.Raise modUtil.ERR_BASE + 501, "modContract", "Diese Vertragsversion ist unterzeichnet und gesperrt. Änderungen sind nur über einen Nachtrag möglich."
    End If
End Sub

' Gespeicherte Klauseln einer Version (Collection von clsDict, sortiert nach Nr).
Public Function StoredClauses(ByVal cid As Long) As Collection
    Dim res As Collection, rr As Variant, d As clsDict, i As Long, ins As Boolean
    Set res = New Collection
    For Each rr In modDB.RowsWhere("tblVertragsklauseln", "VertragID", cid)
        Set d = modDB.ReadRow("tblVertragsklauseln", CLng(rr))
        ins = False
        For i = 1 To res.Count
            If res.Item(i).GetN("Nr") > d.GetN("Nr") Then
                res.Add d, , i
                ins = True
                Exit For
            End If
        Next i
        If Not ins Then res.Add d
    Next rr
    Set StoredClauses = res
End Function

Private Function FindByKey(ByVal col As Collection, ByVal key As String) As clsDict
    Dim d As Variant
    For Each d In col
        If d.Gets("KlauselKey") = key Then
            Set FindByKey = d
            Exit Function
        End If
    Next d
End Function

' Unterschiede zwischen zwei Klauselmengen: Collection von clsDict (Art, KlauselKey, Titel, Alt, Neu).
Public Function DiffClauses(ByVal alt As Collection, ByVal neu As Collection) As Collection
    Dim res As Collection, d As Variant, o As clsDict, x As clsDict
    Set res = New Collection
    For Each d In neu
        Set o = FindByKey(alt, d.Gets("KlauselKey"))
        If o Is Nothing Then
            Set x = New clsDict
            x.Sets "Art", "NEU": x.Sets "KlauselKey", d.Gets("KlauselKey"): x.Sets "Titel", d.Gets("Titel")
            x.Sets "Alt", "": x.Sets "Neu", d.Gets("Text")
            res.Add x
        ElseIf o.Gets("Text") <> d.Gets("Text") Then
            Set x = New clsDict
            x.Sets "Art", "GEAENDERT": x.Sets "KlauselKey", d.Gets("KlauselKey"): x.Sets "Titel", d.Gets("Titel")
            x.Sets "Alt", o.Gets("Text"): x.Sets "Neu", d.Gets("Text")
            res.Add x
        End If
    Next d
    For Each d In alt
        If FindByKey(neu, d.Gets("KlauselKey")) Is Nothing Then
            Set x = New clsDict
            x.Sets "Art", "ENTFALLEN": x.Sets "KlauselKey", d.Gets("KlauselKey"): x.Sets "Titel", d.Gets("Titel")
            x.Sets "Alt", d.Gets("Text"): x.Sets "Neu", ""
            res.Add x
        End If
    Next d
    Set DiffClauses = res
End Function

Public Function DiffVersions(ByVal cidAlt As Long, ByVal cidNeu As Long) As Collection
    Set DiffVersions = DiffClauses(StoredClauses(cidAlt), StoredClauses(cidNeu))
End Function

Public Function DiffAsText(ByVal diff As Collection) As String
    Dim d As Variant, s As String
    If diff.Count = 0 Then
        DiffAsText = "Keine inhaltlichen Unterschiede."
        Exit Function
    End If
    For Each d In diff
        Select Case d.Gets("Art")
            Case "NEU": s = s & "NEU AUFGENOMMEN: " & d.Gets("Titel") & vbLf & Replace(d.Gets("Neu"), vbTab, "   ") & vbLf & vbLf
            Case "ENTFALLEN": s = s & "ENTFALLEN: " & d.Gets("Titel") & vbLf & vbLf
            Case Else: s = s & "GEÄNDERT: " & d.Gets("Titel") & vbLf & "--- bisher:" & vbLf & Replace(d.Gets("Alt"), vbTab, "   ") & vbLf & _
                        "+++ neu:" & vbLf & Replace(d.Gets("Neu"), vbTab, "   ") & vbLf & vbLf
        End Select
    Next d
    DiffAsText = s
End Function

' Welche Vertragsbestandteile muessen nach Aenderungen der Absprache angepasst werden?
' Vergleicht die juengste gespeicherte Version mit dem aktuellen Stand des Vorgangs.
Public Function ChangeImpact(ByVal vid As String) As Collection
    Dim cid As Long
    cid = LatestContractId(vid)
    If cid = 0 Then
        Set ChangeImpact = New Collection
    Else
        Set ChangeImpact = DiffClauses(StoredClauses(cid), GenerateVirtual(vid))
    End If
End Function

Public Function ChangeImpactText(ByVal vid As String) As String
    Dim d As Variant, s As String
    For Each d In ChangeImpact(vid)
        s = s & "- " & d.Gets("Titel") & " (" & LCase$(d.Gets("Art")) & ")" & vbLf
    Next d
    ChangeImpactText = s
End Function

' Volltext einer gespeicherten Version (bei Nachtraegen: nur die Aenderungen gegenueber der Basis).
Public Function ContractText(ByVal cid As Long) As String
    Dim c As clsDict, d As Variant, s As String, v As clsDict, basis As clsDict, diff As Collection, n As Long
    Set c = GetContract(cid)
    Set v = modAgreement.GetVorgang(c.Gets("VorgangID"))
    If c.Gets("Art") = "Nachtrag" Then
        Set basis = GetContract(CLng(c.GetN("BasisVertragID")))
        s = "NACHTRAG (VERSION " & c.Gets("Version") & ") ZUM " & UCase$(modUtil.Nz(v.Gets("Vertragstyp"), "Vertrag")) & vbLf & _
            "Vorgangsnummer " & c.Gets("VorgangID") & vbLf & vbLf & _
            "Die Parteien ändern den unter der vorgenannten Vorgangsnummer geschlossenen Vertrag in der Fassung der Version " & basis.Gets("Version") & _
            " (unterzeichnet am " & Left$(basis.Gets("AbgeschlossenAm"), 10) & ") wie folgt:" & vbLf
        Set diff = DiffVersions(CLng(c.GetN("BasisVertragID")), cid)
        For Each d In diff
            n = n + 1
            Select Case d.Gets("Art")
                Case "NEU": s = s & vbLf & n & ". Die Regelung »" & d.Gets("Titel") & "« wird neu aufgenommen:" & vbLf & Replace(d.Gets("Neu"), vbTab, "   ") & vbLf
                Case "ENTFALLEN": s = s & vbLf & n & ". Die Regelung »" & d.Gets("Titel") & "« entfällt." & vbLf
                Case Else: s = s & vbLf & n & ". Die Regelung »" & d.Gets("Titel") & "« wird wie folgt neu gefasst:" & vbLf & Replace(d.Gets("Neu"), vbTab, "   ") & vbLf
            End Select
        Next d
        s = s & vbLf & (n + 1) & ". Im Übrigen bleibt der Vertrag unverändert bestehen. Dieser Nachtrag wird mit Unterzeichnung durch beide Parteien wirksam." & vbLf
    Else
        s = UCase$(modUtil.Nz(v.Gets("Vertragstyp"), "Veranstaltungsvertrag")) & vbLf & "Vorgangsnummer " & c.Gets("VorgangID") & " - Version " & c.Gets("Version") & vbLf
        For Each d In StoredClauses(cid)
            s = s & vbLf & ClauseAsText(d) & vbLf
        Next d
    End If
    ContractText = s
End Function

' Erstellt eine neue Vertragsversion (Entwurf) bzw. - nach Unterzeichnung - einen Nachtrag.
' Liefert die ID der Version. Ist der Inhalt gegenueber der juengsten Version unveraendert, wird diese zurueckgegeben.
Public Function CreateDraft(ByVal vid As String) As Long
    Dim neu As Collection, latest As Long, signed As Long, c As clsDict, d As Variant, x As clsDict, version As Long, k As clsDict
    modSecurity.Require "VERTRAG_ERSTELLEN"
    Set neu = GenerateVirtual(vid)
    latest = LatestContractId(vid)
    signed = SignedContractId(vid)
    If latest > 0 Then
        If DiffClauses(StoredClauses(latest), neu).Count = 0 Then
            If signed = latest Then Err.Raise modUtil.ERR_BASE + 502, "modContract", "Keine vertragsrelevante Änderung gegenüber dem unterzeichneten Vertrag - ein Nachtrag ist nicht erforderlich."
            CreateDraft = latest
            Exit Function
        End If
        version = CLng(modDB.GetN("tblVertraege", ContractRow(latest), "Version"))
    End If
    Set k = modAgreement.KundeOf(vid)
    Set c = New clsDict
    c.Sets "ID", modDB.NextId("tblVertraege")
    c.Sets "VorgangID", vid
    c.Sets "Version", version + 1
    c.Sets "Art", IIf(signed > 0, "Nachtrag", "Vertrag")
    c.Sets "Status", "Entwurf"
    c.Sets "ErstelltAm", Date
    c.Sets "ErstelltVon", modSecurity.UserName
    c.Sets "Gesperrt", 0
    c.Sets "Bestaetigt", 0
    c.Sets "BasisVertragID", signed
    c.Sets "Kundentyp", modUtil.Nz(k.Gets("Typ"), "B2C")
    c.Sets "Signaturart", modDB.Cfg("SIGNATUR_STUFE")
    modDB.Insert "tblVertraege", c
    CreateDraft = CLng(c.GetN("ID"))
    For Each d In neu
        Set x = New clsDict
        x.Sets "ID", modDB.NextId("tblVertragsklauseln")
        x.Sets "VertragID", CreateDraft
        x.Sets "Nr", d.GetN("Nr")
        x.Sets "KlauselKey", d.Gets("KlauselKey")
        x.Sets "KlauselVersion", d.GetN("KlauselVersion")
        x.Sets "Thema", d.Gets("Thema")
        x.Sets "Titel", d.Gets("Titel")
        x.Sets "Text", d.Gets("Text")
        x.Sets "Individuell", d.GetN("Individuell")
        x.Sets "Rechtsgrundlagen", d.Gets("Rechtsgrundlagen")
        modDB.Insert "tblVertragsklauseln", x
    Next d
    modDB.SetV "tblVertraege", ContractRow(CreateDraft), "TextHash", modSHA256.HashText(ContractText(CreateDraft))
    If signed = 0 Then modAgreement.SetStatus vid, "Vertragsentwurf"
    modAgreement.AddJournal vid, IIf(signed > 0, "Nachtrag", "Vertragsentwurf"), IIf(signed > 0, "Nachtrag", "Vertragsentwurf") & " Version " & (version + 1) & " erstellt", _
        "Text-Prüfwert (SHA-256): " & modDB.GetS("tblVertraege", ContractRow(CreateDraft), "TextHash"), 0
    modAudit.LogEvent "VERTRAG_VERSION", "Vertrag", CStr(CreateDraft), vid & " v" & (version + 1) & " " & c.Gets("Art")
End Function

' Freigabe nach Pruefung. Voraussetzungen abhaengig vom Pruefergebnis und den Richtlinien.
Public Sub Approve(ByVal cid As Long, Optional ByVal hinweis As String = "")
    Dim worst As String, vid As String, r As Long
    AssertEditable cid
    r = ContractRow(cid)
    vid = modDB.GetS("tblVertraege", r, "VorgangID")
    If Not modLegalCheck.HasRun(cid) Then Err.Raise modUtil.ERR_BASE + 510, "modContract", "Die Vertragsprüfung wurde für diese Version noch nicht durchgeführt."
    worst = modLegalCheck.WorstLevel(cid)
    Select Case worst
        Case "ROT"
            modSecurity.Require "FREIGABE_ROT"
            If Len(Trim$(hinweis)) < 10 Then Err.Raise modUtil.ERR_BASE + 511, "modContract", "Freigabe trotz roter Prüfergebnisse erfordert eine dokumentierte Begründung (z. B. anwaltliche Freigabe)."
        Case "ORANGE"
            modSecurity.Require "FREIGABE_RISIKO"
        Case Else
            modSecurity.Require "FREIGABE_STANDARD"
    End Select
    If modPolicy.HasBlocker(vid) Then
        modSecurity.Require "FREIGABE_RISIKO"
        If Len(Trim$(hinweis)) < 10 Then Err.Raise modUtil.ERR_BASE + 512, "modContract", "Es bestehen Verstöße gegen Unternehmensrichtlinien. Freigabe nur durch die Geschäftsführung mit dokumentierter Begründung." & vbLf & modPolicy.AsText(vid)
    End If
    modDB.SetV "tblVertraege", r, "Status", "Freigegeben"
    modDB.SetV "tblVertraege", r, "FreigabeVon", modSecurity.UserName
    modDB.SetV "tblVertraege", r, "FreigabeAm", Date
    modDB.SetV "tblVertraege", r, "FreigabeHinweis", "Prüfergebnis " & worst & ". " & hinweis
    If SignedContractId(vid) = 0 Then modAgreement.SetStatus vid, "Freigegeben"
    modAudit.LogEvent "VERTRAG_FREIGABE", "Vertrag", CStr(cid), "Prüfergebnis " & worst & "; " & hinweis
End Sub

Public Sub SetBestaetigt(ByVal cid As Long, ByVal wert As Boolean)
    AssertEditable cid
    modDB.SetV "tblVertraege", ContractRow(cid), "Bestaetigt", IIf(wert, 1, 0)
    If wert Then modAudit.LogEvent "VERTRAGSINHALT_BESTAETIGT", "Vertrag", CStr(cid), "Ausdrückliche Bestätigung des Vertragsinhalts durch den Auftraggeber"
End Sub

' Schliesst die Version nach Unterzeichnung ab: Sperre, Hash, Status, Anzahlungsanforderung.
Public Sub MarkSigned(ByVal cid As Long, ByVal pdfPfad As String, ByVal pdfHash As String)
    Dim r As Long, vid As String, ctx As clsDict, v As clsDict, zeit As String
    AssertEditable cid
    r = ContractRow(cid)
    vid = modDB.GetS("tblVertraege", r, "VorgangID")
    If Not modUtil.InList(modDB.GetS("tblVertraege", r, "Status"), "Freigegeben|Versendet") Then
        Err.Raise modUtil.ERR_BASE + 520, "modContract", "Nur freigegebene Vertragsversionen können unterzeichnet werden."
    End If
    If modDB.GetN("tblVertraege", r, "Bestaetigt") <> 1 Then Err.Raise modUtil.ERR_BASE + 521, "modContract", "Die ausdrückliche Bestätigung des Vertragsinhalts fehlt."
    If Len(modDB.GetS("tblVertraege", r, "SigKundeAm")) = 0 Or Len(modDB.GetS("tblVertraege", r, "SigFirmaAm")) = 0 Then
        Err.Raise modUtil.ERR_BASE + 522, "modContract", "Es fehlen Unterschriften (Auftraggeber und Unternehmensvertreter erforderlich)."
    End If
    zeit = modUtil.IsoStamp(Now)
    modDB.SetV "tblVertraege", r, "PdfPfad", pdfPfad
    modDB.SetV "tblVertraege", r, "PdfHash", pdfHash
    modDB.SetV "tblVertraege", r, "AbgeschlossenAm", zeit
    modDB.SetV "tblVertraege", r, "Status", "Unterzeichnet"
    modDB.SetV "tblVertraege", r, "Gesperrt", 1
    modAgreement.SetStatus vid, "Unterzeichnet"
    modAgreement.AddJournal vid, "Unterschrift", modDB.GetS("tblVertraege", r, "Art") & " Version " & modDB.GetS("tblVertraege", r, "Version") & " unterzeichnet", _
        "Auftraggeber: " & modDB.GetS("tblVertraege", r, "SigKundeName") & " am " & modDB.GetS("tblVertraege", r, "SigKundeAm") & vbLf & _
        "Unternehmen: " & modDB.GetS("tblVertraege", r, "SigFirmaName") & " am " & modDB.GetS("tblVertraege", r, "SigFirmaAm") & vbLf & _
        "Signaturart: einfache elektronische Signatur (Touchscreen)" & vbLf & "PDF-Prüfwert (SHA-256): " & pdfHash, 0
    modAudit.LogEvent "VERTRAG_UNTERZEICHNET", "Vertrag", CStr(cid), "TextHash " & modDB.GetS("tblVertraege", r, "TextHash") & "; PdfHash " & pdfHash
    ' Anzahlungsanforderung (nur beim Hauptvertrag)
    If modDB.GetS("tblVertraege", r, "Art") = "Vertrag" Then
        Set ctx = BuildContext(vid)
        Set v = modAgreement.GetVorgang(vid)
        If ctx.GetN("ANZAHLUNG_BETRAG_NUM") > 0 Then modAgreement.AddZahlung vid, "Anzahlung", ctx.GetN("ANZAHLUNG_BETRAG_NUM"), v.Item("AnzahlungFaellig")
    End If
End Sub

' Prueft die Unversehrtheit einer abgeschlossenen Version (Text und PDF) gegen die gespeicherten Referenzwerte.
Public Function VerifyIntegrity(ByVal cid As Long) As String
    Dim r As Long, s As String, h As String
    r = ContractRow(cid)
    If modSHA256.HashText(ContractText(cid)) = modDB.GetS("tblVertraege", r, "TextHash") Then
        s = "Vertragstext: unverändert (Prüfwert stimmt überein)."
    Else
        s = "ACHTUNG: Der gespeicherte Vertragstext weicht vom Referenzprüfwert ab!"
    End If
    If Len(modDB.GetS("tblVertraege", r, "PdfPfad")) > 0 Then
        h = modSHA256.HashFile(modDB.GetS("tblVertraege", r, "PdfPfad"))
        If Len(h) = 0 Then
            s = s & vbLf & "PDF-Datei nicht gefunden: " & modDB.GetS("tblVertraege", r, "PdfPfad")
        ElseIf h = modDB.GetS("tblVertraege", r, "PdfHash") Then
            s = s & vbLf & "PDF-Datei: unverändert (SHA-256 stimmt überein)."
        Else
            s = s & vbLf & "ACHTUNG: Die PDF-Datei wurde nach Vertragsabschluss verändert (SHA-256 weicht ab)!"
        End If
    End If
    VerifyIntegrity = s
End Function

' Neue Version einer Bibliotheksklausel (bisherige Version wird deaktiviert, nicht ueberschrieben).
Public Function NewClauseVersion(ByVal d As clsDict) As Long
    Dim r As Long, n As Long, version As Double
    modSecurity.Require "KLAUSELN_PFLEGEN"
    If Len(d.Gets("KlauselKey")) = 0 Or Len(d.Gets("Text")) = 0 Then Err.Raise modUtil.ERR_BASE + 530, "modContract", "KlauselKey und Text sind erforderlich."
    n = modDB.LastRow("tblKlauseln")
    For r = 2 To n
        If StrComp(modDB.GetS("tblKlauseln", r, "KlauselKey"), d.Gets("KlauselKey"), vbTextCompare) = 0 Then
            If modDB.GetN("tblKlauseln", r, "Version") > version Then version = modDB.GetN("tblKlauseln", r, "Version")
            modDB.SetV "tblKlauseln", r, "Aktiv", 0
        End If
    Next r
    d.Sets "ID", modDB.NextId("tblKlauseln")
    d.Sets "Version", version + 1
    d.Sets "Aktiv", 1
    d.Sets "GueltigAb", Date
    d.Sets "GeaendertVon", modSecurity.UserName
    d.Sets "Pruefstatus", "ENTWURF_UNGEPRUEFT"
    modDB.Insert "tblKlauseln", d
    NewClauseVersion = CLng(d.GetN("ID"))
    modAudit.LogEvent "KLAUSEL_VERSION", "Klausel", d.Gets("KlauselKey"), "Version " & (version + 1)
End Function
