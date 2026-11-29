Option Explicit
' Pricing Engine: regelbasierte, deterministische Wirtschaftlichkeitsrechnung.
' Alle Parameter stammen aus tblConfig (Gruppe Kalkulation/Richtlinie) und tblRaeume.
' Ergebnisse sind ausschliesslich intern und erscheinen nie im Kundenvertrag.

Private Function SaisonFaktor(ByVal monat As Long) As Double
    Dim p As Variant, q() As String
    SaisonFaktor = 1
    For Each p In Split(modDB.Cfg("KALK_SAISON"), ";")
        q = Split(CStr(p), ":")
        If UBound(q) = 1 Then
            If CLng(Val(q(0))) = monat Then SaisonFaktor = modUtil.ToNum(q(1))
        End If
    Next p
End Function

Private Function GaesteProService(ByVal serviceform As String) As Double
    Select Case LCase$(Left$(serviceform, 3))
        Case "men": GaesteProService = modDB.CfgN("KALK_GAESTE_PRO_SERVICE_MENUE")
        Case "buf": GaesteProService = modDB.CfgN("KALK_GAESTE_PRO_SERVICE_BUFFET")
        Case "a-l", "à-l", "ala": GaesteProService = modDB.CfgN("KALK_GAESTE_PRO_SERVICE_ALACARTE")
        Case "tag": GaesteProService = modDB.CfgN("KALK_GAESTE_PRO_SERVICE_TAGUNG")
        Case Else: GaesteProService = modDB.CfgN("KALK_GAESTE_PRO_SERVICE_BUFFET")
    End Select
    If GaesteProService <= 0 Then GaesteProService = 20
End Function

Private Function AltUmsatzTag(ByVal raumRow As Long, ByVal d As Date) As Double
    Select Case Weekday(d, vbMonday)
        Case 1, 2, 3, 4: AltUmsatzTag = modDB.GetN("tblRaeume", raumRow, "AltUmsatzMoDo")
        Case 5, 6: AltUmsatzTag = modDB.GetN("tblRaeume", raumRow, "AltUmsatzFrSa")
        Case Else: AltUmsatzTag = modDB.GetN("tblRaeume", raumRow, "AltUmsatzSo")
    End Select
End Function

' Stunden der Veranstaltung ausserhalb der regulaeren Oeffnungszeit.
Public Function SonderStunden(ByVal beginn As String, ByVal ende As String) As Double
    Dim a As Long, b As Long, o1 As Long, o2 As Long, innen As Long
    a = modUtil.TimeMin(beginn): b = modUtil.TimeMin(ende)
    o1 = modUtil.TimeMin(modDB.Cfg("KALK_OEFFNUNG_VON")): o2 = modUtil.TimeMin(modDB.Cfg("KALK_OEFFNUNG_BIS"))
    If a < 0 Or b < 0 Or o1 < 0 Or o2 < 0 Then Exit Function
    If b <= a Then b = b + 1440
    If o2 <= o1 Then o2 = o2 + 1440
    innen = 0
    If b > o1 And a < o2 Then
        innen = IIf(b < o2, b, o2) - IIf(a > o1, a, o1)
    End If
    SonderStunden = ((b - a) - innen) / 60#
End Function

