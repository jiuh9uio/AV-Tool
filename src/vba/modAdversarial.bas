Option Explicit
' Adversarial Review Engine: zweistufige Gegenpruefung.
' Instanz 1 (GEGENPRUEFUNG): betrachtet den Vertrag aus Sicht eines gegnerischen Rechtsanwalts.
' Instanz 2 (VERBESSERUNG): leitet zu jedem Angriffspunkt eine rechtlich zulaessige Abhilfe aus einem
'                           festen Massnahmenkatalog ab (keine frei erfundenen Klauseltexte).
' Regelbasiert und deterministisch - ersetzt keine anwaltliche Pruefung.

Private mCid As Long

Private Sub Angriff(ByVal nr As Long, ByVal titel As String, ByVal stufe As String, ByVal text As String, ByVal abhilfe As String, Optional ByVal rgOpt As Variant)
    Dim rg As String
    If Not IsMissing(rgOpt) Then rg = CStr(rgOpt)
    modLegalCheck.AddFinding mCid, nr, titel, "GEGENPRUEFUNG", stufe, text, rg, text, "", "", "regelbasiert"
    modLegalCheck.AddFinding mCid, nr, titel, "VERBESSERUNG", stufe, "Abhilfe zu: " & titel, rg, "", abhilfe, "", "Vorschlag - keine Rechtsberatung"
End Sub

Private Function AllText(ByVal col As Collection) As String
    Dim d As Variant
    For Each d In col
        AllText = AllText & vbLf & d.Gets("Titel") & vbLf & d.Gets("Text")
    Next d
End Function

Private Function ThemaText(ByVal col As Collection, ByVal thema As String) As String
    Dim d As Variant
    For Each d In col
        If d.Gets("Thema") = thema Then ThemaText = ThemaText & vbLf & d.Gets("Text")
    Next d
End Function

' Staffel monoton steigend und unter 100 %?
Private Function StaffelProblem(ByVal staffel As String) As String
    Dim p() As String, q() As String, i As Long, vorP As Double, vorT As Long
    p = Split(staffel, ";")
    vorT = 100000
    For i = LBound(p) To UBound(p)
        q = Split(p(i), ":")
        If UBound(q) <> 1 Then
            StaffelProblem = "Die Stornostaffel ist fehlerhaft formatiert."
            Exit Function
        End If
        If CLng(Val(q(0))) >= vorT Then StaffelProblem = "Die Fristen der Stornostaffel sind nicht absteigend geordnet."
        If modUtil.ToNum(q(1)) < vorP Then StaffelProblem = "Die Stornostaffel ist nicht monoton steigend (spätere Stornierung günstiger als frühere)."
        vorT = CLng(Val(q(0))): vorP = modUtil.ToNum(q(1))
    Next i
    If vorT <> 0 Then StaffelProblem = "Die Stornostaffel deckt den Zeitraum bis zum Veranstaltungstag nicht ab (letzte Stufe muss bei 0 Tagen beginnen)."
End Function

