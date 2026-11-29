Option Explicit
' Legal Validation Engine: mehrstufige, regelbasierte Vertragspruefung vor der Freigabe.
' WICHTIG: Es handelt sich um eine automatisierte Regelpruefung anhand hinterlegter Kriterien.
' Sie ersetzt keine anwaltliche Einzelfallpruefung und begruendet keine Rechtssicherheit.
'
' Stufen: GRUEN  = keine Auffaelligkeit anhand der geprueften Grundlagen
'         GELB   = rechtlicher Interpretationsspielraum
'         ORANGE = erhoehtes rechtliches Risiko
'         ROT    = potenziell unwirksam oder unzulaessig
'         GRAU   = Rechtslage nicht ausreichend verifiziert

Public Const DISCLAIMER As String = "Automatisierte Regelprüfung - keine anwaltliche Einzelfallprüfung, keine Gewähr für Rechtssicherheit."

Public Function Rank(ByVal stufe As String) As Long
    Select Case stufe
        Case "ROT": Rank = 4
        Case "ORANGE": Rank = 3
        Case "GELB": Rank = 2
        Case "GRAU": Rank = 1
        Case Else: Rank = 0
    End Select
End Function

Public Sub AddFinding(ByVal cid As Long, ByVal nr As Long, ByVal titel As String, ByVal instanz As String, ByVal stufe As String, _
                      ByVal begruendung As String, ByVal rg As String, ByVal angriff As String, ByVal vorschlag As String, _
                      Optional ByVal alternative As Variant, Optional ByVal verif As Variant)
    Dim d As clsDict
    If IsMissing(alternative) Then alternative = ""
    If IsMissing(verif) Then verif = ""
    Set d = New clsDict
    d.Sets "ID", modDB.NextId("tblPruefung")
    d.Sets "VertragID", cid
    d.Sets "KlauselNr", nr
    d.Sets "Titel", titel
    d.Sets "Instanz", instanz
    d.Sets "Stufe", stufe
    d.Sets "Begruendung", begruendung
    d.Sets "Rechtsgrundlage", rg
    d.Sets "Angriffspunkte", angriff
    d.Sets "Vorschlag", vorschlag
    d.Sets "Alternative", CStr(alternative)
    d.Sets "Pruefdatum", Date
    d.Sets "Verifizierung", CStr(verif)
    modDB.Insert "tblPruefung", d
End Sub

Public Sub ClearFindings(ByVal cid As Long, ByVal instanzen As String)
    Dim r As Long
    For r = modDB.LastRow("tblPruefung") To 2 Step -1
        If CLng(modDB.GetN("tblPruefung", r, "VertragID")) = cid Then
            If modUtil.InList(modDB.GetS("tblPruefung", r, "Instanz"), instanzen) Then modDB.DeleteRow "tblPruefung", r
        End If
    Next r
End Sub

Public Function HasRun(ByVal cid As Long) As Boolean
    Dim rr As Variant
    For Each rr In modDB.RowsWhere("tblPruefung", "VertragID", cid)
        If modDB.GetS("tblPruefung", CLng(rr), "Instanz") = "VALIDIERUNG" Then
            HasRun = True
            Exit Function
        End If
    Next rr
End Function

Public Function WorstLevel(ByVal cid As Long) As String
    Dim rr As Variant, s As String
    WorstLevel = "GRUEN"
    For Each rr In modDB.RowsWhere("tblPruefung", "VertragID", cid)
        If modDB.GetS("tblPruefung", CLng(rr), "Instanz") = "VALIDIERUNG" Then
            s = modDB.GetS("tblPruefung", CLng(rr), "Stufe")
            If Rank(s) > Rank(WorstLevel) Then WorstLevel = s
        End If
    Next rr
End Function

' Schlechteste Stufe einer einzelnen Klausel.
Public Function ClauseLevel(ByVal cid As Long, ByVal nr As Long) As String
    Dim rr As Variant, s As String
    ClauseLevel = "GRUEN"
    For Each rr In modDB.RowsWhere("tblPruefung", "VertragID", cid)
        If modDB.GetS("tblPruefung", CLng(rr), "Instanz") = "VALIDIERUNG" And CLng(modDB.GetN("tblPruefung", CLng(rr), "KlauselNr")) = nr Then
            s = modDB.GetS("tblPruefung", CLng(rr), "Stufe")
            If Rank(s) > Rank(ClauseLevel) Then ClauseLevel = s
        End If
    Next rr
End Function

Private Function VerifText(ByVal rgIds As String, ByVal key As String) As String
    Dim st As String, ps As String, r As Long
    st = modLegalKB.StatusOfList(rgIds)
    Select Case st
        Case "OK": VerifText = "Rechtsgrundlagen manuell geprüft und aktuell"
        Case "UNVERIFIZIERT": VerifText = "Rechtsgrundlagen NICHT verifiziert"
        Case "VERALTET": VerifText = "Prüfung der Rechtsgrundlagen veraltet"
        Case "FEHLT": VerifText = "Rechtsgrundlage fehlt in der Datenbank"
        Case Else: VerifText = "Keine Rechtsgrundlage verknüpft"
    End Select
    r = modDB.FindRow("tblKlauseln", "KlauselKey", key)
    If r > 0 Then
        ps = modDB.GetS("tblKlauseln", r, "Pruefstatus")
        If ps = "ENTWURF_UNGEPRUEFT" Then VerifText = VerifText & "; Klauseltext nicht anwaltlich geprüft"
    End If
End Function

