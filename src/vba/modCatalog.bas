Option Explicit
' Catalog Engine: Leistungskatalog, Positionen eines Vorgangs, Kombinations- und Ausschlussregeln, Summen.

Public Const KAT_FB As String = "Speisen|Getränkepauschalen|Tagungspauschalen|Veranstaltungspauschalen"
Public Const KAT_RAUM As String = "Raummieten|Exklusive Raumnutzung"
Public Const KAT_PAUSCHALE As String = "Tagungspauschalen|Veranstaltungspauschalen"
Public Const KATEGORIEN As String = "Raummieten|Exklusive Raumnutzung|Mindestumsätze|Tagungspauschalen|Veranstaltungspauschalen|Speisen|Getränkepauschalen|Servicepersonal|Küchenpersonal|Technik|Reinigung|Dekoration|Aufbau und Abbau|Verlängerungsstunden|Sonderöffnungszeiten|Fremdleistungen|Individuelle Zusatzleistungen"

Public Function GetItem(ByVal id As Long) As clsDict
    Dim r As Long
    r = modDB.FindRow("tblKatalog", "ID", id)
    If r = 0 Then Err.Raise modUtil.ERR_BASE + 300, "modCatalog", "Leistung " & id & " nicht im Katalog"
    Set GetItem = modDB.ReadRow("tblKatalog", r)
End Function

' Speichert eine Katalogleistung (neu oder bestehend); berechnet den Bruttopreis und prueft die Mindestmarge.
' Rueckgabe: Warnhinweis oder leere Zeichenkette.
Public Function SaveItem(ByVal d As clsDict) As String
    Dim r As Long, marge As Double
    If Len(d.Gets("Bezeichnung")) = 0 Then Err.Raise modUtil.ERR_BASE + 301, "modCatalog", "Bezeichnung fehlt"
    If Not modUtil.InList(d.Gets("Kategorie"), KATEGORIEN) Then Err.Raise modUtil.ERR_BASE + 302, "modCatalog", "Unbekannte Kategorie: " & d.Gets("Kategorie")
    d.Sets "BruttoVK", modUtil.Round2(d.GetN("NettoVK") * (1 + d.GetN("UStSatz") / 100))
    If Len(d.Gets("Einheit")) = 0 Then d.Sets "Einheit", "Pauschal"
    If d.GetN("Mindestmenge") <= 0 Then d.Sets "Mindestmenge", 1
    If d.GetN("NettoVK") > 0 Then
        marge = (d.GetN("NettoVK") - d.GetN("Selbstkosten")) / d.GetN("NettoVK") * 100
        If marge < d.GetN("Mindestmarge") - 0.005 Then
            SaveItem = "Marge " & modUtil.FmtPct(marge) & " unterschreitet die Mindestmarge von " & modUtil.FmtPct(d.GetN("Mindestmarge")) & "."
        End If
    End If
    If Len(d.Gets("ID")) = 0 Or d.GetN("ID") = 0 Then
        d.Sets "ID", modDB.NextId("tblKatalog")
        If Len(d.Gets("Aktiv")) = 0 Then d.Sets "Aktiv", 1
        modDB.Insert "tblKatalog", d
        modAudit.LogEvent "KATALOG_NEU", "Leistung", d.Gets("ID"), d.Gets("Bezeichnung")
    Else
        r = modDB.FindRow("tblKatalog", "ID", d.Gets("ID"))
        If r = 0 Then Err.Raise modUtil.ERR_BASE + 300, "modCatalog", "Leistung nicht gefunden"
        modDB.WriteRow "tblKatalog", r, d
        modAudit.LogEvent "KATALOG_GEAENDERT", "Leistung", d.Gets("ID"), d.Gets("Bezeichnung") & " netto " & modUtil.FmtEuro(d.GetN("NettoVK"))
    End If
End Function

' Zeilennummern aktiver Katalogleistungen, gefiltert nach Kategorie ("" = alle), Suchtext und Schnellwahl.
Public Function CatalogRows(ByVal kategorie As String, Optional ByVal suche As String = "", Optional ByVal nurSchnellwahl As Boolean = False) As Collection
    Dim res As Collection, r As Long, n As Long, ok As Boolean
    Set res = New Collection
    n = modDB.LastRow("tblKatalog")
    For r = 2 To n
        ok = (modDB.GetN("tblKatalog", r, "Aktiv") = 1)
        If ok And Len(kategorie) > 0 Then ok = (modDB.GetS("tblKatalog", r, "Kategorie") = kategorie)
        If ok And nurSchnellwahl Then ok = (modDB.GetN("tblKatalog", r, "Schnellwahl") = 1)
        If ok And Len(suche) > 0 Then
            ok = InStr(1, modDB.GetS("tblKatalog", r, "Bezeichnung") & " " & modDB.GetS("tblKatalog", r, "Beschreibung") & " " & _
                       modDB.GetS("tblKatalog", r, "Kategorie"), suche, vbTextCompare) > 0
        End If
        If ok Then res.Add r
    Next r
    Set CatalogRows = res
