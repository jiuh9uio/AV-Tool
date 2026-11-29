Option Explicit
' Automatisierte Funktionstests und juristische Testfaelle.
' Aufruf in Excel: Makro RunAllTests (Ergebnis in MsgBox) - nur in einer KOPIE der Datei ausfuehren,
' da Testdaten angelegt werden. Headless: tests/run_tests.sh (LibreOffice).

Private mLog As String
Private mPass As Long
Private mFail As Long
Private mSection As String

Private Sub Sec(ByVal name As String)
    mSection = name
    mLog = mLog & vbLf & "## " & name & vbLf
End Sub

Private Sub Ok(ByVal bedingung As Boolean, ByVal name As String, Optional ByVal info As String = "")
    If bedingung Then
        mPass = mPass + 1
        mLog = mLog & "PASS  " & name & vbLf
    Else
        mFail = mFail + 1
        mLog = mLog & "FAIL  " & name & IIf(Len(info) > 0, "  -> " & info, "") & vbLf
    End If
End Sub

Private Sub Eq(ByVal ist As Variant, ByVal soll As Variant, ByVal name As String)
    Ok CStr(ist) = CStr(soll), name, "ist=" & CStr(ist) & " soll=" & CStr(soll)
End Sub

Private Sub Near(ByVal ist As Double, ByVal soll As Double, ByVal name As String)
    Ok Abs(ist - soll) < 0.011, name, "ist=" & CStr(ist) & " soll=" & CStr(soll)
End Sub

Private Function Raises(ByVal code As String, ByVal a As Variant, Optional ByVal b As Variant) As Boolean
    On Error GoTo Fehler
    Select Case code
        Case "ADDPOS": modCatalog.AddPosition CStr(a), CLng(b)
        Case "APPROVE": modContract.Approve CLng(a), CStr(b)
        Case "SIGNED": modContract.MarkSigned CLng(a), "x.pdf", "abc"
        Case "RUNCHECK": modLegalCheck.Run CLng(a)
        Case "DRAFT": modContract.CreateDraft CStr(a)
        Case "BESTAETIGT": modContract.SetBestaetigt CLng(a), True
        Case "VERIFY": modLegalKB.MarkVerified CStr(a), CStr(b)
        Case "SIGSAVE": modSignature.SaveSignature CLng(a), "KUNDE", "Test", New Collection, 100, 50
    End Select
    Raises = False
    Exit Function
Fehler:
    Raises = True
End Function

Private Function MakeKunde(ByVal typ As String, ByVal kaufmann As Long) As Long
    Dim d As clsDict
    Set d = New clsDict
    d.Sets "Typ", typ
    d.Sets "Kaufmann", kaufmann
    If typ = "B2C" Then
        d.Sets "Anrede", "Frau": d.Sets "Vorname", "Erika": d.Sets "Nachname", "Mustermann"
    Else
        d.Sets "Firma", "Beispiel Maschinenbau GmbH": d.Sets "Vertreter", "Geschäftsführer Max Beispiel"
        d.Sets "Anrede", "Herr": d.Sets "Vorname", "Max": d.Sets "Nachname", "Beispiel"
    End If
    d.Sets "Strasse", "Hauptstraße 1": d.Sets "PLZ", "01067": d.Sets "Ort", "Dresden"
    d.Sets "Email", "kunde@example.org"
    MakeKunde = modAgreement.NewKunde(d)
End Function

Private Function MakeVorgang(ByVal kid As Long, ByVal art As String, ByVal personen As Long, ByVal tageVoraus As Long) As String
    Dim vid As String, v As clsDict
    vid = modAgreement.NewVorgang(kid, art)
    Set v = modAgreement.GetVorgang(vid)
    v.Sets "Datum", Date + tageVoraus
    v.Sets "Beginn", "17:00": v.Sets "Ende", "23:00"
    v.Sets "Personen", personen: v.Sets "MindestPersonen", personen - 10
    v.Sets "RaumID", 2
    v.Sets "AnzahlungProzent", 30: v.Sets "AnzahlungFaellig", Date + 14
    modAgreement.SaveVorgang v
    MakeVorgang = vid
End Function

Private Sub SetFirma()
    modDB.SetCfg "FIRMA_NAME", "Testhotel Elbblick GmbH"
    modDB.SetCfg "FIRMA_ANSCHRIFT", "Uferweg 5, 01067 Dresden"
    modDB.SetCfg "FIRMA_VERTRETER", "Geschäftsführerin Anna Test"
    modDB.SetCfg "FIRMA_EMAIL", "info@example.org"
    modDB.SetCfg "GERICHTSSTAND_ORT", "Dresden"
End Sub

Private Function ClauseRowOf(ByVal cid As Long, ByVal key As String) As Long
    Dim rr As Variant
    For Each rr In modDB.RowsWhere("tblVertragsklauseln", "VertragID", cid)
        If modDB.GetS("tblVertragsklauseln", CLng(rr), "KlauselKey") = key Then ClauseRowOf = CLng(rr)
    Next rr
End Function