Private Function NumBefore(ByVal text As String, ByVal wort As String) As Double
    Dim i As Long, j As Long, s As String
    i = InStr(1, text, wort, vbTextCompare)
    If i = 0 Then Exit Function
    j = i - 1
    Do While j > 0
        If Mid$(text, j, 1) = " " Then j = j - 1 Else Exit Do
    Loop
    Do While j > 0
        If InStr("0123456789,", Mid$(text, j, 1)) > 0 Then
            s = Mid$(text, j, 1) & s
            j = j - 1
        Else
            Exit Do
        End If
    Loop
    NumBefore = modUtil.ToNum(s)
End Function

' Prueft eine einzelne Klausel. Liefert die Anzahl der Feststellungen.
Public Function CheckClause(ByVal cid As Long, ByVal d As clsDict, ByVal ctx As clsDict, ByVal typ As String) As Long
    Dim t As String, lt As String, nr As Long, titel As String, thema As String, rg As String, vf As String, n As Long
    Dim b2c As Boolean, pct As Double, z As Double, preisThema As Boolean
    t = d.Gets("Text"): lt = LCase$(t)
    nr = CLng(d.GetN("Nr")): titel = d.Gets("Titel"): thema = d.Gets("Thema")
    rg = modLegalKB.ZitatListe(d.Gets("Rechtsgrundlagen"))
    vf = VerifText(d.Gets("Rechtsgrundlagen"), d.Gets("KlauselKey"))
    b2c = (typ = "B2C")

    ' 1 Pflichtangaben / offene Platzhalter
    If InStr(t, "{{") > 0 Or InStr(t, modContract.FEHLT) > 0 Then
        AddFinding cid, nr, titel, "VALIDIERUNG", "ROT", "Die Klausel enthält nicht befüllte Pflichtangaben. Unvollständige Regelungen sind unbestimmt und im Streitfall nicht durchsetzbar.", _
            "§ 307 Abs. 1 S. 2 BGB (Transparenz); §§ 133, 157 BGB", "Gegenseite bestreitet den Regelungsinhalt wegen Unbestimmtheit.", _
            "Fehlende Angaben im Vorgang bzw. in den Firmenstammdaten ergänzen und Entwurf neu erzeugen.", "", vf
        n = n + 1
    End If
    If d.Gets("KlauselKey") = "ANLAGE_1" Then
        CheckClause = n
        Exit Function
    End If

    ' 2 Pauschalierter Schadensersatz / Stornopauschalen
    If modUtil.InList(thema, "Stornierung|Nichterscheinen|Schadensersatz") Or (modUtil.HasAny(lt, "pauschal") And modUtil.HasAny(lt, "schaden|entschädigung|storn")) Then
        If modUtil.HasAny(lt, "pauschal|staffel|% ") And Not modUtil.HasAny(lt, "nachweis") Then
            AddFinding cid, nr, titel, "VALIDIERUNG", IIf(b2c, "ROT", "ORANGE"), _
                "Pauschalierter Ersatzanspruch ohne ausdrückliche Gestattung des Nachweises, dass kein oder ein wesentlich geringerer Schaden entstanden ist.", _
                IIf(b2c, "§ 309 Nr. 5 lit. b BGB", "§ 307 BGB i. V. m. der Wertung des § 309 Nr. 5 BGB"), _
                "Gesamte Pauschalierungsklausel unwirksam; Anspruch nur bei konkretem Schadensnachweis.", _
                "Gegenbeweis ausdrücklich gestatten.", _
                "Dem Auftraggeber bleibt der Nachweis gestattet, dass ein Schaden oder Anspruch überhaupt nicht oder nur in wesentlich niedrigerer Höhe als der Pauschale entstanden ist.", vf
            n = n + 1
        End If
        pct = modUtil.MaxPercent(t)
        If pct >= 100 Then
            AddFinding cid, nr, titel, "VALIDIERUNG", IIf(b2c, "ROT", "ORANGE"), _
                "Pauschale von " & modUtil.FmtPct(pct) & ": übersteigt regelmäßig den nach dem gewöhnlichen Lauf der Dinge zu erwartenden Schaden, da ersparte Aufwendungen (insbesondere Wareneinsatz) nicht berücksichtigt sind.", _
                IIf(b2c, "§ 309 Nr. 5 lit. a BGB", "§ 307 BGB i. V. m. der Wertung des § 309 Nr. 5 lit. a BGB") & "; §§ 537, 648 BGB", _
                "Pauschale sei überhöht und die Klausel insgesamt unwirksam.", "Staffel in den Unternehmensrichtlinien absenken (ersparte Aufwendungen abbilden).", "", vf
            n = n + 1
        ElseIf pct > modDB.CfgN("POL_STORNO_MAX_PROZENT_WARN") Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "ORANGE", "Pauschale von " & modUtil.FmtPct(pct) & " liegt über dem internen Schwellenwert; die Angemessenheit muss im Streitfall belegt werden können.", _
                IIf(b2c, "§ 309 Nr. 5 lit. a BGB", "§ 307 BGB"), "Pauschale übersteige den typischen Schaden.", "Kalkulation der ersparten Aufwendungen dokumentieren oder Staffel absenken.", "", vf
            n = n + 1
        End If
        If modUtil.HasAny(lt, "pauschal|staffel") And Not modUtil.HasAny(lt, "erspart|anderweitig") Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "GELB", "Die Klausel erwähnt weder ersparte Aufwendungen noch eine anderweitige Verwendung.", "§§ 537 Abs. 1, 648 S. 2 BGB", _
                "Anrechnung ersparter Aufwendungen werde vertraglich abgeschnitten.", "Hinweis auf Berücksichtigung ersparter Aufwendungen und anderweitiger Verwendung aufnehmen.", "", vf
            n = n + 1
        End If
    End If

    ' 3 Vertragsstrafe
    If modUtil.HasAny(lt, "vertragsstrafe") And Not modUtil.HasAny(lt, "vertragsstrafe ist nicht vereinbart|keine vertragsstrafe") Then
        If b2c Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "ROT", "Vertragsstrafe gegenüber einem Verbraucher für Nichtabnahme, Zahlungsverzug oder Lösung vom Vertrag.", "§ 309 Nr. 6 BGB", _
                "Klausel unwirksam.", "Vertragsstrafe streichen; stattdessen pauschalierten Schadensersatz mit Gegenbeweismöglichkeit verwenden.", "", vf
        Else
            AddFinding cid, nr, titel, "VALIDIERUNG", "GELB", "Vertragsstrafe im unternehmerischen Verkehr: Angemessenheit von Anlass und Höhe ist einzelfallabhängig.", "§§ 307, 339, 343 BGB; § 348 HGB (nicht in Datenbank verifiziert)", _
                "Unangemessene Höhe; fehlende Obergrenze.", "Höhe begrenzen und Anrechnung auf Schadensersatz regeln; anwaltlich prüfen lassen.", "", vf
        End If
        n = n + 1
    End If

    ' 4 Haftungsausschluss / -begrenzung
    If modUtil.HasAny(lt, "haftung") And modUtil.HasAny(lt, "ausgeschlossen|haftet nicht|keine haftung|haftung ist beschränkt|der höhe nach") Then
        If Not (modUtil.HasAll(lt, "vorsatz|grob") And modUtil.HasAny(lt, "leben") And modUtil.HasAny(lt, "körper|gesundheit")) _
           And Not modUtil.HasAny(lt, "regelungen dieses vertrags zur haftung|bleibt unberührt|bleiben unberührt") Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "ROT", "Haftungsausschluss bzw. -begrenzung ohne die zwingenden Ausnahmen für Vorsatz, grobe Fahrlässigkeit sowie Verletzung von Leben, Körper und Gesundheit.", _
                "§ 309 Nr. 7 lit. a und b BGB; im unternehmerischen Verkehr über § 307 BGB", "Gesamte Haftungsklausel unwirksam (keine geltungserhaltende Reduktion); unbeschränkte gesetzliche Haftung.", _
                "Ausnahmen ausdrücklich aufnehmen oder auf die zentrale Haftungsklausel verweisen.", "Standardklausel »Haftung« der Klauselbibliothek verwenden.", vf
            n = n + 1
        End If
    End If

    ' 5 Beweislast / Fiktionen
    If modUtil.HasAny(lt, "beweislast|gilt als genehmigt|gilt als anerkannt|gilt als zugegangen|gilt als abgenommen|bestätigt der auftraggeber, dass") Then
        AddFinding cid, nr, titel, "VALIDIERUNG", IIf(b2c, "ORANGE", "GELB"), "Beweislastregelung, Tatsachenbestätigung oder Erklärungs-/Zugangsfiktion.", _
            IIf(b2c, "§ 309 Nr. 12 BGB; § 308 Nr. 5 und 6 BGB", "§ 307 BGB"), "Unzulässige Verschiebung der Beweislast bzw. unwirksame Fiktion.", _
            "Fiktion streichen oder mit angemessener Frist und ausdrücklichem Hinweis ausgestalten; anwaltlich prüfen lassen.", "", vf
        n = n + 1
    End If

    ' 6 Gerichtsstand
    If modUtil.HasAny(lt, "gerichtsstand") And Not modUtil.HasAny(lt, "gerichtsstand gelten die gesetzlichen|keine gerichtsstandsvereinbarung") Then
        If b2c Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "ROT", "Gerichtsstandsvereinbarung gegenüber einem Verbraucher.", "§ 38 ZPO; § 307 BGB", _
                "Vereinbarung unwirksam; Verbraucher kann am gesetzlichen Gerichtsstand klagen/verklagt werden.", "Gerichtsstandsklausel entfernen (Variante für Verbraucher verwenden).", _
                "Für den Gerichtsstand gelten die gesetzlichen Vorschriften.", vf
            n = n + 1
        ElseIf ctx.GetN("KAUFMANN") <> 1 Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "ORANGE", "Gerichtsstandsvereinbarung, obwohl der Vertragspartner nicht als Kaufmann, juristische Person des öffentlichen Rechts oder öffentlich-rechtliches Sondervermögen erfasst ist.", _
                "§ 38 Abs. 1 ZPO", "Prorogation unwirksam.", "Kaufmannseigenschaft im Kundenstamm prüfen und dokumentieren oder Variante ohne Gerichtsstand verwenden.", "", vf
            n = n + 1
        End If
    End If

    ' 7 Verzugszinsen und Mahnpauschalen
    If modUtil.HasAny(lt, "prozentpunkte") Then
        z = NumBefore(t, "Prozentpunkte")
        If b2c And z > 5 Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "ROT", "Verzugszins von " & z & " Prozentpunkten über dem Basiszinssatz gegenüber einem Verbraucher übersteigt den gesetzlichen Satz.", "§ 288 Abs. 1 BGB; § 309 Nr. 5 BGB", _
                "Zinsklausel unwirksam.", "Auf die gesetzlichen Verzugsfolgen verweisen.", "Kommt der Auftraggeber in Zahlungsverzug, gelten die gesetzlichen Regelungen.", vf
            n = n + 1
        ElseIf (Not b2c) And z > 9 Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "ORANGE", "Verzugszins über dem gesetzlichen Satz für Entgeltforderungen im unternehmerischen Verkehr.", "§ 288 Abs. 2 BGB; § 307 BGB", _
                "Überhöhter Zinssatz.", "Auf die gesetzlichen Verzugsfolgen verweisen.", "", vf
            n = n + 1
        End If
    End If
    If modUtil.HasAny(lt, "mahngebühr|mahnkosten|mahnpauschale") And Not modUtil.HasAny(lt, "nachweis") Then
        AddFinding cid, nr, titel, "VALIDIERUNG", IIf(b2c, "ORANGE", "GELB"), "Pauschale Mahnkosten ohne Gegenbeweismöglichkeit.", "§ 309 Nr. 5 BGB", "Pauschale unwirksam.", "Gegenbeweis gestatten und Höhe an tatsächlichen Kosten orientieren.", "", vf
        n = n + 1
    End If

    ' 8 Formklauseln
    If modUtil.HasAny(lt, "schriftform") And modUtil.HasAny(lt, "gilt auch für die aufhebung|gilt auch für den verzicht|schriftformerfordernis selbst|auch für diese schriftformklausel") Then
        AddFinding cid, nr, titel, "VALIDIERUNG", "ORANGE", "Doppelte Schriftformklausel: erweckt den Eindruck, mündliche Individualabreden seien unwirksam.", "§ 305b BGB; § 307 BGB", _
            "Klausel unwirksam, da sie den Vorrang der Individualabrede verschleiert.", "Textform vorsehen und Vorrang individueller Abreden ausdrücklich klarstellen.", "Standardklausel »Vertragsänderungen« der Klauselbibliothek verwenden.", vf
        n = n + 1
    End If
    If b2c And modUtil.HasAny(lt, "bedarf der schriftform|bedürfen der schriftform|schriftlich zu erklären|schriftlich erfolgen|per einschreiben") _
       And Not modUtil.HasAny(lt, "ersetzt nicht die gesetzliche schriftform") Then
        AddFinding cid, nr, titel, "VALIDIERUNG", "ROT", "Für Erklärungen des Verbrauchers wird eine strengere Form als die Textform bzw. ein besonderes Zugangserfordernis verlangt.", "§ 309 Nr. 13 BGB", _
            "Formvorgabe unwirksam; Erklärung in Textform (z. B. E-Mail) genügt.", "Textform vorsehen.", "", vf
        n = n + 1
    End If

    ' 9 Aufrechnungsverbot
    If modUtil.HasAny(lt, "aufrechnung|aufrechnen") And Not modUtil.HasAll(lt, "unbestritten|rechtskräftig") Then
        AddFinding cid, nr, titel, "VALIDIERUNG", "ROT", "Aufrechnungsbeschränkung ohne Ausnahme für unbestrittene und rechtskräftig festgestellte Forderungen.", "§ 309 Nr. 3 BGB", _
            "Aufrechnungsverbot unwirksam.", "Ausnahmen aufnehmen.", "Standardklausel zur Aufrechnung der Klauselbibliothek verwenden.", vf
        n = n + 1
    End If

    ' 10 Preisanpassung
    If modUtil.HasAny(lt, "preisanpassung|preiserhöhung|preise zu erhöhen|preisänderung|preise anzupassen") Then
        If b2c And ctx.GetN("TAGE_BIS_EVENT") <= 122 Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "ROT", "Preiserhöhungsklausel bei Leistungserbringung innerhalb von vier Monaten nach Vertragsschluss gegenüber einem Verbraucher.", "§ 309 Nr. 1 BGB", _
                "Klausel unwirksam.", "Klausel streichen oder nur für Verträge mit längerer Vorlaufzeit verwenden.", "", vf
        Else
            AddFinding cid, nr, titel, "VALIDIERUNG", "GELB", "Preisanpassungsklausel: Voraussetzungen und Umfang müssen konkret und nachvollziehbar bestimmt sein; ggf. Lösungsrecht erforderlich.", "§ 307 Abs. 1 BGB", _
                "Intransparente, einseitige Preisanpassung.", "Anpassungskriterien (z. B. Kostenelemente) und Lösungsrecht regeln; anwaltlich prüfen lassen.", "", vf
        End If
        n = n + 1
    End If

    ' 11 Ueberraschende entgeltrelevante Regelung an unerwarteter Stelle
    If modUtil.InList(thema, "Schlussbestimmungen|Datenschutz|Hausrecht|Höhere Gewalt|Vertragsänderungen") Then
        If InStr(t, ChrW$(8364)) > 0 Or modUtil.HasAny(lt, "gebühr|zuschlag|kostenpauschale|bearbeitungspauschale") Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "ORANGE", "Entgeltrelevante Regelung unter der Überschrift »" & thema & "«, wo der Vertragspartner sie nicht erwartet.", "§ 305c Abs. 1 BGB", _
                "Klausel sei überraschend und nicht Vertragsbestandteil geworden.", "Entgeltregelung in den Abschnitt zu Preisen/Zahlung verschieben und im Leistungsverzeichnis ausweisen.", "", vf
            n = n + 1
        End If
    End If

    ' 12 Transparenz in preisrelevanten Klauseln
    preisThema = modUtil.InList(thema, "Mindestumsatz|Raummiete|Anzahlungen|Zahlungsfristen|Stornierung|Nichterscheinen|Veranstaltungsverlängerung|Sonderöffnungszeiten|Zusätzlicher Personalbedarf|Preise und Umsatzsteuer")
    If preisThema And modUtil.HasAny(lt, "nach billigem ermessen|nach eigenem ermessen|in angemessener höhe|angemessenen aufschlag|angemessene gebühr|nach aufwand zu den jeweils gültigen") Then
        AddFinding cid, nr, titel, "VALIDIERUNG", "GELB", "Unbestimmte Formulierung in einer entgeltrelevanten Klausel; Kosten müssen für den Vertragspartner kalkulierbar sein.", "§ 307 Abs. 1 S. 2 BGB", _
            "Verstoß gegen das Transparenzgebot.", "Konkreten Betrag oder nachvollziehbaren Berechnungsmaßstab nennen.", "", vf
        n = n + 1
    End If

    ' 13 Salvatorische Ersetzungsklausel
    If modUtil.HasAny(lt, "wirtschaftlich") And modUtil.HasAny(lt, "am nächsten kommt|nahe kommt|nahekommt") Then
        AddFinding cid, nr, titel, "VALIDIERUNG", "GELB", "Ersetzungsklausel: an die Stelle unwirksamer Bestimmungen tritt kraft Gesetzes das dispositive Recht.", "§ 306 Abs. 2 BGB", _
            "Ersetzungsfiktion unwirksam.", "Auf die gesetzlichen Vorschriften verweisen.", "", vf
        n = n + 1
    End If

    ' 14 Einseitiges Loesungsrecht des Verwenders
    If modUtil.HasAny(lt, "auftragnehmer") And modUtil.HasAny(lt, "jederzeit ohne angabe von gründen|ohne angabe von gründen zurücktreten|jederzeit vom vertrag zurücktreten|jederzeit absagen") Then
        AddFinding cid, nr, titel, "VALIDIERUNG", "ORANGE", "Rücktritts-/Absagerecht des Verwenders ohne sachlich gerechtfertigten und im Vertrag angegebenen Grund.", "§ 308 Nr. 3 BGB; § 307 BGB", _
            "Lösungsrecht unwirksam.", "Konkrete, sachlich gerechtfertigte Rücktrittsgründe benennen.", "", vf
        n = n + 1
    End If

    ' 15 Individualvereinbarung
    If d.GetN("Individuell") = 1 Then
        If HasAushandlung(modDB.GetS("tblVertraege", modContract.ContractRow(cid), "VorgangID")) Then
            AddFinding cid, nr, titel, "VALIDIERUNG", "GELB", "Als individuell gekennzeichnete Regelung; eine Aushandlung ist in der Vorgangsakte dokumentiert. Die Beweislast für das Aushandeln trägt der Verwender.", _
                "§ 305 Abs. 1 S. 3 BGB; § 305b BGB", "Bestreiten des Aushandelns; Regelung sei vorformuliert gestellt worden.", _
                "Dokumentation (Verhandlungsverlauf, Änderungswünsche des Kunden, Alternativen) aufbewahren.", "", vf
        Else
            AddFinding cid, nr, titel, "VALIDIERUNG", "ORANGE", "Regelung ist als individuelle Vereinbarung gekennzeichnet, ein tatsächliches Aushandeln ist aber nicht dokumentiert. Die bloße Bezeichnung als Individualvereinbarung genügt nicht; ohne Aushandeln unterliegt die Regelung der AGB-Kontrolle.", _
                "§ 305 Abs. 1 S. 3 BGB; §§ 307 ff. BGB", "Regelung sei AGB und halte der Inhaltskontrolle nicht stand.", _
                "Aushandlung in der Vorgangsakte dokumentieren (Journal-Typ »Aushandlung«) oder Inhalt an AGB-Maßstäben messen.", "", vf
        End If
        n = n + 1
    End If
    CheckClause = n