' Vollstaendige Kalkulation eines Vorgangs. Rueckgabe: Kennzahlen als clsDict.
Public Function Calculate(ByVal vid As String) As clsDict
    Dim c As clsDict, v As clsDict, t As clsDict, k As clsDict
    Dim personen As Double, mp As Double, dauer As Double, beleg As Double, vorb As Double
    Dim nService As Long, nKueche As Long, personal As Double, reinigung As Double, energie As Double, sonder As Double
    Dim raumRow As Long, altUmsatz As Double, anteil As Double, opp As Double, risiko As Double, p As Double
    Dim umsatz As Double, kosten As Double, db1 As Double, db2 As Double, db3 As Double, q As Double, datum As Variant
    Dim oeff As Double, r As Long, n As Long, saison As Double, kap As Double, tage As Long, warn As String

    Set c = New clsDict
    Set v = modAgreement.GetVorgang(vid)
    Set t = modCatalog.Totals(vid)
    Set k = modAgreement.KundeOf(vid)
    personen = v.GetN("Personen")
    mp = v.GetN("MindestPersonen")
    If mp <= 0 Then mp = personen
    dauer = modUtil.DauerStd(v.Gets("Beginn"), v.Gets("Ende"))
    If dauer <= 0 Then dauer = 5
    beleg = modUtil.DauerStd(modUtil.Nz(v.Gets("AufbauAb"), v.Gets("Beginn")), modUtil.Nz(v.Gets("AbbauBis"), v.Gets("Ende")))
    If beleg < dauer Then beleg = dauer + 2
    vorb = modDB.CfgN("KALK_VORBEREITUNG_STD")
    q = modDB.CfgN("POL_MIN_DB_PROZENT") / 100
    datum = v.GetD("Datum")

    ' --- Personal
    If personen > 0 Then nService = modUtil.Ceil(personen / GaesteProService(v.Gets("Serviceform")))
    If t.GetN("NettoFB") > 0 And personen > 0 Then
        nKueche = modUtil.Ceil(personen / IIf(modDB.CfgN("KALK_GAESTE_PRO_KOCH") > 0, modDB.CfgN("KALK_GAESTE_PRO_KOCH"), 40))
    End If
    If LCase$(v.Gets("Serviceform")) = "ohne" Then
        nService = IIf(personen > 0, 1, 0)
        nKueche = 0
    End If
    personal = nService * (dauer + vorb) * modDB.CfgN("KALK_LOHN_SERVICE") + nKueche * (dauer * 0.5 + vorb) * modDB.CfgN("KALK_LOHN_KUECHE")

    ' --- Reinigung, Energie, Sonderoeffnung
    reinigung = modDB.CfgN("KALK_REINIGUNG_PAUSCHAL") + modDB.CfgN("KALK_REINIGUNG_PRO_PERSON") * personen
    energie = beleg * modDB.CfgN("KALK_ENERGIE_STUNDE")
    sonder = SonderStunden(v.Gets("Beginn"), v.Gets("Ende")) * modDB.CfgN("KALK_SONDEROEFFNUNG_KOSTEN_STD")

    ' --- entgangener Alternativumsatz (Opportunitaetskosten)
    oeff = modUtil.DauerStd(modDB.Cfg("KALK_OEFFNUNG_VON"), modDB.Cfg("KALK_OEFFNUNG_BIS"))
    If oeff <= 0 Then oeff = 12
    saison = 1
    If Not IsEmpty(datum) Then
        saison = SaisonFaktor(Month(datum))
        If v.GetN("Exklusiv") = 1 Then
            n = modDB.LastRow("tblRaeume")
            For r = 2 To n
                If modDB.GetN("tblRaeume", r, "Aktiv") = 1 Then altUmsatz = altUmsatz + AltUmsatzTag(r, CDate(datum))
            Next r
        Else
            raumRow = modDB.FindRow("tblRaeume", "ID", v.GetN("RaumID"))
            If raumRow > 0 Then altUmsatz = AltUmsatzTag(raumRow, CDate(datum))
        End If
    End If
    anteil = beleg / oeff
    If anteil > 1 Then anteil = 1
    altUmsatz = altUmsatz * saison * anteil
    opp = altUmsatz * modDB.CfgN("KALK_ALT_DB_QUOTE") / 100

    ' --- Stornorisiko (Erwartungswert, Heuristik)
    p = modDB.CfgN(IIf(k.Gets("Typ") = "B2C", "KALK_STORNO_RISIKO_B2C", "KALK_STORNO_RISIKO_B2B")) / 100
    tage = 0
    If Not IsEmpty(datum) Then tage = CLng(CDate(datum) - Date)
    If tage > 180 Then p = p * 1.5
    risiko = p * (opp + 0.2 * t.GetN("Kosten")) * (1 - v.GetN("AnzahlungProzent") / 100)
    If risiko < 0 Then risiko = 0

    umsatz = t.GetN("Netto")
    kosten = t.GetN("Kosten")
    db1 = umsatz - kosten
    db2 = db1 - personal - reinigung - energie - sonder
    db3 = db2 - opp - risiko

    raumRow = modDB.FindRow("tblRaeume", "ID", v.GetN("RaumID"))
    If raumRow > 0 Then kap = modDB.GetN("tblRaeume", raumRow, "KapazitaetMax")
    If kap > 0 And personen > kap Then warn = warn & "Personenzahl (" & personen & ") übersteigt die Raumkapazität (" & kap & "). "
    If kap > 0 And personen > 0 And personen < kap * 0.4 And v.GetN("Exklusiv") = 0 Then warn = warn & "Raum nur zu " & modUtil.FmtPct(personen / kap * 100) & " ausgelastet - kleineren Raum prüfen. "

    c.Sets "Umsatz", modUtil.Round2(umsatz)
    c.Sets "UmsatzFB", t.GetN("NettoFB")
    c.Sets "UmsatzRaum", t.GetN("NettoRaum")
    c.Sets "Wareneinsatz", modUtil.Round2(kosten)
    c.Sets "ServiceKraefte", nService
    c.Sets "KuechenKraefte", nKueche
    c.Sets "Personalkosten", modUtil.Round2(personal)
    c.Sets "Reinigung", modUtil.Round2(reinigung)
    c.Sets "Energie", modUtil.Round2(energie)
    c.Sets "Sonderoeffnung", modUtil.Round2(sonder)
    c.Sets "SonderStunden", SonderStunden(v.Gets("Beginn"), v.Gets("Ende"))
    c.Sets "Alternativumsatz", modUtil.Round2(altUmsatz)
    c.Sets "Opportunitaet", modUtil.Round2(opp)
    c.Sets "Saisonfaktor", saison
    c.Sets "Stornorisiko", modUtil.Round2(risiko)
    c.Sets "DB1", modUtil.Round2(db1)
    c.Sets "DB2", modUtil.Round2(db2)
    c.Sets "DB3", modUtil.Round2(db3)
    If umsatz > 0 Then
        c.Sets "DBQuote", modUtil.Round2(db3 / umsatz * 100)
    Else
        c.Sets "DBQuote", 0
    End If
    c.Sets "ZielQuote", q * 100
    c.Sets "Dauer", dauer
    c.Sets "Belegung", beleg
    c.Sets "Personen", personen
    c.Sets "MindestPersonen", mp
    c.Sets "Fixkosten", modUtil.Round2(personal + reinigung + energie + sonder + opp + risiko)
    c.Sets "PreisuntergrenzeKurz", modUtil.Round2(kosten + personal + reinigung + energie + sonder)
    c.Sets "PreisuntergrenzeLang", modUtil.Round2(kosten + personal + reinigung + energie + sonder + opp + risiko)
    If q < 1 Then c.Sets "Fehlbetrag", modUtil.Round2(IIf((q * umsatz - db3) > 0, (q * umsatz - db3) / (1 - q), 0))
    If umsatz <= 0 Then
        c.Sets "Bewertung", "OFFEN"
    ElseIf db3 / umsatz >= q - 0.00001 Then
        c.Sets "Bewertung", "RENTABEL"
    ElseIf db3 >= 0 Then
        c.Sets "Bewertung", "GRENZWERTIG"
    Else
        c.Sets "Bewertung", "UNRENTABEL"
    End If
    c.Sets "Warnung", Trim$(warn)
    Set Calculate = c