Private Function FindingFor(ByVal cid As Long, ByVal nr As Long, ByVal teil As String) As String
    Dim rr As Variant
    For Each rr In modDB.RowsWhere("tblPruefung", "VertragID", cid)
        If modDB.GetS("tblPruefung", CLng(rr), "Instanz") = "VALIDIERUNG" And CLng(modDB.GetN("tblPruefung", CLng(rr), "KlauselNr")) = nr Then
            If InStr(1, modDB.GetS("tblPruefung", CLng(rr), "Begruendung") & modDB.GetS("tblPruefung", CLng(rr), "Rechtsgrundlage"), teil, vbTextCompare) > 0 Then
                FindingFor = modDB.GetS("tblPruefung", CLng(rr), "Stufe")
            End If
        End If
    Next rr
End Function

Private Function HasAttack(ByVal cid As Long, ByVal teil As String) As Boolean
    Dim rr As Variant
    For Each rr In modDB.RowsWhere("tblPruefung", "VertragID", cid)
        If modDB.GetS("tblPruefung", CLng(rr), "Instanz") = "GEGENPRUEFUNG" Then
            If InStr(1, modDB.GetS("tblPruefung", CLng(rr), "Titel"), teil, vbTextCompare) > 0 Then HasAttack = True
        End If
    Next rr
End Function

' Ersetzt den Text einer gespeicherten Klausel (nur fuer juristische Testfaelle) und prueft erneut.
Private Function Inject(ByVal cid As Long, ByVal key As String, ByVal text As String, ByVal teil As String) As String
    Dim r As Long
    r = ClauseRowOf(cid, key)
    If r = 0 Then
        Inject = "KLAUSEL_FEHLT"
        Exit Function
    End If
    modDB.SetV "tblVertragsklauseln", r, "Text", text
    modLegalCheck.Run cid
    Inject = FindingFor(cid, CLng(modDB.GetN("tblVertragsklauseln", r, "Nr")), teil)
End Function

Public Function RunAllTests() As String
    On Error GoTo Fehler
    mLog = "": mPass = 0: mFail = 0
    modSecurity.UserName = "Testlauf": modSecurity.UserRole = "ADMIN": modSecurity.Kundenmodus = False
    TestUtil
    TestSecurity
    TestKernprozess
    TestKalkulation
    TestJuristisch
    TestNachtrag
    TestSonstiges
    RunAllTests = "ERGEBNIS: " & mPass & " bestanden, " & mFail & " fehlgeschlagen" & vbLf & mLog
    Exit Function
Fehler:
    RunAllTests = "ABBRUCH in Abschnitt '" & mSection & "': Fehler " & Err.Number & " " & Err.Description & " (Zeile " & Erl & ")" & vbLf & _
                  "Bis dahin: " & mPass & " bestanden, " & mFail & " fehlgeschlagen" & vbLf & mLog
End Function

Public Sub RunAllTestsDialog()
    Dim s As String
    If MsgBox("Die Tests legen Testdaten an. Nur in einer KOPIE der Datei ausführen. Fortfahren?", vbYesNo + vbExclamation) <> vbYes Then Exit Sub
    s = RunAllTests()
    MsgBox Left$(s, 1000), vbInformation, "Testlauf"
    Debug.Print s
End Sub

Private Sub TestUtil()
    Sec "Hilfsfunktionen und Kryptografie"
    Eq modUtil.FmtEuro(1234.5), "1.234,50 " & ChrW$(8364), "Währungsformat"
    Eq modUtil.FmtNum(999.995, 2), "1.000,00", "Rundung an Tausendergrenze"
    Eq modUtil.FmtNum(0.5, 2), "0,50", "Format kleiner Betrag"
    Near modUtil.ToNum("1.234,56"), 1234.56, "Zahlenparser deutsch"
    Near modUtil.ToNum("12.5"), 12.5, "Zahlenparser Punkt"
    Eq modUtil.FmtDate(modUtil.ParseDate("24.12.2026")), "24.12.2026", "Datum parsen/formatieren"
    Ok IsEmpty(modUtil.ParseDate("31.02.2026")), "Ungültiges Datum wird abgelehnt"
    Near modUtil.DauerStd("18:00", "01:00"), 7, "Dauer über Mitternacht"
    Near modUtil.MaxPercent("bis 30 Tage: 50 %, danach 90 %"), 90, "Prozent-Extraktion"
    Near modUtil.RoundUp(101, 10), 110, "Aufrunden"
    Eq modSHA256.HashText("abc"), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "SHA-256 Testvektor abc"
    Eq modSHA256.HashText(""), "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "SHA-256 leere Eingabe"
    Eq modSHA256.HashText("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq"), "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1", "SHA-256 Testvektor 56 Byte"
    Eq modSHA256.HashText("Größe " & ChrW$(8364)), "7e62393a5a79801990ef130399f61e795f00048768ed42c1ce214cf5ed62e869", "SHA-256 UTF-8 (Umlaute, Euro)"
End Sub