End Function

Public Function HasAushandlung(ByVal vid As String) As Boolean
    Dim rr As Variant
    For Each rr In modDB.RowsWhere("tblJournal", "VorgangID", vid)
        If modDB.GetS("tblJournal", CLng(rr), "Typ") = "Aushandlung" Then
            HasAushandlung = True
            Exit Function
        End If
    Next rr
End Function

Private Function HasThema(ByVal col As Collection, ByVal thema As String) As Boolean
    Dim d As Variant
    For Each d In col
        If d.Gets("Thema") = thema Then
            HasThema = True
            Exit Function
        End If
    Next d
End Function

' Pruefungen auf Vertragsebene (KlauselNr 0): Vollstaendigkeit, Widersprueche, Verbraucherschutz, Form.
Public Sub CheckContract(ByVal cid As Long, ByVal col As Collection, ByVal ctx As clsDict, ByVal typ As String, ByVal vid As String)
    Dim v As clsDict, k As clsDict, t As clsDict, p As Variant, raumRow As Long, b2c As Boolean, d As Variant, s As String, impact As String
    Set v = modAgreement.GetVorgang(vid)
    Set k = modAgreement.KundeOf(vid)
    Set t = modCatalog.Totals(vid)
    b2c = (typ = "B2C")

    ' Fehlende Vertragsbestandteile
    For Each p In Split("Präambel und Parteien|Vertragsgegenstand|Leistungsumfang|Zahlungsfristen|Stornierung|Haftung|Schlussbestimmungen", "|")
        If Not HasThema(col, CStr(p)) Then
            AddFinding cid, 0, "Vollständigkeit", "VALIDIERUNG", "ORANGE", "Wesentlicher Vertragsbestandteil fehlt: " & CStr(p) & ".", "§§ 145 ff., 154 BGB", _
                "Regelungslücke; es gilt dispositives Gesetzesrecht.", "Klauselbibliothek prüfen (aktive Klausel zum Thema vorhanden?) und Entwurf neu erzeugen."
        End If
    Next p
    If Not HasThema(col, "Datenschutz") Then
        AddFinding cid, 0, "Vollständigkeit", "VALIDIERUNG", "GELB", "Kein Datenschutzhinweis im Vertrag.", "Art. 13 DSGVO", "Verletzung von Informationspflichten.", "Datenschutzklausel aufnehmen und Datenschutzinformation aushändigen."
    End If
    ' Durch Leistungen geforderte Regelungen
    For Each p In Split(modCatalog.ForcedThemes(vid), "|")
        If Len(CStr(p)) > 0 Then
            If Not HasThema(col, CStr(p)) Then
                AddFinding cid, 0, "Leistungsbezogene Regelung", "VALIDIERUNG", "ORANGE", "Eine gewählte Leistung erfordert eine Regelung zum Thema »" & CStr(p) & "«, die im Vertrag fehlt (Voraussetzung im Vorgang nicht gesetzt).", _
                    "§ 307 Abs. 1 S. 2 BGB", "Leistung ohne vertragliche Rahmenbedingungen.", "Zugehörige Angaben im Vorgang ergänzen (z. B. Exklusivnutzung, Mindestumsatz, Sonderöffnung)."
            End If
        End If
    Next p
    ' Pflichtdaten
    If t.GetN("Anzahl") = 0 Then
        AddFinding cid, 0, "Leistungen", "VALIDIERUNG", "ROT", "Es sind keine Leistungen ausgewählt; das Leistungsverzeichnis ist leer.", "§§ 145 ff. BGB (Bestimmtheit)", "Kein bestimmbarer Vertragsinhalt, kein bezifferbarer Vergütungsanspruch.", "Leistungen im Beratungskatalog auswählen."
    End If
    If Not modUtil.HasDate(v.Item("Datum")) Then
        AddFinding cid, 0, "Termin", "VALIDIERUNG", "ROT", "Veranstaltungsdatum fehlt.", "§§ 145 ff. BGB", "Leistungszeit unbestimmt.", "Datum erfassen."
    ElseIf CDate(v.GetD("Datum")) < Date Then
        AddFinding cid, 0, "Termin", "VALIDIERUNG", "ORANGE", "Das Veranstaltungsdatum liegt in der Vergangenheit.", "", "Widerspruch zwischen Vertragsdatum und Leistungszeit.", "Datum prüfen."
    End If
    ' Widersprueche
    If v.GetN("MindestPersonen") > v.GetN("Personen") And v.GetN("Personen") > 0 Then
        AddFinding cid, 0, "Widerspruch", "VALIDIERUNG", "ROT", "Die garantierte Mindestpersonenzahl (" & v.GetN("MindestPersonen") & ") übersteigt die Personenzahl (" & v.GetN("Personen") & ").", "§ 305c Abs. 2 BGB (Unklarheitenregel)", _
            "Widersprüchliche Angaben gehen zulasten des Verwenders.", "Personenzahlen korrigieren."
    End If
    raumRow = modDB.FindRow("tblRaeume", "ID", v.GetN("RaumID"))
    If raumRow > 0 Then
        If v.GetN("Personen") > modDB.GetN("tblRaeume", raumRow, "KapazitaetMax") And modDB.GetN("tblRaeume", raumRow, "KapazitaetMax") > 0 Then
            AddFinding cid, 0, "Widerspruch", "VALIDIERUNG", "ORANGE", "Die Personenzahl übersteigt die hinterlegte Raumkapazität.", "§ 275 BGB; öffentlich-rechtliche Vorgaben (Versammlungsstätten, Brandschutz) im Einzelfall prüfen", _
                "Leistung in vereinbarter Form nicht erbringbar; Schadensersatzrisiko.", "Raum oder Personenzahl anpassen."
        End If
    End If
    If v.GetN("AnzahlungProzent") > 0 Then
        If Not modUtil.HasDate(v.Item("AnzahlungFaellig")) Then
            AddFinding cid, 0, "Zahlungsbedingungen", "VALIDIERUNG", "ORANGE", "Anzahlung vereinbart, aber kein Fälligkeitstermin erfasst.", "§ 271 BGB; § 307 Abs. 1 S. 2 BGB", "Fälligkeit unklar; Verzug nicht ohne Weiteres begründbar.", "Fälligkeitsdatum der Anzahlung erfassen."
        ElseIf modUtil.HasDate(v.Item("Datum")) Then
            If CDate(v.GetD("AnzahlungFaellig")) > CDate(v.GetD("Datum")) Then
                AddFinding cid, 0, "Widerspruch", "VALIDIERUNG", "ORANGE", "Die Anzahlung wird erst nach dem Veranstaltungstermin fällig.", "", "Widersprüchliche Zahlungsregelung.", "Fälligkeit vor den Veranstaltungstermin legen."
            End If
        End If
        If b2c And v.GetN("AnzahlungProzent") > modDB.CfgN("POL_ANZAHLUNG_MAX_B2C") Then
            AddFinding cid, 0, "Zahlungsbedingungen", "VALIDIERUNG", "GELB", "Hohe Vorleistung des Verbrauchers (" & modUtil.FmtPct(v.GetN("AnzahlungProzent")) & ").", "§ 307 Abs. 1 BGB; § 320 BGB", _
                "Unangemessene Vorleistungspflicht ohne Sicherheit.", "Anzahlung reduzieren oder sachlich begründen (z. B. hoher Fremdleistungsanteil)."
        End If
    End If
    If v.GetN("ZahlungszielTage") <= 0 Then
        AddFinding cid, 0, "Zahlungsbedingungen", "VALIDIERUNG", "ORANGE", "Kein Zahlungsziel erfasst.", "§§ 271, 286 BGB", "Fälligkeit und Verzugseintritt unklar.", "Zahlungsziel in Tagen erfassen."
    End If
    If v.GetN("Anrechnung") = 1 And (ctx.GetN("RAUMMIETE") <= 0 Or ctx.GetN("MINDESTUMSATZ") <= 0) Then
        AddFinding cid, 0, "Widerspruch", "VALIDIERUNG", "ORANGE", "Anrechnung der Raummiete ist aktiviert, es fehlt aber Raummiete oder Umsatzschwelle.", "§ 307 Abs. 1 S. 2 BGB", "Abrechnungsmodell unbestimmt.", "Raummiete und Schwellenwert erfassen oder Anrechnung deaktivieren."
    End If
    If v.GetN("Abrechnungsmodell") = 2 And ctx.GetN("RAUMMIETE") > 0 Then
        AddFinding cid, 0, "Widerspruch", "VALIDIERUNG", "GELB", "Abrechnungsmodell »Mindestumsatz ohne Raummiete«, das Leistungsverzeichnis enthält aber eine Raummiete.", "", "Widerspruch zwischen Absprache und Vertrag.", "Modell oder Positionen angleichen."
    End If
    If v.GetN("Exklusiv") = 1 And Not HasThema(col, "Exklusivnutzung") Then
        AddFinding cid, 0, "Vollständigkeit", "VALIDIERUNG", "ORANGE", "Exklusive Raumnutzung vereinbart, aber keine Klausel zur Exklusivnutzung enthalten.", "", "Umfang der Exklusivität unklar.", "Klauselbibliothek prüfen."
    End If
    ' Verbraucherschutz
    If b2c Then
        If ctx.Gets("ABSCHLUSSORT") <> "GESCHAEFTSRAUM" Then
            AddFinding cid, 0, "Verbraucherschutz", "VALIDIERUNG", IIf(HasThema(col, "Widerrufsrecht"), "GELB", "ORANGE"), _
                "Vertragsschluss außerhalb von Geschäftsräumen bzw. im Fernabsatz: Widerrufsrecht und vorvertragliche Informationspflichten sind zu prüfen. Für termingebundene Bewirtungs- und Freizeitleistungen kann eine gesetzliche Ausnahme vom Widerrufsrecht bestehen; ihre Voraussetzungen sind im Einzelfall festzustellen.", _
                "§§ 312b, 312c, 312g Abs. 2 Nr. 9, 355 BGB; Art. 246a EGBGB", "Widerruf des Vertrags; verlängerte Widerrufsfrist bei fehlender Belehrung.", _
                "Vertrag möglichst in den Geschäftsräumen schließen; andernfalls Informationspflichten erfüllen und Ausnahme anwaltlich bestätigen lassen."
        End If
        If InStr(ctx.Gets("P_GESAMTPREIS"), "inkl. USt") = 0 Then
            AddFinding cid, 0, "Preisangaben", "VALIDIERUNG", "ROT", "Gegenüber Verbrauchern ist der Gesamtpreis einschließlich Umsatzsteuer anzugeben.", "§ 3 PAngV", "Verstoß gegen Preisangabenrecht; Abmahnrisiko.", "Bruttopreise ausweisen."
        End If
    ElseIf Len(Trim$(k.Gets("Vertreter"))) = 0 Then
        AddFinding cid, 0, "Vertretung", "VALIDIERUNG", "GELB", "Für den Geschäftskunden ist keine vertretungsberechtigte Person erfasst.", "§§ 164 ff. BGB", "Bestreiten der Vertretungsmacht des Unterzeichners.", "Vertretungsberechtigte Person und Funktion erfassen; ggf. Vollmacht vorlegen lassen."
    End If
    ' Absprachen nach Erstellung geaendert
    If cid = modContract.LatestContractId(vid) Then
        impact = modContract.ChangeImpactText(vid)
        If Len(impact) > 0 Then
            AddFinding cid, 0, "Aktualität", "VALIDIERUNG", "ORANGE", "Absprachen oder Leistungen wurden nach Erstellung dieser Version geändert. Betroffene Vertragsbestandteile:" & vbLf & impact, "", _
                "Widerspruch zwischen dokumentierter Absprache und Vertragsinhalt.", "Neue Vertragsversion bzw. Nachtrag erzeugen."
        End If
    End If
    ' Form / Signatur (Hinweis)
    AddFinding cid, 0, "Form und Signatur", "VALIDIERUNG", "GELB", _
        "Für diesen Vertragstyp ist nach den hinterlegten Regeln keine gesetzliche Schriftform bekannt. Die Unterschrift auf dem Touchscreen ist eine einfache elektronische Signatur; sie ist keine qualifizierte elektronische Signatur und ersetzt nicht die gesetzliche Schriftform. Ihr Beweiswert unterliegt der freien richterlichen Beweiswürdigung.", _
        "§§ 126, 126a, 126b, 127 BGB; Art. 3 Nr. 10-12, Art. 25 Verordnung (EU) Nr. 910/2014; § 286 ZPO", _
        "Bestreiten der Urheberschaft der Unterschrift.", "Vertragskopie unmittelbar per E-Mail an den Kunden senden (Versandprotokoll), Anzahlung als Bestätigungshandlung anfordern, bei hohem Auftragswert zusätzlich Papierunterschrift oder qualifizierte Signatur erwägen."