End Function

Private Function Vorschlag(ByVal modell As Long, ByVal titel As String, ByVal miete As Double, ByVal mindest As Double, _
                           ByVal pp As Double, ByVal anrechnung As Long, ByVal db As Double, ByVal umsatz As Double, _
                           ByVal text As String, Optional ByVal machbar As Boolean = True) As clsDict
    Dim d As clsDict
    Set d = New clsDict
    d.Sets "Modell", modell
    d.Sets "Titel", titel
    d.Sets "Raummiete", modUtil.Round2(miete)
    d.Sets "Mindestumsatz", modUtil.Round2(mindest)
    d.Sets "PauschalePP", modUtil.Round2(pp)
    d.Sets "Anrechnung", anrechnung
    d.Sets "DB", modUtil.Round2(db)
    If umsatz > 0 Then
        d.Sets "DBQuote", modUtil.Round2(db / umsatz * 100)
    Else
        d.Sets "DBQuote", 0
    End If
    d.Sets "Begruendung", text
    d.Sets "Machbar", IIf(machbar, 1, 0)
    Set Vorschlag = d
End Function

' Sieben Abrechnungsmodelle mit Vorschlagswerten, erwartetem Deckungsbeitrag und Begruendung.
Public Function Suggestions(ByVal vid As String) As Collection
    Dim res As Collection, c As clsDict, v As clsDict
    Dim q As Double, U0 As Double, WE As Double, F As Double, E0 As Double, R1 As Double, m0 As Double, MU As Double
    Dim ufb As Double, mp As Double, pp As Double, std As Double, R6 As Double, fRaum As Double, db As Double, t As String
    Dim polEx As Double, grund As String, machbar As Boolean, MU3 As Double, raumRow As Long, minStd As Double, ist As Double

    Set res = New Collection
    Set c = Calculate(vid)
    Set v = modAgreement.GetVorgang(vid)
    q = c.GetN("ZielQuote") / 100
    U0 = c.GetN("Umsatz") - c.GetN("UmsatzRaum")     ' Umsatz ohne bereits enthaltene Raummiete
    WE = c.GetN("Wareneinsatz")
    F = c.GetN("Fixkosten")
    E0 = U0 - WE - F
    ufb = c.GetN("UmsatzFB")
    mp = c.GetN("MindestPersonen")
    polEx = modDB.CfgN("POL_MINDESTUMSATZ_EXKLUSIV")
    grund = "Basis: Umsatz ohne Raummiete " & modUtil.FmtEuro(U0) & ", Wareneinsatz/Selbstkosten " & modUtil.FmtEuro(WE) & _
            ", Personal " & modUtil.FmtEuro(c.GetN("Personalkosten")) & ", Reinigung/Energie/Sonderöffnung " & _
            modUtil.FmtEuro(c.GetN("Reinigung") + c.GetN("Energie") + c.GetN("Sonderoeffnung")) & _
            ", entgangener Deckungsbeitrag aus Alternativgeschäft " & modUtil.FmtEuro(c.GetN("Opportunitaet")) & _
            " (Saisonfaktor " & modUtil.FmtNum(c.GetN("Saisonfaktor"), 2) & "), Stornorisiko " & modUtil.FmtEuro(c.GetN("Stornorisiko")) & _
            ". Ziel-Deckungsbeitrag " & modUtil.FmtPct(q * 100) & "."

    ' 1 Feste Raummiete
    If q < 1 Then R1 = modUtil.RoundUp((q * U0 - E0) / (1 - q), 10)
    If R1 < 0 Then R1 = 0
    If R1 = 0 Then
        t = "Der Ziel-Deckungsbeitrag wird bereits ohne Raummiete erreicht; eine Raummiete ist wirtschaftlich nicht erforderlich. " & grund
    Else
        t = "Eine feste Raummiete von " & modUtil.FmtEuro(R1) & " netto schließt die Lücke zum Ziel-Deckungsbeitrag unabhängig vom tatsächlichen Verzehr. " & grund
    End If
    res.Add Vorschlag(1, "Feste Raummiete", R1, 0, 0, 0, E0 + R1, U0 + R1, t)

    ' 2 Mindestumsatz ohne Raummiete
    If U0 > 0 Then m0 = (U0 - WE) / U0
    machbar = (m0 > q + 0.01)
    If machbar Then
        MU = modUtil.RoundUp(F / (m0 - q), 50)
        If v.GetN("Exklusiv") = 1 And MU < polEx Then MU = polEx
        db = U0 * m0 - F
        If MU > U0 Then db = db + (MU - U0)
        t = "Bei einer Rohmarge der gewählten Leistungen von " & modUtil.FmtPct(m0 * 100) & " deckt ein Mindestumsatz von " & _
            modUtil.FmtEuro(MU) & " netto die veranstaltungsbezogenen Kosten und den Ziel-Deckungsbeitrag. " & _
            IIf(MU > U0, "Der erwartete Umsatz liegt darunter; die Differenz würde nachberechnet. ", "Der erwartete Umsatz liegt darüber. ") & grund
        res.Add Vorschlag(2, "Mindestumsatz ohne Raummiete", 0, MU, 0, 0, db, IIf(MU > U0, MU, U0), t)
    Else
        MU = modUtil.RoundUp(U0 * 1.2, 50)
        res.Add Vorschlag(2, "Mindestumsatz ohne Raummiete", 0, 0, 0, 0, E0, U0, _
            "Nicht empfehlenswert: Die Rohmarge der gewählten Leistungen (" & modUtil.FmtPct(m0 * 100) & ") liegt nicht ausreichend über dem Ziel-Deckungsbeitrag; ein Mindestumsatz allein kann die Fixkosten nicht decken. " & grund, False)
    End If

    ' 3 Raummiete mit Mindestumsatz
    MU3 = Int(ufb * 0.9 / 50) * 50
    If v.GetN("Exklusiv") = 1 And MU3 < polEx Then MU3 = polEx
    t = "Kombination: Der Mindestumsatz von " & modUtil.FmtEuro(MU3) & " netto sichert rund 90 % des erwarteten Speisen- und Getränkeumsatzes gegen sinkende Teilnehmerzahlen ab; " & _
        "die Raummiete von " & modUtil.FmtEuro(R1) & " netto deckt die verbleibende Lücke. " & grund
    res.Add Vorschlag(3, "Raummiete mit Mindestumsatz", R1, MU3, 0, 0, E0 + R1, U0 + R1, t)

    ' 4 Personenbezogene Veranstaltungspauschale
    If mp > 0 And q < 1 Then
        pp = modUtil.RoundUp((WE + F) / (1 - q) / mp, 0.5)
        t = "Vollkosten (" & modUtil.FmtEuro(WE + F) & ") zuzüglich Ziel-Deckungsbeitrag, verteilt auf die garantierte Mindestpersonenzahl von " & _
            mp & ": " & modUtil.FmtEuro(pp) & " netto je Person. Abrechnung mindestens der garantierten Personenzahl. " & grund
        res.Add Vorschlag(4, "Personenbezogene Veranstaltungspauschale", 0, 0, pp, 0, pp * mp - WE - F, pp * mp, t)
    Else
        res.Add Vorschlag(4, "Personenbezogene Veranstaltungspauschale", 0, 0, 0, 0, E0, U0, "Nicht berechenbar: Personenzahl fehlt.", False)
    End If

    ' 5 Zeitabhaengige Raummiete
    raumRow = modDB.FindRow("tblRaeume", "ID", v.GetN("RaumID"))
    If raumRow > 0 Then minStd = modDB.GetN("tblRaeume", raumRow, "GrundmieteStunde")
    If c.GetN("Belegung") > 0 Then std = modUtil.RoundUp(R1 / c.GetN("Belegung"), 5)
    If std < minStd Then std = minStd
    t = "Raummiete je angefangene Belegungsstunde (inkl. Auf- und Abbau, " & modUtil.FmtNum(c.GetN("Belegung"), 1) & " Std.): " & _
        modUtil.FmtEuro(std) & " netto; mindestens der Grundstundensatz des Raums. Verlängerungen erhöhen die Miete automatisch. " & grund
    res.Add Vorschlag(5, "Zeitabhängige Raummiete", std * c.GetN("Belegung"), 0, 0, 0, E0 + std * c.GetN("Belegung"), U0 + std * c.GetN("Belegung"), t)

    ' 6 Umsatzabhaengige Anrechnung der Raummiete
    fRaum = c.GetN("Opportunitaet") + c.GetN("Reinigung") + c.GetN("Energie")
    If q < 1 Then R6 = modUtil.RoundUp(fRaum / (1 - q), 10)
    If R6 < R1 Then R6 = R1
    db = E0
    If ufb < MU Then db = E0 + R6
    t = "Raummiete " & modUtil.FmtEuro(R6) & " netto (raumbezogene Kosten: entgangenes Alternativgeschäft, Reinigung, Energie). " & _
        "Sie entfällt, wenn der Speisen- und Getränkeumsatz den Schwellenwert von " & modUtil.FmtEuro(MU) & " netto erreicht. " & _
        "Anreiz für höheren Verzehr bei gleichzeitiger Absicherung. " & grund
    res.Add Vorschlag(6, "Umsatzabhängige Anrechnung der Raummiete", R6, MU, 0, 1, db, U0 + IIf(ufb < MU, R6, 0), t)

    ' 7 Individuelle Mischkalkulation (aktueller Stand des Vorgangs)
    ist = c.GetN("DB3")
    If v.GetN("Mindestumsatz") > ufb Then ist = ist + (v.GetN("Mindestumsatz") - ufb)
    t = "Aktuell erfasste Konditionen: Raummiete " & modUtil.FmtEuro(c.GetN("UmsatzRaum")) & " netto, Mindestumsatz " & _
        modUtil.FmtEuro(v.GetN("Mindestumsatz")) & " netto, Rabatt " & modUtil.FmtPct(v.GetN("RabattProzent")) & ". " & _
        "Ergebnis: " & c.Gets("Bewertung") & ". Preisuntergrenze kurzfristig " & modUtil.FmtEuro(c.GetN("PreisuntergrenzeKurz")) & _
        ", langfristig " & modUtil.FmtEuro(c.GetN("PreisuntergrenzeLang")) & " netto."
    res.Add Vorschlag(7, "Individuelle Mischkalkulation", c.GetN("UmsatzRaum"), v.GetN("Mindestumsatz"), 0, CLng(v.GetN("Anrechnung")), ist, c.GetN("Umsatz"), t)
    Set Suggestions = res