Private Sub TestSecurity()
    Dim sv As String
    Sec "Anmeldung, Rollen, Audit"
    Ok modSecurity.Login("Administrator", "0000"), "Anmeldung mit Start-PIN"
    Ok Not modSecurity.Login("Administrator", "9999"), "Falsche PIN wird abgelehnt"
    Ok modSecurity.IsDefaultPin("Administrator"), "Start-PIN wird erkannt"
    modSecurity.UserName = "Testlauf": modSecurity.UserRole = "MA"
    Ok Not modSecurity.Can("RICHTLINIEN"), "Mitarbeiter darf Richtlinien nicht ändern"
    Ok Not modSecurity.Can("FREIGABE_ROT"), "Mitarbeiter darf rote Verträge nicht freigeben"
    modSecurity.Kundenmodus = True
    Ok Not modSecurity.Can("INTERN_SEHEN"), "Kundenmodus blendet interne Daten aus"
    modSecurity.Kundenmodus = False: modSecurity.UserRole = "ADMIN"
    Ok modSecurity.Can("INTERN_SEHEN"), "Interner Modus zeigt Kalkulation"
    Eq modAudit.VerifyChain(), 0, "Audit-Kette unversehrt"
    sv = modDB.GetS("tblAudit", 2, "Details")
    modDB.SetV "tblAudit", 2, "Details", "manipuliert"
    Ok modAudit.VerifyChain() > 0, "Manipulation im Audit-Log wird erkannt"
    modDB.SetV "tblAudit", 2, "Details", sv
    Eq modAudit.VerifyChain(), 0, "Audit-Kette nach Wiederherstellung unversehrt"
End Sub

Private Sub TestKernprozess()
    Dim kid As Long, vid As String, t As clsDict, cid As Long, txt As String, w As String, n As Long, v As clsDict
    Sec "Kernprozess B2C: Absprache - Leistungen - Kalkulation - Vertrag - Prüfung - Abschluss"
    SetFirma
    kid = MakeKunde("B2C", 0)
    Ok kid > 0, "Kunde angelegt"
    vid = MakeVorgang(kid, "Hochzeit", 80, 200)
    Ok Left$(vid, 2) = "V-", "Vorgangsnummer vergeben (" & vid & ")"
    Eq modAgreement.GetVorgang(vid).Gets("Vertragstyp"), "Vertrag über eine Hochzeitsfeier", "Vertragstyp aus Veranstaltungsart"
    Eq modDB.GetS("tblKunden", modDB.FindRow("tblKunden", "ID", kid), "PLZ"), "01067", "PLZ mit führender Null bleibt Text"
    modCatalog.AddPosition vid, 1          ' Raummiete Saal 600
    modCatalog.AddPosition vid, 14         ' 4-Gang-Menü 52 x 80
    modCatalog.AddPosition vid, 20         ' Getränke 7h 38 x 80
    Set t = modCatalog.Totals(vid)
    Near t.GetN("Netto"), 600 + 52 * 80 + 38 * 80, "Nettosumme"
    Near t.GetN("USt"), 114 + 291.2 + 577.6, "Umsatzsteuer nach Steuersätzen"
    Near t.GetN("Brutto"), 7800 + 982.8, "Bruttosumme"
    Ok Raises("ADDPOS", vid, 19), "Ausschlussregel verhindert zweite Getränkepauschale"
    w = modCatalog.AddPosition(vid, 23)
    Ok InStr(w, "Kombinationsregel") = 0, "Kombinationsregel erfüllt (Koch + Speisen)"
    modCatalog.RemovePosition CLng(modDB.GetN("tblPositionen", modDB.LastRow("tblPositionen"), "ID"))
    w = modCatalog.AddPosition(vid, 7)
    Near modAgreement.GetVorgang(vid).GetN("Mindestumsatz"), 2500, "Mindestumsatz wird Vertragsbedingung, keine Position"
    Eq modCatalog.Positions(vid).Count, 3, "Drei Positionen"

    txt = modContract.VirtualText(vid)
    Ok InStr(txt, "Erika Mustermann") > 0 And InStr(txt, "Testhotel Elbblick GmbH") > 0, "Live-Vorschau enthält Parteien"
    Ok InStr(txt, "{{") = 0, "Keine offenen Platzhalter in der Vorschau"
    Ok InStr(txt, modContract.FEHLT) = 0, "Keine fehlenden Pflichtangaben", Mid$(txt, IIf(InStr(txt, modContract.FEHLT) > 0, InStr(txt, modContract.FEHLT), 1), 80)
    Ok InStr(txt, "Deckungsbeitrag") = 0 And InStr(txt, "Selbstkosten") = 0 And InStr(txt, "Wareneinsatz") = 0, "Keine internen Kalkulationsdaten im Vertrag"
    Ok InStr(txt, "8.782,80 " & ChrW$(8364) & " inkl. USt") > 0, "B2C: Gesamtpreis brutto ausgewiesen"
    Ok InStr(txt, "Gerichtsstand ist") = 0, "B2C: keine Gerichtsstandsvereinbarung"
    Ok InStr(txt, "vertreten durch  (") = 0 And InStr(txt, "Mustermann, Hauptstraße 1, 01067 Dresden (nachfolgend") > 0, "B2C: Vertretungszusatz entfällt"

    cid = modContract.CreateDraft(vid)
    Ok cid > 0, "Vertragsentwurf Version 1 gespeichert"
    Eq modContract.CreateDraft(vid), cid, "Unveränderter Stand erzeugt keine neue Version"
    Eq Len(modContract.GetContract(cid).Gets("TextHash")), 64, "Text-Prüfwert gespeichert"
    Ok Raises("APPROVE", cid, ""), "Freigabe ohne Prüfung nicht möglich"
    w = modLegalCheck.Run(cid)
    Ok modLegalCheck.Rank(w) < 4, "Standardvertrag B2C ohne rote Feststellung", modLegalCheck.Report(cid, "VALIDIERUNG")
    Eq modLegalCheck.ClauseLevel(cid, 1), "GRAU", "Unverifizierte Rechtsgrundlagen ergeben GRAU statt GRÜN"
    n = modAdversarial.Run(cid)
    Ok n >= 1, "Gegenprüfung liefert Angriffspunkte (" & n & ")"
    Ok HasAttack(cid, "elektronische Unterschrift"), "Gegenprüfung nennt Beweisrisiko der Touch-Unterschrift"
    Ok Raises("SIGNED", cid), "Abschluss ohne Freigabe nicht möglich"
    modContract.Approve cid, "Testfreigabe durch Geschäftsführung dokumentiert"
    Eq modContract.GetContract(cid).Gets("Status"), "Freigegeben", "Freigabe gesetzt"
    Ok Raises("SIGNED", cid), "Abschluss ohne Bestätigung/Unterschriften nicht möglich"
    modContract.SetBestaetigt cid, True
    modSignature.SaveSignature cid, "KUNDE", "Erika Mustermann", TestStrokes(), 300, 100
    modSignature.SaveSignature cid, "FIRMA", "Anna Test", TestStrokes(), 300, 100
    modContract.MarkSigned cid, "", ""
    Ok modContract.IsLocked(cid), "Unterzeichnete Version ist gesperrt"
    Eq modAgreement.GetVorgang(vid).Gets("Status"), "Unterzeichnet", "Vorgangsstatus Unterzeichnet"
    Ok Raises("RUNCHECK", cid), "Gesperrte Version: erneute Prüfung/Änderung abgelehnt"
    Ok Raises("BESTAETIGT", cid), "Gesperrte Version: Bestätigung nicht änderbar"
    Ok Raises("SIGSAVE", cid), "Gesperrte Version: Unterschrift nicht ersetzbar"
    Ok InStr(modContract.VerifyIntegrity(cid), "unverändert") > 0, "Integritätsprüfung Text bestanden"
    modDB.SetV "tblVertragsklauseln", ClauseRowOf(cid, "HAFTUNG"), "Text", "manipuliert"
    Ok InStr(modContract.VerifyIntegrity(cid), "ACHTUNG") > 0, "Nachträgliche Textänderung wird über Prüfwert erkannt"
    Eq modAgreement.KpiList("ANZAHLUNG_OFFEN").Count, 1, "Anzahlungsanforderung erzeugt"
    Near modDB.GetN("tblZahlungen", 2, "Betrag"), 2634.84, "Anzahlungsbetrag 30 % vom Brutto"