End Sub

' Fuehrt die vollstaendige Pruefung einer Vertragsversion durch. Rueckgabe: schlechteste Stufe.
Public Function Run(ByVal cid As Long) As String
    Dim c As clsDict, col As Collection, ctx As clsDict, d As Variant, typ As String, vid As String, n As Long, st As String
    modContract.AssertEditable cid
    Set c = modContract.GetContract(cid)
    vid = c.Gets("VorgangID")
    typ = modUtil.Nz(c.Gets("Kundentyp"), "B2C")
    Set ctx = modContract.BuildContext(vid)
    Set col = modContract.StoredClauses(cid)
    ClearFindings cid, "VALIDIERUNG"
    For Each d In col
        n = CheckClause(cid, d, ctx, typ)
        If n = 0 And d.Gets("KlauselKey") <> "ANLAGE_1" Then
            st = modLegalKB.StatusOfList(d.Gets("Rechtsgrundlagen"))
            If st = "OK" Then
                AddFinding cid, CLng(d.GetN("Nr")), d.Gets("Titel"), "VALIDIERUNG", "GRUEN", "Keine Auffälligkeit anhand der geprüften Grundlagen.", _
                    modLegalKB.ZitatListe(d.Gets("Rechtsgrundlagen")), "", "", "", VerifText(d.Gets("Rechtsgrundlagen"), d.Gets("KlauselKey"))
            Else
                AddFinding cid, CLng(d.GetN("Nr")), d.Gets("Titel"), "VALIDIERUNG", "GRAU", _
                    "Die Regelprüfung ergab keine Auffälligkeit; die zugeordneten Rechtsgrundlagen sind jedoch nicht (aktuell) verifiziert. Eine Aussage zur Rechtslage ist daher nicht möglich.", _
                    modLegalKB.ZitatListe(d.Gets("Rechtsgrundlagen")), "", "Rechtsgrundlagen in der Rechtsdatenbank gegen die amtliche Quelle prüfen und als geprüft dokumentieren.", "", _
                    VerifText(d.Gets("Rechtsgrundlagen"), d.Gets("KlauselKey"))
            End If
        End If
    Next d
    CheckContract cid, col, ctx, typ, vid
    If c.Gets("Status") = "Entwurf" Then modDB.SetV "tblVertraege", modContract.ContractRow(cid), "Status", "Geprüft"
    Run = WorstLevel(cid)
    modAudit.LogEvent "VERTRAGSPRUEFUNG", "Vertrag", CStr(cid), "Ergebnis " & Run