End Function

' Ergaenzende Empfehlungen: Anzahlung, Personalpauschale, Verlaengerungsgebuehr, Preisuntergrenzen.
Public Function Empfehlungen(ByVal vid As String) As clsDict
    Dim e As clsDict, c As clsDict, t As clsDict, k As clsDict, q As Double, anz As Double, brutto As Double, verl As Double, pers As Double
    Set e = New clsDict
    Set c = Calculate(vid)
    Set t = modCatalog.Totals(vid)
    Set k = modAgreement.KundeOf(vid)
    q = c.GetN("ZielQuote") / 100
    brutto = t.GetN("Brutto")
    anz = modDB.CfgN("POL_ANZAHLUNG_STANDARD_PROZENT")
    If brutto > 0 Then
        ' Vorleistungen (Wareneinsatz, Opportunitaet) absichern
        If (c.GetN("Wareneinsatz") + c.GetN("Opportunitaet")) / brutto * 100 > anz Then
            anz = modUtil.RoundUp((c.GetN("Wareneinsatz") + c.GetN("Opportunitaet")) / brutto * 100, 5)
        End If
    End If
    If k.Gets("Typ") = "B2C" And anz > modDB.CfgN("POL_ANZAHLUNG_MAX_B2C") Then anz = modDB.CfgN("POL_ANZAHLUNG_MAX_B2C")
    If anz > 80 Then anz = 80
    e.Sets "AnzahlungProzent", anz
    e.Sets "AnzahlungText", "Empfohlene Anzahlung " & modUtil.FmtPct(anz) & " (" & modUtil.FmtEuro(modUtil.Round2(brutto * anz / 100)) & _
          "): sichert Wareneinsatz und entgangenes Alternativgeschäft ab; bei Verbrauchern auf " & modUtil.FmtPct(modDB.CfgN("POL_ANZAHLUNG_MAX_B2C")) & " begrenzt."
    If q < 1 And c.GetN("Belegung") > 0 Then
        verl = modUtil.RoundUp((c.GetN("ServiceKraefte") * modDB.CfgN("KALK_LOHN_SERVICE") + modDB.CfgN("KALK_ENERGIE_STUNDE") + _
               modDB.CfgN("KALK_SONDEROEFFNUNG_KOSTEN_STD") + c.GetN("Opportunitaet") / c.GetN("Belegung")) / (1 - q), 10)
        pers = modUtil.RoundUp(modDB.CfgN("KALK_LOHN_SERVICE") / (1 - q), 1)
    End If
    e.Sets "Verlaengerungsstunde", verl
    e.Sets "VerlaengerungText", "Verlängerungsgebühr je angefangene Stunde mindestens " & modUtil.FmtEuro(verl) & " netto (Personal " & _
          c.GetN("ServiceKraefte") & " Kräfte, Energie, Betrieb außerhalb der Öffnungszeit, anteiliges Alternativgeschäft, Ziel-Deckungsbeitrag)."
    e.Sets "PersonalStunde", pers
    e.Sets "PersonalText", "Personalpauschale je zusätzlicher Servicekraft und Stunde mindestens " & modUtil.FmtEuro(pers) & " netto."
    e.Sets "PreisuntergrenzeKurz", c.GetN("PreisuntergrenzeKurz")
    e.Sets "PreisuntergrenzeLang", c.GetN("PreisuntergrenzeLang")
    e.Sets "UntergrenzeText", "Preisuntergrenze kurzfristig (variable Kosten) " & modUtil.FmtEuro(c.GetN("PreisuntergrenzeKurz")) & _
          " netto; langfristig (inkl. Alternativgeschäft und Risiko) " & modUtil.FmtEuro(c.GetN("PreisuntergrenzeLang")) & " netto."
    Set Empfehlungen = e