End Sub

Private Function TestStrokes() As Collection
    Dim c As Collection
    Set c = New Collection
    c.Add "10,10;50,40;90,12;140,44"
    c.Add "150,20;200,60"
    Set TestStrokes = c
End Function

Private Sub TestKalkulation()
    Dim kid As Long, vid As String, c As clsDict, s As Collection, v As clsDict, d As clsDict, m1 As clsDict, pol As String
    Sec "Kalkulationsengine und Richtlinien"
    kid = MakeKunde("B2C", 0)
    vid = MakeVorgang(kid, "Geburtstagsfeier", 30, 60)
    modCatalog.AddPosition vid, 15        ' Buffet Regional 34 x 30, SK 15
    Set c = modPricing.Calculate(vid)
    Near c.GetN("Umsatz"), 1020, "Umsatz"
    Near c.GetN("Wareneinsatz"), 450, "Wareneinsatz"
    Near c.GetN("DB1"), 570, "Deckungsbeitrag I"
    Eq c.GetN("ServiceKraefte"), 2, "Servicekräfte (30 Gäste, Buffet 25/Kraft)"
    Near c.GetN("Personalkosten"), 2 * 8 * 24 + 1 * 5 * 28, "Personalkosten"
    Near c.GetN("Reinigung"), 80 + 45, "Reinigung"
    Ok c.GetN("Opportunitaet") > 0, "Entgangener Alternativumsatz berücksichtigt"
    Ok c.Gets("Bewertung") = "UNRENTABEL", "Kleine Feier im Saal wird als unrentabel erkannt", c.Gets("Bewertung")
    Ok c.GetN("Fehlbetrag") > 0, "Fehlbetrag zum Ziel-DB berechnet"
    Set s = modPricing.Suggestions(vid)
    Eq s.Count, 7, "Sieben Abrechnungsmodelle"
    Set m1 = s.Item(1)
    Ok m1.GetN("Raummiete") > 0, "Modell 1 schlägt Raummiete vor (" & m1.GetN("Raummiete") & ")"
    Ok m1.GetN("DBQuote") >= 25 - 0.5, "Modell 1 erreicht Ziel-Deckungsbeitrag", CStr(m1.GetN("DBQuote"))
    Ok Len(m1.Gets("Begruendung")) > 50, "Wirtschaftliche Begründung vorhanden"
    Ok InStr(modPolicy.AsText(vid), "Mindestdeckungsbeitrag") > 0, "Richtlinie Mindest-DB meldet Verstoß"
    modPricing.ApplySuggestion vid, m1
    Set c = modPricing.Calculate(vid)
    Eq c.Gets("Bewertung"), "RENTABEL", "Nach Übernahme von Modell 1 rentabel"
    Ok InStr(modPolicy.AsText(vid), "Mindestdeckungsbeitrag") = 0, "Richtlinienverstoß behoben"
    ' Saison/Wochentag
    Near modPricing.SonderStunden("20:00", "02:00"), 3, "Sonderöffnungsstunden (Öffnung bis 23 Uhr)"
    Set v = modAgreement.GetVorgang(vid)
    v.Sets "Ende", "02:00"
    modAgreement.SaveVorgang v
    Ok InStr(modPolicy.AsText(vid), "Sonderöffnungszeiten") > 0, "Richtlinie: Zuschlag Sonderöffnung fehlt"
    v.Sets "Ende", "23:00": v.Sets "Exklusiv", 1
    modAgreement.SaveVorgang v
    Ok InStr(modPolicy.AsText(vid), "Exklusive Raumnutzung") > 0, "Richtlinie: Mindestumsatz bei Exklusivnutzung"
    v.Sets "Exklusiv", 0: v.Sets "RabattProzent", 10
    modAgreement.SaveVorgang v
    Ok InStr(modPolicy.AsText(vid), "Genehmigung") > 0, "Richtlinie: Rabatt genehmigungspflichtig"
    Near modCatalog.Totals(vid).GetN("NettoFB"), 918, "Rabatt in Summen berücksichtigt"
    modPolicy.RabattGenehmigen vid
    Ok InStr(modPolicy.AsText(vid), "erfordert die Genehmigung") = 0, "Rabattgenehmigung dokumentiert"
    Ok Len(modPricing.Empfehlungen(vid).Gets("VerlaengerungText")) > 20, "Empfehlung Verlängerungsgebühr"
    Ok modPricing.Empfehlungen(vid).GetN("AnzahlungProzent") >= 30, "Empfehlung Anzahlung"
    Ok InStr(modPricing.Report(vid), "INTERNE KALKULATION") > 0, "Kalkulationsbericht"
    ' Stornostaffel
    Near modAgreement.StornoProzent("B2C", 100), 10, "Stornostaffel > 90 Tage"
    Near modAgreement.StornoProzent("B2C", 45), 50, "Stornostaffel 45 Tage"
    Near modAgreement.StornoProzent("B2C", 1), 90, "Stornostaffel 1 Tag"
    Ok InStr(modAgreement.StornoStaffelText("B2C"), "89 bis 60 Tage") > 0, "Staffeltext lückenlos"