End Function

Public Function Positions(ByVal vid As String) As Collection
    Set Positions = modDB.RowsWhere("tblPositionen", "VorgangID", vid)
End Function

Private Function HasLeistung(ByVal vid As String, ByVal ids As String) As Boolean
    Dim rr As Variant
    For Each rr In Positions(vid)
        If modUtil.InList(CStr(CLng(modDB.GetN("tblPositionen", CLng(rr), "LeistungID"))), Replace(ids, ",", "|")) Then
            HasLeistung = True
            Exit Function
        End If
    Next rr
End Function

Private Function DefaultMenge(ByVal it As clsDict, ByVal v As clsDict) As Double
    Dim m As Double
    Select Case it.Gets("Einheit")
        Case "Person": m = v.GetN("Personen")
        Case "Stunde": m = modUtil.Ceil(modUtil.DauerStd(v.Gets("Beginn"), v.Gets("Ende")))
        Case Else: m = 1
    End Select
    If modUtil.InList(it.Gets("Kategorie"), "Verlängerungsstunden|Sonderöffnungszeiten") Then m = 1
    If m < it.GetN("Mindestmenge") Then m = it.GetN("Mindestmenge")
    If m <= 0 Then m = 1
    DefaultMenge = m
End Function

' Fuegt eine Katalogleistung zum Vorgang hinzu (menge = 0: Standardmenge).
' Rueckgabe: Hinweistext (leer = ohne Auffaelligkeit). Ausschlussregeln fuehren zu einem Fehler.
Public Function AddPosition(ByVal vid As String, ByVal leistungId As Long, Optional ByVal menge As Double = 0) As String
    Dim it As clsDict, v As clsDict, d As clsDict, rr As Variant, r As Long, hinweis As String
    Set it = GetItem(leistungId)
    Set v = modAgreement.GetVorgang(vid)
    ' Ausschlussregeln (beidseitig)
    If Len(it.Gets("Ausschlussregeln")) > 0 Then
        If HasLeistung(vid, it.Gets("Ausschlussregeln")) Then
            Err.Raise modUtil.ERR_BASE + 310, "modCatalog", "»" & it.Gets("Bezeichnung") & "« kann nicht mit einer bereits gewählten Leistung kombiniert werden (Ausschlussregel)."
        End If
    End If
    For Each rr In Positions(vid)
        r = modDB.FindRow("tblKatalog", "ID", modDB.GetN("tblPositionen", CLng(rr), "LeistungID"))
        If r > 0 Then
            If modUtil.InList(CStr(leistungId), Replace(modDB.GetS("tblKatalog", r, "Ausschlussregeln"), ",", "|")) Then
                Err.Raise modUtil.ERR_BASE + 310, "modCatalog", "»" & it.Gets("Bezeichnung") & "« ist durch »" & modDB.GetS("tblKatalog", r, "Bezeichnung") & "« ausgeschlossen."
            End If
        End If
    Next rr
    ' Mindestumsatz ist keine Rechnungsposition, sondern eine Vertragsbedingung
    If it.Gets("Kategorie") = "Mindestumsätze" Then
        v.Sets "Mindestumsatz", it.GetN("NettoVK")
        modAgreement.SaveVorgang v
        AddPosition = "Mindestumsatz " & modUtil.FmtEuro(it.GetN("NettoVK")) & " netto wurde als Vertragsbedingung übernommen."
        Exit Function
    End If
    If menge <= 0 Then menge = DefaultMenge(it, v)
    If menge < it.GetN("Mindestmenge") Then
        hinweis = "Mindestmenge " & it.GetN("Mindestmenge") & " " & it.Gets("Einheit") & " - Menge wurde angehoben. "
        menge = it.GetN("Mindestmenge")
    End If
    ' bereits vorhanden -> Menge erhoehen (nur bei Stueck-/Stundenleistungen)
    For Each rr In Positions(vid)
        If CLng(modDB.GetN("tblPositionen", CLng(rr), "LeistungID")) = leistungId Then
            If modUtil.InList(it.Gets("Einheit"), "Stück|Stunde|Flasche") Then
                modDB.SetV "tblPositionen", CLng(rr), "Menge", modDB.GetN("tblPositionen", CLng(rr), "Menge") + 1
                AddPosition = hinweis
            Else
                AddPosition = "»" & it.Gets("Bezeichnung") & "« ist bereits ausgewählt."
            End If
            Exit Function
        End If
    Next rr
    If Len(it.Gets("Kombinationsregeln")) > 0 Then
        If Not HasLeistung(vid, it.Gets("Kombinationsregeln")) Then
            hinweis = hinweis & "Diese Leistung setzt eine weitere Leistung voraus (Kombinationsregel) - bitte ergänzen. "
        End If
    End If
    Set d = New clsDict
    d.Sets "ID", modDB.NextId("tblPositionen")
    d.Sets "VorgangID", vid
    d.Sets "LeistungID", leistungId
    d.Sets "Kategorie", it.Gets("Kategorie")
    d.Sets "Bezeichnung", it.Gets("Bezeichnung")
    d.Sets "Menge", menge
    d.Sets "Einheit", it.Gets("Einheit")
    d.Sets "EinzelNetto", it.GetN("NettoVK")
    d.Sets "UStSatz", it.GetN("UStSatz")
    d.Sets "SelbstkostenEinheit", it.GetN("Selbstkosten")
    d.Sets "Hinweis", it.Gets("Beschreibung")
    modDB.Insert "tblPositionen", d
    modAudit.LogEvent "POSITION_NEU", "Vorgang", vid, it.Gets("Bezeichnung") & " x " & menge
    AddPosition = hinweis