End Function

' Uebernimmt einen Vorschlag in den Vorgang (Raummiete als individuelle Position, Mindestumsatz, Modell).
Public Sub ApplySuggestion(ByVal vid As String, ByVal s As clsDict)
    Dim v As clsDict, rr As Variant, del As Collection, i As Long
    Set v = modAgreement.GetVorgang(vid)
    If s.GetN("Modell") = 7 Then Exit Sub
    If s.GetN("Machbar") <> 1 Then Err.Raise modUtil.ERR_BASE + 400, "modPricing", "Dieses Modell ist für den Vorgang nicht empfehlenswert und kann nicht übernommen werden."
    ' vorhandene Raummieten-Positionen ersetzen
    Set del = New Collection
    For Each rr In modCatalog.Positions(vid)
        If modDB.GetS("tblPositionen", CLng(rr), "Kategorie") = "Raummieten" Then del.Add CLng(modDB.GetN("tblPositionen", CLng(rr), "ID"))
    Next rr
    For i = 1 To del.Count
        modCatalog.RemovePosition CLng(del.Item(i))
    Next i
    If s.GetN("Raummiete") > 0 Then
        modCatalog.SetIndividuellePosition vid, "Raummieten", "Raummiete", s.GetN("Raummiete"), modDB.CfgN("KALK_UST_STANDARD")
    End If
    If s.GetN("PauschalePP") > 0 Then
        modCatalog.SetIndividuellePosition vid, "Veranstaltungspauschalen", "Veranstaltungspauschale je Person", s.GetN("PauschalePP"), _
            modDB.CfgN("KALK_UST_STANDARD"), IIf(v.GetN("MindestPersonen") > 0, v.GetN("MindestPersonen"), v.GetN("Personen")), "Person"
    End If
    v.Sets "Mindestumsatz", s.GetN("Mindestumsatz")
    v.Sets "Anrechnung", s.GetN("Anrechnung")
    v.Sets "Abrechnungsmodell", s.GetN("Modell")
    modAgreement.SaveVorgang v
    modAudit.LogEvent "KALKULATION_UEBERNOMMEN", "Vorgang", vid, "Modell " & s.GetN("Modell") & ": " & s.Gets("Titel")