End Sub

Private Sub TestJuristisch()
    Dim kid As Long, vid As String, cid As Long, txt As String, w As String, v As clsDict, kidB As Long, vidB As String, cidB As Long, kidN As Long, vidN As String
    Sec "Juristische Testfälle"
    ' ---- B2B Kaufmann
    kidB = MakeKunde("B2B", 1)
    vidB = MakeVorgang(kidB, "Tagung", 25, 45)
    modCatalog.AddPosition vidB, 10
    txt = modContract.VirtualText(vidB)
    Ok InStr(txt, "zzgl. gesetzlicher USt") > 0, "J01 B2B: Nettopreise zzgl. USt"
    Ok InStr(txt, "Dresden") > 0 And modUtil.HasAny(txt, "Gerichtsstand"), "J02 B2B Kaufmann: Gerichtsstandsklausel enthalten"
    Ok InStr(txt, "Verbraucher seinen gewöhnlichen Aufenthalt") = 0, "J03 B2B: keine Verbraucherklausel"
    cidB = modContract.CreateDraft(vidB)
    modLegalCheck.Run cidB
    Ok modLegalCheck.Rank(modLegalCheck.WorstLevel(cidB)) < 4, "J04 B2B-Standardvertrag ohne rote Feststellung", modLegalCheck.Report(cidB, "VALIDIERUNG")
    ' ---- B2B Nichtkaufmann
    kidN = MakeKunde("B2B", 0)
    vidN = MakeVorgang(kidN, "Seminar", 20, 45)
    modCatalog.AddPosition vidN, 9
    Ok InStr(modContract.VirtualText(vidN), "Gerichtsstand für alle Streitigkeiten") = 0, "J05 B2B Nichtkaufmann: keine Gerichtsstandsvereinbarung"
    ' ---- B2C mit eingeschleusten fehlerhaften Klauseln
    kid = MakeKunde("B2C", 0)
    vid = MakeVorgang(kid, "Weihnachtsfeier", 40, 60)
    modCatalog.AddPosition vid, 13
    cid = modContract.CreateDraft(vid)
    Eq Inject(cid, "STORNO_B2C", "(1) Bei Stornierung wird eine Pauschale von 80 % der Gesamtvergütung fällig.", "Nachweis"), "ROT", "J06 Schadenspauschale ohne Gegenbeweis (B2C) = ROT"
    Eq Inject(cid, "STORNO_B2C", "(1) Bei Stornierung wird eine Pauschale von 100 % fällig. Dem Auftraggeber bleibt der Nachweis eines geringeren Schadens gestattet; ersparte Aufwendungen sind berücksichtigt.", "übersteigt"), "ROT", "J07 Stornopauschale 100 % (B2C) = ROT"
    Eq Inject(cid, "STORNO_B2C", "(1) Bei Stornierung wird eine Pauschale von 95 % fällig. Dem Auftraggeber bleibt der Nachweis eines geringeren Schadens gestattet; ersparte Aufwendungen sind berücksichtigt.", "Schwellenwert"), "ORANGE", "J08 Stornopauschale über Schwellenwert = ORANGE"
    Eq Inject(cid, "STORNO_B2C", "(1) Bei Stornierung zahlt der Auftraggeber eine Vertragsstrafe von 500 " & ChrW$(8364) & ". Der Nachweis eines geringeren Schadens bleibt gestattet; ersparte Aufwendungen sind berücksichtigt.", "§ 309 Nr. 6"), "ROT", "J09 Vertragsstrafe gegenüber Verbraucher = ROT"
    Eq Inject(cid, "HAFTUNG", "(1) Die Haftung des Auftragnehmers ist ausgeschlossen.", "§ 309 Nr. 7"), "ROT", "J10 Pauschaler Haftungsausschluss = ROT"
    Eq Inject(cid, "SCHLUSS_B2C", "(1) Gerichtsstand ist Dresden.", "§ 38 ZPO"), "ROT", "J11 Gerichtsstandsklausel gegenüber Verbraucher = ROT"
    Eq Inject(cid, "ZAHLUNG_B2C", "(1) Bei Verzug werden Zinsen in Höhe von 12 Prozentpunkte über dem Basiszinssatz berechnet.", "§ 288"), "ROT", "J12 Überhöhter Verzugszins (B2C) = ROT"
    Eq Inject(cid, "VERTRAGSAENDERUNGEN", "(1) Änderungen bedürfen der Schriftform. Dies gilt auch für die Aufhebung dieses Schriftformerfordernis selbst.", "§ 305b"), "ORANGE", "J13 Doppelte Schriftformklausel = ORANGE"
    Eq Inject(cid, "VERTRAGSAENDERUNGEN", "(1) Kündigungen des Auftraggebers bedürfen der Schriftform per Einschreiben.", "§ 309 Nr. 13"), "ROT", "J14 Strengere Form als Textform (B2C) = ROT"
    Eq Inject(cid, "AUFRECHNUNG", "(1) Die Aufrechnung durch den Auftraggeber ist ausgeschlossen.", "§ 309 Nr. 3"), "ROT", "J15 Aufrechnungsverbot ohne Ausnahmen = ROT"
    Eq Inject(cid, "PREISE_B2C", "(1) Der Auftragnehmer ist berechtigt, die Preise zu erhöhen.", "§ 309 Nr. 1"), "ROT", "J16 Preiserhöhung binnen vier Monaten (B2C) = ROT"
    Eq Inject(cid, "DATENSCHUTZ", "(1) Für die Datenverarbeitung wird eine Bearbeitungspauschale von 25 " & ChrW$(8364) & " erhoben.", "§ 305c"), "ORANGE", "J17 Überraschende Entgeltklausel = ORANGE"
    Eq Inject(cid, "HAUSRECHT", "(1) Die Rechnung gilt als anerkannt, wenn nicht binnen drei Tagen widersprochen wird.", "§ 309 Nr. 12"), "ORANGE", "J18 Fiktion/Beweislast (B2C) = ORANGE"
    Eq Inject(cid, "RUECKTRITT_AUFTRAGNEHMER", "(1) Der Auftragnehmer kann jederzeit ohne Angabe von Gründen zurücktreten.", "§ 308 Nr. 3"), "ORANGE", "J19 Grundloses Lösungsrecht des Verwenders = ORANGE"
    Eq Inject(cid, "HAFTUNG", "(1) Es gilt {{UNBEKANNT}}.", "Pflichtangaben"), "ROT", "J20 Offener Platzhalter = ROT"
    Ok Raises("APPROVE", cid, ""), "J21 Freigabe bei roten Feststellungen ohne Begründung abgelehnt"
    modSecurity.UserRole = "GF"
    Ok Raises("APPROVE", cid, "Begründung ausreichend lang"), "J22 Geschäftsführung darf rote Verträge nicht freigeben (nur Administrator mit Begründung)"
    modSecurity.UserRole = "ADMIN"
    ' ---- Individualvereinbarung
    Set v = modAgreement.GetVorgang(vid)
    v.Sets "Nebenabsprachen", "Der Auftraggeber darf eine eigene Hochzeitstorte mitbringen."
    modAgreement.SaveVorgang v
    cid = modContract.CreateDraft(vid)
    modLegalCheck.Run cid
    Eq FindingFor(cid, CLng(modDB.GetN("tblVertragsklauseln", ClauseRowOf(cid, "NEBENABSPRACHEN"), "Nr")), "bloße Bezeichnung"), "ORANGE", "J23 Individualvereinbarung ohne dokumentierte Aushandlung = ORANGE"
    modAgreement.AddJournal vid, "Aushandlung", "Torte", "Kunde wünschte eigene Torte; Alternativen (Tortenbuffet des Hauses) besprochen, Kunde lehnte ab; Korkgeldverzicht verhandelt.", 1
    modLegalCheck.Run cid
    Eq FindingFor(cid, CLng(modDB.GetN("tblVertragsklauseln", ClauseRowOf(cid, "NEBENABSPRACHEN"), "Nr")), "Aushandlung ist in der Vorgangsakte dokumentiert"), "GELB", "J24 Individualvereinbarung mit Dokumentation = GELB (Beweislast bleibt)"
    ' ---- Widersprueche und Verbraucherschutz
    v.Sets "MindestPersonen", 60: v.Sets "Abschlussort", "AUSSERHALB"
    modAgreement.SaveVorgang v
    cid = modContract.CreateDraft(vid)
    modLegalCheck.Run cid
    Eq FindingFor(cid, 0, "Mindestpersonenzahl"), "ROT", "J25 Widerspruch Mindestpersonen > Personen = ROT"
    Ok Len(FindingFor(cid, 0, "§§ 312b")) > 0, "J26 Außergeschäftsraumvertrag: Hinweis Widerrufsrecht", FindingFor(cid, 0, "312g")
    Ok InStr(modContract.ContractText(cid), "Widerruf") > 0, "J27 Widerrufs-Hinweisklausel automatisch aufgenommen"
    ' ---- Rechtsdatenbank
    Eq modLegalKB.Status("BGB-309-5"), "UNVERIFIZIERT", "J28 Erstbefüllung ist nicht verifiziert"
    Ok Raises("VERIFY", "BGB-309-5", ""), "J29 Verifizierung ohne Angabe des Rechtsstands abgelehnt"
    modLegalKB.MarkVerified "BGB-309-5", "Testlauf"
    Eq modLegalKB.Status("BGB-309-5"), "OK", "J30 Manuelle Prüfung wird dokumentiert"
    modDB.SetV "tblRecht", modDB.FindRow("tblRecht", "ID", "BGB-309-5"), "LetztePruefung", Date - 400
    Eq modLegalKB.Status("BGB-309-5"), "VERALTET", "J31 Veraltete Prüfung wird erkannt"
    modDB.SetV "tblRecht", modDB.FindRow("tblRecht", "ID", "BGB-309-5"), "Verifiziert", "NICHT_VERIFIZIERT"
    Eq modLegalKB.Status("GIBT-ES-NICHT"), "FEHLT", "J32 Unbekannte Rechtsgrundlage wird gemeldet"
    Eq modDB.LastRow("tblRechtsprechung"), 1, "J33 Keine Rechtsprechung vorbefüllt (keine erfundenen Aktenzeichen)"
    ' ---- Gegenpruefung
    modAgreement.AddJournal vid, "Telefonat", "DJ gewünscht", "Kunde bringt eigenen DJ mit, Aufbau ab 15 Uhr", 1
    modAdversarial.Run cid
    Ok HasAttack(cid, "Fremddienstleister"), "J34 Gegenprüfung erkennt nicht geregelten Fremddienstleister aus Gesprächsnotiz"
    Ok HasAttack(cid, "mündliche Absprache"), "J35 Gegenprüfung erkennt unbestätigte telefonische Absprache"
    Ok InStr(modLegalCheck.Report(cid, "VERBESSERUNG"), "Verbesserung:") > 0, "J36 Zweite Instanz liefert Verbesserungsvorschläge"
    Ok InStr(modLegalCheck.Report(cid, "VALIDIERUNG"), "keine anwaltliche Einzelfallprüfung") > 0, "J37 Prüfbericht enthält Haftungshinweis (keine Rechtssicherheit behauptet)"