End Function

' Textdarstellung der Feststellungen einer Instanz (nur interner Modus).
Public Function Report(ByVal cid As Long, ByVal instanz As String, Optional ByVal nurNr As Long = -1) As String
    Dim rr As Variant, r As Long, s As String
    For Each rr In modDB.RowsWhere("tblPruefung", "VertragID", cid)
        r = CLng(rr)
        If modDB.GetS("tblPruefung", r, "Instanz") = instanz And (nurNr < 0 Or CLng(modDB.GetN("tblPruefung", r, "KlauselNr")) = nurNr) Then
            s = s & "[" & modDB.GetS("tblPruefung", r, "Stufe") & "] " & IIf(modDB.GetN("tblPruefung", r, "KlauselNr") > 0 And modDB.GetN("tblPruefung", r, "KlauselNr") < 900, ChrW$(167) & " " & modDB.GetN("tblPruefung", r, "KlauselNr") & " ", "") & modDB.GetS("tblPruefung", r, "Titel") & vbLf
            s = s & "Begründung: " & modDB.GetS("tblPruefung", r, "Begruendung") & vbLf
            If Len(modDB.GetS("tblPruefung", r, "Rechtsgrundlage")) > 0 Then s = s & "Rechtsgrundlage: " & modDB.GetS("tblPruefung", r, "Rechtsgrundlage") & vbLf
            If Len(modDB.GetS("tblPruefung", r, "Angriffspunkte")) > 0 Then s = s & "Angriffspunkte: " & modDB.GetS("tblPruefung", r, "Angriffspunkte") & vbLf
            If Len(modDB.GetS("tblPruefung", r, "Vorschlag")) > 0 Then s = s & "Verbesserung: " & modDB.GetS("tblPruefung", r, "Vorschlag") & vbLf
            If Len(modDB.GetS("tblPruefung", r, "Alternative")) > 0 Then s = s & "Alternative Formulierung: " & modDB.GetS("tblPruefung", r, "Alternative") & vbLf
            s = s & "Prüfdatum: " & modUtil.FmtDate(modDB.GetV("tblPruefung", r, "Pruefdatum"))
            If Len(modDB.GetS("tblPruefung", r, "Verifizierung")) > 0 Then s = s & " | Verifizierung: " & modDB.GetS("tblPruefung", r, "Verifizierung")
            s = s & vbLf & vbLf
        End If
    Next rr
    If Len(s) > 0 Then s = s & DISCLAIMER
    Report = s
End Function