End Function

' Individuelle Position (z. B. kalkulierte Raummiete). Ersetzt eine vorhandene individuelle Position derselben Kategorie.
Public Sub SetIndividuellePosition(ByVal vid As String, ByVal kategorie As String, ByVal bezeichnung As String, _
                                   ByVal netto As Double, ByVal ust As Double, Optional ByVal menge As Double = 1, _
                                   Optional ByVal einheit As String = "Pauschal", Optional ByVal kosten As Double = 0)
    Dim rr As Variant, d As clsDict, ziel As Long
    For Each rr In Positions(vid)
        If modDB.GetS("tblPositionen", CLng(rr), "Kategorie") = kategorie And modDB.GetN("tblPositionen", CLng(rr), "LeistungID") = 0 Then ziel = CLng(rr)
    Next rr
    If netto <= 0 Then
        If ziel > 0 Then modDB.DeleteRow "tblPositionen", ziel
        Exit Sub
    End If
    Set d = New clsDict
    d.Sets "VorgangID", vid
    d.Sets "LeistungID", 0
    d.Sets "Kategorie", kategorie
    d.Sets "Bezeichnung", bezeichnung
    d.Sets "Menge", menge
    d.Sets "Einheit", einheit
    d.Sets "EinzelNetto", netto
    d.Sets "UStSatz", ust
    d.Sets "SelbstkostenEinheit", kosten
    If ziel > 0 Then
        modDB.WriteRow "tblPositionen", ziel, d
    Else
        d.Sets "ID", modDB.NextId("tblPositionen")
        modDB.Insert "tblPositionen", d
    End If
    modAudit.LogEvent "POSITION_INDIVIDUELL", "Vorgang", vid, bezeichnung & " " & modUtil.FmtEuro(netto)
End Sub

Public Sub SetMenge(ByVal posId As Long, ByVal menge As Double)
    Dim r As Long, kr As Long, minM As Double
    r = modDB.FindRow("tblPositionen", "ID", posId)
    If r = 0 Then Exit Sub
    If menge <= 0 Then
        RemovePosition posId
        Exit Sub
    End If
    kr = modDB.FindRow("tblKatalog", "ID", modDB.GetN("tblPositionen", r, "LeistungID"))
    If kr > 0 Then minM = modDB.GetN("tblKatalog", kr, "Mindestmenge")
    If menge < minM Then menge = minM
    modDB.SetV "tblPositionen", r, "Menge", menge
End Sub

Public Sub RemovePosition(ByVal posId As Long)
    Dim r As Long
    r = modDB.FindRow("tblPositionen", "ID", posId)
    If r = 0 Then Exit Sub
    modAudit.LogEvent "POSITION_ENTFERNT", "Vorgang", modDB.GetS("tblPositionen", r, "VorgangID"), modDB.GetS("tblPositionen", r, "Bezeichnung")
    modDB.DeleteRow "tblPositionen", r
End Sub

' Gleicht personenbezogene Mengen an eine geaenderte Personenzahl an.
Public Sub SyncPersonen(ByVal vid As String, ByVal personen As Double)
    Dim rr As Variant
    If personen <= 0 Then Exit Sub
    For Each rr In Positions(vid)
        If modDB.GetS("tblPositionen", CLng(rr), "Einheit") = "Person" Then SetMenge CLng(modDB.GetN("tblPositionen", CLng(rr), "ID")), personen
    Next rr