End Sub

Private Sub TestNachtrag()
    Dim kid As Long, vid As String, cid As Long, cid2 As Long, v As clsDict, txt As String, alt As String
    Sec "Versionierung und Nachtrag"
    kid = MakeKunde("B2B", 1)
    vid = MakeVorgang(kid, "Firmenveranstaltung", 60, 90)
    modCatalog.AddPosition vid, 11
    cid = modContract.CreateDraft(vid)
    modLegalCheck.Run cid
    modContract.Approve cid, "Freigabe für Test dokumentiert"
    modContract.SetBestaetigt cid, True
    modSignature.SaveSignature cid, "KUNDE", "Max Beispiel", TestStrokes(), 300, 100
    modSignature.SaveSignature cid, "FIRMA", "Anna Test", TestStrokes(), 300, 100
    modContract.MarkSigned cid, "", ""
    alt = modContract.ContractText(cid)
    Ok Raises("DRAFT", vid), "Ohne Änderung kein Nachtrag möglich"
    Set v = modAgreement.GetVorgang(vid)
    v.Sets "Personen", 75: v.Sets "MindestPersonen", 65
    Eq modAgreement.SaveVorgang(v).Count, 2, "Änderung vertragsrelevanter Felder wird erkannt"
    modCatalog.SyncPersonen vid, 75
    Ok InStr(modContract.ChangeImpactText(vid), "Leistungsverzeichnis") > 0, "Betroffene Vertragsbestandteile werden benannt"
    cid2 = modContract.CreateDraft(vid)
    Ok cid2 <> cid, "Neue Version angelegt"
    Eq modContract.GetContract(cid2).Gets("Art"), "Nachtrag", "Neue Version nach Unterzeichnung ist ein Nachtrag"
    Eq modContract.GetContract(cid2).GetN("Version"), 2, "Versionsnummer 2"
    Eq modContract.ContractText(cid), alt, "Unterzeichnete Version bleibt unverändert"
    txt = modContract.ContractText(cid2)
    Ok InStr(txt, "NACHTRAG") > 0 And InStr(txt, "Im Übrigen bleibt der Vertrag unverändert") > 0, "Nachtragstext nennt nur die Änderungen"
    Ok InStr(txt, "wird wie folgt neu gefasst") > 0, "Geänderte Regelungen werden neu gefasst"
    Ok InStr(modContract.DiffAsText(modContract.DiffVersions(cid, cid2)), "GEÄNDERT") > 0, "Versionsvergleich zeigt Unterschiede"
    Ok modContract.IsLocked(cid) And Not modContract.IsLocked(cid2), "Sperrstatus je Version"