' Fuehrt Gegenpruefung und Verbesserungsinstanz aus. Rueckgabe: Anzahl der Angriffspunkte.
Public Function Run(ByVal cid As Long) As Long
    Dim c As clsDict, col As Collection, v As clsDict, k As clsDict, vid As String, typ As String, alles As String, la As String
    Dim rr As Variant, r As Long, s As String, t As clsDict, hatBestaetigung As Boolean, n0 As Long, jr As Long, storno As String

    modContract.AssertEditable cid
    If Not modLegalCheck.HasRun(cid) Then modLegalCheck.Run cid
    mCid = cid
    modLegalCheck.ClearFindings cid, "GEGENPRUEFUNG|VERBESSERUNG"
    n0 = modDB.LastRow("tblPruefung")
    Set c = modContract.GetContract(cid)
    vid = c.Gets("VorgangID")
    typ = modUtil.Nz(c.Gets("Kundentyp"), "B2C")
    Set col = modContract.StoredClauses(cid)
    Set v = modAgreement.GetVorgang(vid)
    Set k = modAgreement.KundeOf(vid)
    Set t = modCatalog.Totals(vid)
    alles = AllText(col): la = LCase$(alles)

    ' 1 Unwirksame Klauseln / Feststellungen der Regelpruefung aufgreifen
    For Each rr In modDB.RowsWhere("tblPruefung", "VertragID", cid)
        r = CLng(rr)
        If r <= n0 And modDB.GetS("tblPruefung", r, "Instanz") = "VALIDIERUNG" And modLegalCheck.Rank(modDB.GetS("tblPruefung", r, "Stufe")) >= 2 Then
            If modDB.GetS("tblPruefung", r, "Titel") <> "Form und Signatur" Then
                Angriff CLng(modDB.GetN("tblPruefung", r, "KlauselNr")), modDB.GetS("tblPruefung", r, "Titel"), modDB.GetS("tblPruefung", r, "Stufe"), _
                    "Unwirksamkeit/Angreifbarkeit: " & modUtil.Nz(modDB.GetS("tblPruefung", r, "Angriffspunkte"), modDB.GetS("tblPruefung", r, "Begruendung")), _
                    modUtil.Nz(modDB.GetS("tblPruefung", r, "Vorschlag"), "Klausel überarbeiten.") & IIf(Len(modDB.GetS("tblPruefung", r, "Alternative")) > 0, " Formulierung: " & modDB.GetS("tblPruefung", r, "Alternative"), ""), _
                    modDB.GetS("tblPruefung", r, "Rechtsgrundlage")
            End If
        End If
    Next rr

    ' 2 Vertragsluecken
    If Len(ThemaText(col, "Verbindliche Teilnehmerzahl")) = 0 And v.GetN("Personen") > 0 Then
        Angriff 0, "Lücke: Teilnehmerzahl", "ORANGE", "Der Vertrag regelt nicht, bis wann die Teilnehmerzahl verbindlich wird; bei weniger Gästen wird nur der tatsächliche Verzehr geschuldet.", _
            "Klausel »Verbindliche Teilnehmerzahl« aus der Klauselbibliothek aktivieren.", "§§ 133, 157 BGB"
    End If
    If Len(ThemaText(col, "Veranstaltungsverlängerung")) = 0 Then
        Angriff 0, "Lücke: Verlängerung", "GELB", "Für eine Überschreitung der vereinbarten Endzeit fehlt eine Vergütungsregelung; Mehrkosten sind nur über gesetzliche Ansprüche durchsetzbar.", _
            "Klausel »Veranstaltungsverlängerung« aufnehmen und Stundensatz im Leistungsverzeichnis ausweisen."
    End If
    If Len(ThemaText(col, "Beschädigungen")) = 0 Then
        Angriff 0, "Lücke: Beschädigungen", "GELB", "Keine Regelung zur Verantwortlichkeit für Schäden durch Gäste und beauftragte Dritte.", "Klausel »Beschädigungen« aufnehmen."
    End If
    If v.GetN("Musik") = 1 And Not modUtil.HasAny(la, "gema|urheberrecht|verwertungsgesellschaft") Then
        Angriff 0, "Lücke: Musiknutzung", "GELB", "Musikdarbietung vereinbart, aber Anmeldung und Vergütung von Urheberrechten (Verwertungsgesellschaft) sind nicht geregelt.", _
            "Klausel zu Musik/Verwertungsgesellschaften aktivieren (Merkmal »Musik« im Vorgang).", "UrhG"
    End If
    s = LCase$(v.Gets("Sonderwuensche") & " " & v.Gets("Dekoration") & " " & v.Gets("Nebenabsprachen"))
    For Each rr In modDB.RowsWhere("tblJournal", "VorgangID", vid)
        s = s & " " & LCase$(modDB.GetS("tblJournal", CLng(rr), "Inhalt"))
    Next rr
    If modUtil.HasAny(s, "dj|band|fotograf|florist|caterer|musiker|künstler|alleinunterhalter") And Len(ThemaText(col, "Fremddienstleister")) = 0 Then
        Angriff 0, "Lücke: Fremddienstleister", "ORANGE", "Absprachen bzw. Vorgangsakte erwähnen externe Dienstleister, der Vertrag enthält dazu keine Regelung (Zutritt, Haftung, Stromanschluss, Zeiten).", _
            "Merkmal »Fremddienstleister« im Vorgang setzen; die Klausel wird automatisch aufgenommen."
    End If
    If Len(Trim$(v.Gets("AufbauAb"))) = 0 And modUtil.HasAny(modAgreement.EventGruppen(v.Gets("Veranstaltungsart")), "AUFBAU") Then
        Angriff 0, "Lücke: Aufbau- und Abbauzeiten", "GELB", "Aufbau- und Abbauzeiten sind nicht gesondert vereinbart; der Auftraggeber kann sich auf Zutritt erst zum Veranstaltungsbeginn bzw. die Räumung nach Belieben berufen.", _
            "Aufbau- und Abbauzeiten im Vorgang erfassen."
    End If

    ' 3 Zahlungsansprueche
    If v.GetN("MindestPersonen") <= 0 And t.GetN("PauschalePPNetto") + t.GetN("NettoFB") > 0 Then
        Angriff 0, "Zahlungsanspruch: Abrechnungsbasis", "ORANGE", "Personenbezogene Leistungen ohne garantierte Mindestpersonenzahl: Bei geringerer Teilnehmerzahl kann der Auftraggeber die Vergütung auf die tatsächlich erschienenen Personen beschränken.", _
            "Garantierte Mindestpersonenzahl erfassen; die Klausel »Mindestpersonenzahl« wird automatisch aufgenommen."
    End If
    If v.GetN("Mindestumsatz") > 0 Then
        s = LCase$(ThemaText(col, "Mindestumsatz"))
        If Not (modUtil.HasAny(s, "speisen") And modUtil.HasAny(s, "getränke")) Then
            Angriff 0, "Zahlungsanspruch: Mindestumsatz", "ORANGE", "Es ist nicht definiert, welche Umsätze auf den Mindestumsatz angerechnet werden (brutto/netto, Raummiete, Fremdleistungen).", _
                "In der Mindestumsatzklausel anrechenbare Umsätze und Bezugsgröße eindeutig bestimmen.", "§ 307 Abs. 1 S. 2 BGB"
        End If
    End If
    If v.GetN("AnzahlungProzent") <= 0 And t.GetN("Brutto") >= modDB.CfgN("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ") Then
        Angriff 0, "Zahlungsanspruch: keine Sicherheit", "GELB", "Kein Vorschuss vereinbart: Bei Zahlungsunfähigkeit oder Streit trägt der Auftragnehmer das volle Vorleistungsrisiko.", "Angemessene Anzahlung vereinbaren."
    End If

    ' 4 Stornierung
    storno = LCase$(ThemaText(col, "Stornierung"))
    If Len(storno) = 0 Then
        Angriff 0, "Stornierung: keine Regelung", "ORANGE", "Ohne Stornoregelung muss der Auftragnehmer seinen Anspruch konkret berechnen und ersparte Aufwendungen sowie anderweitige Verwendung im Einzelnen darlegen.", _
            "Stornoklausel der Klauselbibliothek aktivieren.", "§§ 537, 648 BGB"
    Else
        s = StaffelProblem(modAgreement.StornoStaffel(typ))
        If Len(s) > 0 Then Angriff 0, "Stornierung: Staffel", "ORANGE", s & " Die Pauschale ist damit nicht nachvollziehbar am typischen Schaden orientiert.", "Stornostaffel in den Unternehmensrichtlinien korrigieren.", "§ 309 Nr. 5 BGB"
        If Not modUtil.HasAny(storno, "textform") Then
            Angriff 0, "Stornierung: Form/Zugang", "GELB", "Form und maßgeblicher Zeitpunkt der Stornierung sind nicht geregelt; der Auftraggeber kann einen früheren (mündlichen) Stornozeitpunkt behaupten.", _
                "Textform und Maßgeblichkeit des Zugangs regeln."
        End If
        If modUtil.HasAny(storno, "gesamtvergütung|gesamtpreis") And InStr(storno, modContract.FEHLT) = 0 And t.GetN("Brutto") <= 0 Then
            Angriff 0, "Stornierung: Bezugsgröße", "ORANGE", "Die Stornopauschale bezieht sich auf eine Gesamtvergütung, die nicht beziffert ist.", "Leistungen erfassen, damit die Bezugsgröße bestimmt ist."
        End If
    End If

    ' 5 Widersprueche zwischen Absprachen und Vertrag
    If cid = modContract.LatestContractId(vid) Then
        s = modContract.ChangeImpactText(vid)
        If Len(s) > 0 Then Angriff 0, "Widerspruch Absprache/Vertrag", "ORANGE", "Der aktuelle Stand der Absprachen weicht vom Vertragstext ab:" & vbLf & s, "Neue Version bzw. Nachtrag erzeugen und unterzeichnen lassen."
    End If
    If Len(Trim$(v.Gets("Nebenabsprachen"))) > 0 And Not modLegalCheck.HasAushandlung(vid) Then
        Angriff 0, "Individuelle Nebenabsprachen", "ORANGE", "Nebenabsprachen sind als individuell vereinbart ausgewiesen; ein Aushandeln ist nicht dokumentiert. Es wird geltend gemacht werden, die Regelung sei vorformuliert und unterliege der AGB-Kontrolle.", _
            "Verhandlungsverlauf in der Vorgangsakte dokumentieren (Journal-Typ »Aushandlung«).", "§ 305 Abs. 1 S. 3 BGB"
    End If

    ' 6 Beweisprobleme
    For Each rr In modDB.RowsWhere("tblJournal", "VorgangID", vid)
        jr = CLng(rr)
        If modUtil.InList(modDB.GetS("tblJournal", jr, "Typ"), "Bestätigung|E-Mail") Then hatBestaetigung = True
    Next rr
    For Each rr In modDB.RowsWhere("tblJournal", "VorgangID", vid)
        jr = CLng(rr)
        If modDB.GetS("tblJournal", jr, "Typ") = "Telefonat" And modDB.GetN("tblJournal", jr, "Vertragsrelevant") = 1 And Not hatBestaetigung Then
            Angriff 0, "Beweis: mündliche Absprache", "GELB", "Vertragsrelevante telefonische Absprache vom " & Left$(modDB.GetS("tblJournal", jr, "Zeit"), 10) & " (»" & modDB.GetS("tblJournal", jr, "Betreff") & "«) ist nicht in Textform bestätigt; ihr Inhalt kann bestritten werden.", _
                "Absprache per E-Mail bestätigen und Bestätigung in der Vorgangsakte ablegen.", "§ 286 ZPO"
            Exit For
        End If
    Next rr
    Angriff 0, "Beweis: elektronische Unterschrift", "GELB", "Die Unterschrift auf dem Touchscreen ist eine einfache elektronische Signatur ohne Identitätsprüfung; die Urheberschaft kann bestritten werden, der Auftragnehmer trägt die Beweislast für den Vertragsschluss.", _
        "Begleitende Indizien sichern: Vertragskopie sofort an die E-Mail-Adresse des Kunden senden, Anzahlung unter Angabe der Vorgangsnummer anfordern, Ausweisname bei Unterzeichnung abgleichen, Prüfwert des Dokuments protokollieren.", _
        "Art. 25 Verordnung (EU) Nr. 910/2014; § 286 ZPO"
    If typ <> "B2C" And Len(Trim$(k.Gets("Vertreter"))) = 0 Then
        Angriff 0, "Beweis: Vertretungsmacht", "ORANGE", "Für den Geschäftskunden ist nicht dokumentiert, wer vertretungsberechtigt ist; die Gegenseite kann die Bindung an den Vertrag mangels Vertretungsmacht bestreiten.", _
            "Vertretungsberechtigte Person und Funktion erfassen; bei Zweifeln Vollmacht oder Registerauszug anfordern.", "§§ 164, 177 BGB"
    End If
    If Not modUtil.HasDate(v.Item("AngebotGueltigBis")) Then
        Angriff 0, "Annahmefrist", "GELB", "Keine Bindefrist für das Angebot: unklar, bis wann der Auftraggeber annehmen kann.", "Gültigkeit des Angebots erfassen.", "§§ 145-148 BGB"
    End If
    If Len(modDB.Cfg("FIRMA_NAME")) = 0 Then
        Angriff 0, "Parteibezeichnung", "ROT", "Der Auftragnehmer ist nicht eindeutig bezeichnet (Firmenstammdaten fehlen).", "Firmenstammdaten in den Einstellungen vervollständigen."
    End If

    Run = (modDB.LastRow("tblPruefung") - n0) \ 2
    modAudit.LogEvent "GEGENPRUEFUNG", "Vertrag", CStr(cid), Run & " Angriffspunkte"
End Function