End Sub

' Summen des Vorgangs (Rabatt bereits beruecksichtigt).
Public Function Totals(ByVal vid As String) As clsDict
    Dim t As clsDict, rr As Variant, r As Long, f As Double, netto As Double, ust As Double, kat As String, zeile As Double
    Dim sN As Double, sU As Double, sFB As Double, sFBb As Double, sRaum As Double, sRaumB As Double, sK As Double, sKFB As Double
    Dim ppN As Double, ppB As Double, sSonder As Double, sVerl As Double, cnt As Long
    Set t = New clsDict
    f = 1 - modUtil.ToNum(modDB.Lookup("tblVorgaenge", "ID", vid, "RabattProzent")) / 100
    If f < 0 Then f = 0
    For Each rr In Positions(vid)
        r = CLng(rr)
        kat = modDB.GetS("tblPositionen", r, "Kategorie")
        zeile = modUtil.Round2(modDB.GetN("tblPositionen", r, "Menge") * modDB.GetN("tblPositionen", r, "EinzelNetto") * f)
        ust = modUtil.Round2(zeile * modDB.GetN("tblPositionen", r, "UStSatz") / 100)
        sN = sN + zeile
        sU = sU + ust
        sK = sK + modDB.GetN("tblPositionen", r, "Menge") * modDB.GetN("tblPositionen", r, "SelbstkostenEinheit")
        If modUtil.InList(kat, KAT_FB) Then
            sFB = sFB + zeile
            sFBb = sFBb + zeile + ust
            sKFB = sKFB + modDB.GetN("tblPositionen", r, "Menge") * modDB.GetN("tblPositionen", r, "SelbstkostenEinheit")
        End If
        If modUtil.InList(kat, KAT_RAUM) Then
            sRaum = sRaum + zeile
            sRaumB = sRaumB + zeile + ust
        End If
        If kat = "Sonderöffnungszeiten" Then sSonder = sSonder + zeile
        If kat = "Verlängerungsstunden" Then sVerl = sVerl + zeile
        If modUtil.InList(kat, KAT_PAUSCHALE) And modDB.GetS("tblPositionen", r, "Einheit") = "Person" And ppN = 0 Then
            ppN = modDB.GetN("tblPositionen", r, "EinzelNetto") * f
            ppB = modUtil.Round2(ppN * (1 + modDB.GetN("tblPositionen", r, "UStSatz") / 100))
        End If
        cnt = cnt + 1
    Next rr
    t.Sets "Netto", modUtil.Round2(sN)
    t.Sets "USt", modUtil.Round2(sU)
    t.Sets "Brutto", modUtil.Round2(sN + sU)
    t.Sets "NettoFB", modUtil.Round2(sFB)
    t.Sets "BruttoFB", modUtil.Round2(sFBb)
    t.Sets "NettoRaum", modUtil.Round2(sRaum)
    t.Sets "BruttoRaum", modUtil.Round2(sRaumB)
    t.Sets "NettoSonder", modUtil.Round2(sSonder)
    t.Sets "NettoVerlaengerung", modUtil.Round2(sVerl)
    t.Sets "Kosten", modUtil.Round2(sK)
    t.Sets "KostenFB", modUtil.Round2(sKFB)
    t.Sets "PauschalePPNetto", modUtil.Round2(ppN)
    t.Sets "PauschalePPBrutto", ppB
    t.Sets "Anzahl", cnt
    Set Totals = t
End Function

' Klausel-Themen, die durch die gewaehlten Leistungen automatisch in den Vertrag aufgenommen werden.
Public Function ForcedThemes(ByVal vid As String) As String
    Dim rr As Variant, kr As Long, s As String, p As Variant
    For Each rr In Positions(vid)
        kr = modDB.FindRow("tblKatalog", "ID", modDB.GetN("tblPositionen", CLng(rr), "LeistungID"))
        If kr > 0 Then
            For Each p In Split(modDB.GetS("tblKatalog", kr, "Klauseln"), ";")
                If Len(Trim$(CStr(p))) > 0 Then
                    If Not modUtil.InList(Trim$(CStr(p)), s) Then s = s & IIf(Len(s) > 0, "|", "") & Trim$(CStr(p))
                End If
            Next p
        End If
    Next rr
    ForcedThemes = s
End Function

Public Function HasKategorie(ByVal vid As String, ByVal kategorie As String) As Boolean
    Dim rr As Variant
    For Each rr In Positions(vid)
        If modDB.GetS("tblPositionen", CLng(rr), "Kategorie") = kategorie Then
            HasKategorie = True
            Exit Function
        End If
    Next rr
End Function