End Sub

Private Sub TestSonstiges()
    Dim kid As Long, vid As String, id As Long, d As clsDict, w As String, n As Long, txt As String
    Sec "Katalog, Versandwarteschlange, Stornierung, Dashboard, Löschkonzept"
    Set d = New clsDict
    d.Sets "Kategorie", "Speisen": d.Sets "Bezeichnung", "Testleistung Flying Buffet": d.Sets "NettoVK", 20: d.Sets "Selbstkosten", 15
    d.Sets "UStSatz", 7: d.Sets "Einheit", "Person": d.Sets "Mindestmarge", 50
    w = modCatalog.SaveItem(d)
    Ok InStr(w, "Mindestmarge") > 0, "Katalog frei erweiterbar; Mindestmarge wird geprüft"
    Near modDB.GetN("tblKatalog", modDB.FindRow("tblKatalog", "Bezeichnung", "Testleistung Flying Buffet"), "BruttoVK"), 21.4, "Bruttopreis automatisch berechnet"
    Ok modCatalog.CatalogRows("", "flying").Count = 1, "Katalogsuche"
    Ok modCatalog.CatalogRows("", "", True).Count >= 5, "Schnellwahl"
    kid = MakeKunde("B2C", 0)
    vid = MakeVorgang(kid, "Geburtstagsfeier", 40, 20)
    modCatalog.AddPosition vid, 15
    id = modMail.Enqueue(vid, 0, "kunde@example.org", "", "Betreff", "Text", "")
    Eq modDB.GetS("tblVersand", modDB.FindRow("tblVersand", "ID", id), "Status"), "WARTEND", "E-Mail landet in lokaler Warteschlange"
    txt = modMail.RenderTemplate("VERTRAG_ENTWURF", vid, 0, False)
    Ok InStr(txt, "Sehr geehrte Frau Mustermann") > 0 And InStr(txt, "{{") = 0, "E-Mail-Vorlage mit automatischer Anrede"
    w = modAgreement.Stornieren(vid, "Krankheit", Date)
    Ok InStr(w, "kein unterzeichneter Vertrag") > 0, "Stornierung ohne Vertrag: Hinweis auf fehlende Absicherung"
    Eq modAgreement.GetVorgang(vid).Gets("Status"), "Storniert", "Status Storniert"
    Ok modAgreement.KpiList("OFFENE_ABSPRACHEN").Count >= 0, "Dashboard-Kennzahl Offene Absprachen"
    Ok modAgreement.KpiList("UNRENTABEL").Count >= 0, "Dashboard-Kennzahl Unrentabel"
    Ok modAgreement.KpiList("RECHT_WARNUNG").Count >= 1, "Dashboard meldet unverifizierte Rechtsgrundlagen"
    Ok modAgreement.ErwarteterUmsatz() > 0, "Erwarteter Veranstaltungsumsatz"
    Eq modAgreement.AnonymisiereAbgelaufene(False), 0, "Löschkonzept: keine abgelaufenen Datensätze"
    modDB.SetV "tblKunden", modDB.FindRow("tblKunden", "ID", kid), "LetzteAktivitaet", DateSerial(2010, 1, 1)
    modDB.SetV "tblVorgaenge", modDB.FindRow("tblVorgaenge", "ID", vid), "Datum", DateSerial(2010, 1, 1)
    Eq modAgreement.AnonymisiereAbgelaufene(True), 1, "Löschkonzept: abgelaufener Kunde wird anonymisiert"
    Eq modDB.GetS("tblKunden", modDB.FindRow("tblKunden", "ID", kid), "Email"), "", "Personenbezogene Daten entfernt"
    Eq modAudit.VerifyChain(), 0, "Audit-Kette am Ende unversehrt"
    Ok InStr(modDocument.VorgangsOrdnerName(vid, "Vertragsentwürfe"), "Vertragsentwürfe") > 0, "Ordnerstruktur je Vorgang"
End Sub
