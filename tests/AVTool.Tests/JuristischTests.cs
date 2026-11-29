using AVTool.Core;
using Xunit;

namespace AVTool.Tests;

/// <summary>Juristische Testfälle J01-J37 (Regelprüfung, Gegenprüfung, Rechtsdatenbank).</summary>
public class JuristischTests : TestBase
{
    private static (string Vid, int Cid) B2c()
    {
        int kid = MakeKunde("B2C");
        string vid = MakeVorgang(kid, "Weihnachtsfeier", 40, 60);
        Catalog.AddPosition(vid, 13);
        return (vid, Contract.CreateDraft(vid));
    }

    private static string Inject(int cid, string key, string text, string teil)
    {
        var r = ClauseRow(cid, key);
        Assert.True(r != null, $"Klausel {key} fehlt im Vertrag");
        Db.Update("tblVertragsklauseln", r!["ID"], new Row { ["Text"] = text });
        LegalCheck.Run(cid);
        return FindingFor(cid, r.I("Nr"), teil);
    }

    [Fact]
    public void J01BisJ04B2bKaufmann()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2B", 1), "Tagung", 25, 45);
        Catalog.AddPosition(vid, 10);
        string txt = Contract.VirtualText(vid);
        Assert.Contains("zzgl. gesetzlicher USt", txt);                                  // J01
        Assert.Contains("Dresden", txt);                                                 // J02
        Assert.Contains("gerichtsstand", txt.ToLowerInvariant());
        Assert.DoesNotContain("Verbraucher seinen gewöhnlichen Aufenthalt", txt);        // J03
        int cid = Contract.CreateDraft(vid);
        LegalCheck.Run(cid);
        Assert.True(LegalCheck.Rank(LegalCheck.WorstLevel(cid)) < 4, LegalCheck.Report(cid, "VALIDIERUNG"));   // J04
    }

    [Fact]
    public void J05B2bNichtkaufmannOhneGerichtsstand()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2B", 0), "Seminar", 20, 45);
        Catalog.AddPosition(vid, 9);
        Assert.DoesNotContain("Gerichtsstand für alle Streitigkeiten", Contract.VirtualText(vid));
    }

    private const string Euro = "€";

    public static IEnumerable<object[]> InjectFaelle() => new[]
    {
        new object[] { "j06_schadenspauschale_ohne_gegenbeweis_b2c_rot", "STORNO_B2C",
            "(1) Bei Stornierung wird eine Pauschale von 80 % der Gesamtvergütung fällig.", "Nachweis", "ROT" },
        new object[] { "j07_stornopauschale_100_prozent_b2c_rot", "STORNO_B2C",
            "(1) Bei Stornierung wird eine Pauschale von 100 % fällig. Dem Auftraggeber bleibt der Nachweis eines geringeren Schadens gestattet; ersparte Aufwendungen sind berücksichtigt.",
            "übersteigt", "ROT" },
        new object[] { "j08_stornopauschale_ueber_schwellenwert_orange", "STORNO_B2C",
            "(1) Bei Stornierung wird eine Pauschale von 95 % fällig. Dem Auftraggeber bleibt der Nachweis eines geringeren Schadens gestattet; ersparte Aufwendungen sind berücksichtigt.",
            "Schwellenwert", "ORANGE" },
        new object[] { "j09_vertragsstrafe_gegenueber_verbraucher_rot", "STORNO_B2C",
            "(1) Bei Stornierung zahlt der Auftraggeber eine Vertragsstrafe von 500 " + Euro + ". Der Nachweis eines geringeren Schadens bleibt gestattet; ersparte Aufwendungen sind berücksichtigt.",
            "§ 309 Nr. 6", "ROT" },
        new object[] { "j10_pauschaler_haftungsausschluss_rot", "HAFTUNG", "(1) Die Haftung des Auftragnehmers ist ausgeschlossen.", "§ 309 Nr. 7", "ROT" },
        new object[] { "j11_gerichtsstand_gegenueber_verbraucher_rot", "SCHLUSS_B2C", "(1) Gerichtsstand ist Dresden.", "§ 38 ZPO", "ROT" },
        new object[] { "j12_ueberhoehter_verzugszins_b2c_rot", "ZAHLUNG_B2C",
            "(1) Bei Verzug werden Zinsen in Höhe von 12 Prozentpunkte über dem Basiszinssatz berechnet.", "§ 288", "ROT" },
        new object[] { "j13_doppelte_schriftformklausel_orange", "VERTRAGSAENDERUNGEN",
            "(1) Änderungen bedürfen der Schriftform. Dies gilt auch für die Aufhebung dieses Schriftformerfordernis selbst.", "§ 305b", "ORANGE" },
        new object[] { "j14_strengere_form_als_textform_b2c_rot", "VERTRAGSAENDERUNGEN",
            "(1) Kündigungen des Auftraggebers bedürfen der Schriftform per Einschreiben.", "§ 309 Nr. 13", "ROT" },
        new object[] { "j15_aufrechnungsverbot_ohne_ausnahmen_rot", "AUFRECHNUNG", "(1) Die Aufrechnung durch den Auftraggeber ist ausgeschlossen.", "§ 309 Nr. 3", "ROT" },
        new object[] { "j16_preiserhoehung_binnen_vier_monaten_b2c_rot", "PREISE_B2C", "(1) Der Auftragnehmer ist berechtigt, die Preise zu erhöhen.", "§ 309 Nr. 1", "ROT" },
        new object[] { "j17_ueberraschende_entgeltklausel_orange", "DATENSCHUTZ",
            "(1) Für die Datenverarbeitung wird eine Bearbeitungspauschale von 25 " + Euro + " erhoben.", "§ 305c", "ORANGE" },
        new object[] { "j18_fiktion_beweislast_b2c_orange", "HAUSRECHT",
            "(1) Die Rechnung gilt als anerkannt, wenn nicht binnen drei Tagen widersprochen wird.", "§ 309 Nr. 12", "ORANGE" },
        new object[] { "j19_grundloses_loesungsrecht_des_verwenders_orange", "RUECKTRITT_AUFTRAGNEHMER",
            "(1) Der Auftragnehmer kann jederzeit ohne Angabe von Gründen zurücktreten.", "§ 308 Nr. 3", "ORANGE" },
        new object[] { "j20_offener_platzhalter_rot", "HAFTUNG", "(1) Es gilt {{UNBEKANNT}}.", "Pflichtangaben", "ROT" },
    };

    [Theory]
    [MemberData(nameof(InjectFaelle))]
    public void FehlerhafteKlausel(string fall, string key, string text, string teil, string erwartet)
    {
        Assert.NotEmpty(fall);
        SetFirma();
        var (_, cid) = B2c();
        Assert.Equal(erwartet, Inject(cid, key, text, teil));
    }

    [Fact]
    public void J21J22FreigabesperreBeiRotenFeststellungen()
    {
        SetFirma();
        var (_, cid) = B2c();
        Inject(cid, "HAFTUNG", "(1) Die Haftung des Auftragnehmers ist ausgeschlossen.", "§ 309 Nr. 7");
        Assert.Throws<AppError>(() => Contract.Approve(cid, ""));                                   // J21 ohne Begründung
        Security.SetSession("Testlauf", "GF");
        Assert.Throws<AppError>(() => Contract.Approve(cid, "Begründung ausreichend lang"));        // J22 GF darf rote Verträge nicht freigeben
        Security.SetSession("Testlauf", "ADMIN");
        Contract.Approve(cid, "Anwaltliche Freigabe vom heutigen Tag dokumentiert");
        Assert.Equal("Freigegeben", Contract.GetContract(cid).S("Status"));
    }

    [Fact]
    public void J23J24Individualvereinbarung()
    {
        SetFirma();
        var (vid, _) = B2c();
        Aendere(vid, ("Nebenabsprachen", "Der Auftraggeber darf eine eigene Hochzeitstorte mitbringen."));
        int cid = Contract.CreateDraft(vid);
        LegalCheck.Run(cid);
        int nr = ClauseRow(cid, "NEBENABSPRACHEN")!.I("Nr");
        Assert.Equal("ORANGE", FindingFor(cid, nr, "bloße Bezeichnung"));                                       // J23
        Agreement.AddJournal(vid, "Aushandlung", "Torte", "Kunde wünschte eigene Torte; Alternativen besprochen, Kunde lehnte ab.", 1);
        LegalCheck.Run(cid);
        Assert.Equal("GELB", FindingFor(cid, nr, "Aushandlung ist in der Vorgangsakte dokumentiert"));          // J24
    }

    [Fact]
    public void J25BisJ27WiderspruchUndVerbraucherschutz()
    {
        SetFirma();
        var (vid, _) = B2c();
        Aendere(vid, ("MindestPersonen", 60), ("Abschlussort", "AUSSERHALB"));
        int cid = Contract.CreateDraft(vid);
        LegalCheck.Run(cid);
        Assert.Equal("ROT", FindingFor(cid, 0, "Mindestpersonenzahl"));                 // J25
        Assert.NotEqual("", FindingFor(cid, 0, "§§ 312b"));                             // J26
        Assert.Contains("Widerruf", Contract.ContractText(cid));                        // J27
    }

    [Fact]
    public void J28BisJ33Rechtsdatenbank()
    {
        Assert.Equal("UNVERIFIZIERT", LegalKb.Status("BGB-309-5"));                     // J28
        Assert.Throws<AppError>(() => LegalKb.MarkVerified("BGB-309-5", ""));           // J29
        LegalKb.MarkVerified("BGB-309-5", "Testlauf");
        Assert.Equal("OK", LegalKb.Status("BGB-309-5"));                                // J30
        Db.Update("tblRecht", "BGB-309-5", new Row { ["LetztePruefung"] = DateTime.Today.AddDays(-400) });
        Assert.Equal("VERALTET", LegalKb.Status("BGB-309-5"));                          // J31
        Assert.Equal("FEHLT", LegalKb.Status("GIBT-ES-NICHT"));                         // J32
        Assert.Empty(Db.AllRows("tblRechtsprechung"));                                  // J33
        Security.SetSession("Testlauf", "MA");
        Assert.Throws<AppError>(() => LegalKb.MarkVerified("BGB-305", "x"));
    }

    [Fact]
    public void GruenErstNachVerifizierung()
    {
        SetFirma();
        var (_, cid) = B2c();
        LegalCheck.Run(cid);
        var r = ClauseRow(cid, "HAUSRECHT")!;
        Assert.Equal("GRAU", LegalCheck.ClauseLevel(cid, r.I("Nr")));
        foreach (var rid in r.S("Rechtsgrundlagen").Split(';')) LegalKb.MarkVerified(rid, "Testlauf");
        LegalCheck.Run(cid);
        Assert.Equal("GRUEN", LegalCheck.ClauseLevel(cid, r.I("Nr")));
    }

    [Fact]
    public void J34BisJ37Gegenpruefung()
    {
        SetFirma();
        var (vid, cid) = B2c();
        Agreement.AddJournal(vid, "Telefonat", "DJ gewünscht", "Kunde bringt eigenen DJ mit, Aufbau ab 15 Uhr", 1);
        int n = Adversarial.Run(cid);
        Assert.Equal(n, Db.Find("tblPruefung", new Row { ["VertragID"] = cid, ["Instanz"] = "GEGENPRUEFUNG" }).Count);
        Assert.Equal(n, Db.Find("tblPruefung", new Row { ["VertragID"] = cid, ["Instanz"] = "VERBESSERUNG" }).Count);
        Assert.True(HasAttack(cid, "Fremddienstleister"));                              // J34
        Assert.True(HasAttack(cid, "mündliche Absprache"));                             // J35
        Assert.Contains("Verbesserung:", LegalCheck.Report(cid, "VERBESSERUNG"));       // J36
        Assert.Contains("keine anwaltliche Einzelfallprüfung", LegalCheck.Report(cid, "VALIDIERUNG"));   // J37
    }

    [Fact]
    public void CsvImportDerRechtsdatenbank()
    {
        string p = Path.Combine(TmpPath, "recht.csv");
        File.WriteAllText(p, "ID;Gesetz;Paragraf;Absatz;Rechtsgebiet;Kurzinhalt;Anwendungsbereich;Quelle\n"
                             + "TEST-1;Testgesetz;§ 1;;Test;Kurz;Alle;https://example.org/test\n"
                             + "BGB-305;BGB;§ 305;;AGB-Recht;Aktualisiert;Alle;https://www.gesetze-im-internet.de/bgb/__305.html\n"
                             + "OHNE-QUELLE;X;§ 2;;;;;\n", new System.Text.UTF8Encoding(true));
        LegalKb.MarkVerified("BGB-305", "alt");
        Assert.Equal(2, LegalKb.ImportCsv(p));
        Assert.Equal("UNVERIFIZIERT", LegalKb.Status("TEST-1"));
        Assert.Equal("UNVERIFIZIERT", LegalKb.Status("BGB-305"));
        Assert.Equal("Aktualisiert", Db.Get("tblRecht", "BGB-305")!.S("Kurzinhalt"));
        Assert.False(LegalKb.Exists("OHNE-QUELLE"));
        Assert.Throws<AppError>(() => LegalKb.ImportCsv(Path.Combine(TmpPath, "fehlt.csv")));
    }
}