End Sub

' Textdarstellung der internen Kalkulation (nur interner Modus).
Public Function Report(ByVal vid As String) As String
    Dim c As clsDict, s As String
    Set c = Calculate(vid)
    s = "INTERNE KALKULATION - nicht für den Kunden bestimmt" & vbLf & vbLf
    s = s & "Nettoumsatz gesamt:           " & modUtil.FmtEuro(c.GetN("Umsatz")) & vbLf
    s = s & "  davon Speisen/Getränke:     " & modUtil.FmtEuro(c.GetN("UmsatzFB")) & vbLf
    s = s & "  davon Raum:                 " & modUtil.FmtEuro(c.GetN("UmsatzRaum")) & vbLf
    s = s & "Wareneinsatz/Selbstkosten:   -" & modUtil.FmtEuro(c.GetN("Wareneinsatz")) & vbLf
    s = s & "Deckungsbeitrag I:            " & modUtil.FmtEuro(c.GetN("DB1")) & vbLf
    s = s & "Personal (" & c.GetN("ServiceKraefte") & " Service, " & c.GetN("KuechenKraefte") & " Küche): -" & modUtil.FmtEuro(c.GetN("Personalkosten")) & vbLf
    s = s & "Reinigung:                   -" & modUtil.FmtEuro(c.GetN("Reinigung")) & vbLf
    s = s & "Energie/Betrieb (" & modUtil.FmtNum(c.GetN("Belegung"), 1) & " Std.): -" & modUtil.FmtEuro(c.GetN("Energie")) & vbLf
    s = s & "Sonderöffnung (" & modUtil.FmtNum(c.GetN("SonderStunden"), 1) & " Std.): -" & modUtil.FmtEuro(c.GetN("Sonderoeffnung")) & vbLf
    s = s & "Deckungsbeitrag II:           " & modUtil.FmtEuro(c.GetN("DB2")) & vbLf
    s = s & "Entgangener Alternativumsatz: " & modUtil.FmtEuro(c.GetN("Alternativumsatz")) & " (Saisonfaktor " & modUtil.FmtNum(c.GetN("Saisonfaktor"), 2) & ")" & vbLf
    s = s & "  entgangener DB daraus:     -" & modUtil.FmtEuro(c.GetN("Opportunitaet")) & vbLf
    s = s & "Stornorisiko (Erwartungswert): -" & modUtil.FmtEuro(c.GetN("Stornorisiko")) & vbLf
    s = s & "Ergebnis (DB III):            " & modUtil.FmtEuro(c.GetN("DB3")) & " = " & modUtil.FmtPct(c.GetN("DBQuote")) & " vom Umsatz" & vbLf
    s = s & "Ziel-Deckungsbeitrag:         " & modUtil.FmtPct(c.GetN("ZielQuote")) & vbLf
    s = s & "Fehlbetrag zum Ziel:          " & modUtil.FmtEuro(c.GetN("Fehlbetrag")) & vbLf
    s = s & "Bewertung:                    " & c.Gets("Bewertung") & vbLf
    If Len(c.Gets("Warnung")) > 0 Then s = s & "Hinweis: " & c.Gets("Warnung") & vbLf
    Report = s
End Function
