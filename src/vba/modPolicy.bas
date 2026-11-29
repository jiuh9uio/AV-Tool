Option Explicit
' Unternehmensspezifische Vertragsrichtlinien: Pruefung eines Vorgangs gegen tblConfig (Gruppe Richtlinie).

Private Sub AddV(ByVal res As Collection, ByVal regel As String, ByVal stufe As String, ByVal text As String)
    Dim d As clsDict
    Set d = New clsDict
    d.Sets "Regel", regel
    d.Sets "Stufe", stufe          ' BLOCK = verhindert Freigabe, WARN = Hinweis
    d.Sets "Text", text
    res.Add d
End Sub

Public Function Check(ByVal vid As String) As Collection
    Dim res As Collection, v As clsDict, k As clsDict, t As clsDict, c As clsDict, typ As String, ziel As Double
    Set res = New Collection
    Set v = modAgreement.GetVorgang(vid)
    Set k = modAgreement.KundeOf(vid)
    Set t = modCatalog.Totals(vid)
    Set c = modPricing.Calculate(vid)
    typ = k.Gets("Typ")
    If Len(typ) = 0 Then typ = "B2C"

    If v.GetN("Personen") >= modDB.CfgN("POL_VERTRAGSPFLICHT_AB_PERSONEN") And modContract.SignedContractId(vid) = 0 Then
        AddV res, "VERTRAGSPFLICHT", "WARN", "Ab " & modDB.CfgN("POL_VERTRAGSPFLICHT_AB_PERSONEN") & " Personen ist ein unterzeichneter Vertrag verpflichtend."
    End If
    If v.GetN("Exklusiv") = 1 And v.GetN("Mindestumsatz") < modDB.CfgN("POL_MINDESTUMSATZ_EXKLUSIV") Then
        AddV res, "MINDESTUMSATZ_EXKLUSIV", "BLOCK", "Exklusive Raumnutzung erfordert einen Mindestumsatz von mindestens " & _
            modUtil.FmtEuro(modDB.CfgN("POL_MINDESTUMSATZ_EXKLUSIV")) & " netto (vereinbart: " & modUtil.FmtEuro(v.GetN("Mindestumsatz")) & ")."
    End If
    If (v.GetN("Personen") >= modDB.CfgN("POL_ANZAHLUNG_PFLICHT_AB_PERSONEN") Or t.GetN("Brutto") >= modDB.CfgN("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ")) _
       And v.GetN("AnzahlungProzent") <= 0 Then
        AddV res, "ANZAHLUNG_PFLICHT", "BLOCK", "Für Großveranstaltungen (ab " & modDB.CfgN("POL_ANZAHLUNG_PFLICHT_AB_PERSONEN") & " Personen oder " & _
            modUtil.FmtEuro(modDB.CfgN("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ")) & " Auftragswert) ist eine Anzahlung verpflichtend."
    End If
    If (v.GetN("Sonderoeffnung") = 1 Or c.GetN("SonderStunden") >= 0.5) And t.GetN("NettoSonder") <= 0 Then
        AddV res, "SONDEROEFFNUNG_ZUSCHLAG", "BLOCK", "Die Veranstaltung liegt " & modUtil.FmtNum(c.GetN("SonderStunden"), 1) & _
            " Std. außerhalb der Öffnungszeit; der Zuschlag für Sonderöffnungszeiten (" & modUtil.FmtEuro(modDB.CfgN("POL_SONDEROEFFNUNG_ZUSCHLAG_STUNDE")) & " je Stunde) fehlt."
    End If
    If c.Gets("Bewertung") <> "RENTABEL" And c.Gets("Bewertung") <> "OFFEN" Then
        AddV res, "MINDEST_DB", "BLOCK", "Deckungsbeitrag " & modUtil.FmtPct(c.GetN("DBQuote")) & " unterschreitet den Mindestdeckungsbeitrag von " & _
            modUtil.FmtPct(c.GetN("ZielQuote")) & " (Fehlbetrag " & modUtil.FmtEuro(c.GetN("Fehlbetrag")) & ")."
    End If
    If v.GetN("RabattProzent") >= modDB.CfgN("POL_RABATT_GENEHMIGUNG_AB") And v.GetN("RabattProzent") > 0 And Len(v.Gets("RabattGenehmigtVon")) = 0 Then
        AddV res, "RABATT_GENEHMIGUNG", "BLOCK", "Rabatt von " & modUtil.FmtPct(v.GetN("RabattProzent")) & " erfordert die Genehmigung der Geschäftsführung."
    End If
    If v.GetN("RabattProzent") > modDB.CfgN("POL_KULANZ_MAX_PROZENT") And modSecurity.UserRole = "MA" And Len(v.Gets("RabattGenehmigtVon")) = 0 Then
        AddV res, "KULANZGRENZE", "BLOCK", "Rabatt überschreitet die Kulanzgrenze für Mitarbeiter (" & modUtil.FmtPct(modDB.CfgN("POL_KULANZ_MAX_PROZENT")) & ")."
    End If
    ziel = modDB.CfgN("POL_ZAHLUNGSZIEL_" & typ)
    If v.GetN("ZahlungszielTage") > ziel And ziel > 0 Then
        AddV res, "ZAHLUNGSZIEL", "WARN", "Zahlungsziel " & v.GetN("ZahlungszielTage") & " Tage überschreitet den Standard für diese Kundengruppe (" & ziel & " Tage)."
    End If
    If typ = "B2C" And v.GetN("AnzahlungProzent") > modDB.CfgN("POL_ANZAHLUNG_MAX_B2C") Then
        AddV res, "ANZAHLUNG_MAX", "WARN", "Anzahlung über " & modUtil.FmtPct(modDB.CfgN("POL_ANZAHLUNG_MAX_B2C")) & " bei Verbrauchern ist nach Unternehmensrichtlinie nicht vorgesehen."
    End If
    If Len(c.Gets("Warnung")) > 0 Then AddV res, "KAPAZITAET", "WARN", c.Gets("Warnung")
    Set Check = res
End Function

Public Function HasBlocker(ByVal vid As String) As Boolean
    Dim d As Variant
    For Each d In Check(vid)
        If d.Gets("Stufe") = "BLOCK" Then
            HasBlocker = True
            Exit Function
        End If
    Next d
End Function

Public Function AsText(ByVal vid As String) As String
    Dim d As Variant, s As String
    For Each d In Check(vid)
        s = s & IIf(d.Gets("Stufe") = "BLOCK", "[SPERRE] ", "[Hinweis] ") & d.Gets("Text") & vbLf
    Next d
    If Len(s) = 0 Then s = "Keine Verstöße gegen Unternehmensrichtlinien festgestellt."
    AsText = s
End Function

' Genehmigung eines Rabatts durch die Geschaeftsfuehrung.
Public Sub RabattGenehmigen(ByVal vid As String)
    Dim v As clsDict
    modSecurity.Require "RABATT_GENEHMIGEN"
    Set v = modAgreement.GetVorgang(vid)
    v.Sets "RabattGenehmigtVon", modSecurity.UserName & " am " & modUtil.FmtDate(Date)
    modAgreement.SaveVorgang v
    modAudit.LogEvent "RABATT_GENEHMIGT", "Vorgang", vid, modUtil.FmtPct(v.GetN("RabattProzent"))
End Sub
