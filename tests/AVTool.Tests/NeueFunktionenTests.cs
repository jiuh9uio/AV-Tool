using AVTool.Core;
using Xunit;

namespace AVTool.Tests;

/// <summary>Neue Funktionen: Standardfragen der Absprache, Beratungsregeln, UVP/individuelle Preise, No-Show-Vorschlag.</summary>
public class NeueFunktionenTests : TestBase
{
    private static string Feier(string typ = "B2C", int personen = 30)
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde(typ, 1), "Geburtstagsfeier", personen, 60);
        Catalog.AddPosition(vid, 15);      // Buffet Regional 34 x Personen, SK 15, 7 % USt
        return vid;
    }

    // ---------------------------------------------------------------- 1 Standardfragen
    [Fact]
    public void StandardfragenErzeugenKlauselnUndPlatzhalter()
    {
        string vid = Feier();
        Assert.DoesNotContain("Besondere Kostformen", Contract.VirtualText(vid));
        var geaendert = Agreement.SaveVorgang(new Row(Agreement.GetVorgang(vid))
        {
            ["PersonenCirca"] = 1, ["Vegetarier"] = 3, ["Veganer"] = 1, ["Allergien"] = "Nüsse, Laktose", ["Kinder"] = 4, ["KinderAlter"] = "3, 5, 9 Jahre",
            ["HotelBenoetigt"] = 1, ["HotelZimmer"] = 5, ["HotelNaechte"] = 2, ["NoShowGebuehrPP"] = 20,
        });
        Assert.Equal(10, geaendert.Count);                 // alle Standardfragen sind vertragsrelevant
        var ctx = Contract.BuildContext(vid);
        Assert.Equal(1, ctx.N("ERNAEHRUNG"));
        Assert.Equal(1, ctx.N("ALLERGIEN"));
        Assert.Equal(1, ctx.N("HOTEL"));
        Assert.Equal(5, ctx.N("HOTELZIMMER"));
        Assert.Equal(4, ctx.N("KINDER"));
        Assert.Equal(3, ctx.N("VEGETARIER"));
        Assert.Equal(1, ctx.N("VEGANER"));
        Assert.Equal(20, ctx.N("NOSHOW"));
        Assert.Equal(1, ctx.N("PERSONEN_CIRCA"));
        Assert.Equal("Buffet", ctx.S("SERVICEFORM"));
        Assert.Equal(6, ctx.N("DAUER"));
        Assert.Equal(Heute(60).Month, ctx.I("MONAT"));
        Assert.Equal(((int)Heute(60).DayOfWeek + 6) % 7 + 1, ctx.I("WOCHENTAG"));
        Assert.Equal("3 vegetarische, 1 vegane Person(en); Allergien/Unverträglichkeiten: Nüsse, Laktose", ctx.S("P_ERNAEHRUNG"));
        Assert.Equal("4 Kinder (Alter: 3, 5, 9 Jahre)", ctx.S("P_KINDER"));
        Assert.Equal("5 Zimmer für 2 Nächte", ctx.S("P_HOTEL"));
        Assert.Equal("28", ctx.S("P_HOTEL_ABRUFFRIST_TAGE"));
        Assert.Equal("21,40 € inkl. USt je Person", ctx.S("P_NOSHOW_GEBUEHR"));          // 20 netto + 7 % USt (Verbraucher: brutto)

        string txt = Contract.VirtualText(vid);
        Assert.DoesNotContain("{{", txt);
        Assert.DoesNotContain(Contract.Fehlt, txt);
        Assert.Contains("3 vegetarische, 1 vegane Person(en); Allergien/Unverträglichkeiten: Nüsse, Laktose.", txt);
        Assert.Contains("spätestens 7 Tage vor dem Veranstaltungstag", txt);
        Assert.Contains("4 Kinder (Alter: 3, 5, 9 Jahre).", txt);
        Assert.Contains("Kinder bis einschließlich 5 Jahre nehmen kostenfrei teil", txt);
        Assert.Contains("50 % des Personenpreises", txt);
        Assert.Contains("5 Zimmer für 2 Nächte.", txt);
        Assert.Contains("bis spätestens 28 Tage vor dem Anreisetag", txt);
        Assert.Contains("21,40 € inkl. USt je Person", txt);
        Assert.Contains("Nachweis gestattet", txt);
        var keys = Contract.GenerateVirtual(vid).Select(k => k.S("KlauselKey")).ToList();
        foreach (var k in new[] { "ERNAEHRUNG_ALLERGENE", "KINDER", "HOTELZIMMER", "NOSHOW_PAUSCHALE" }) Assert.Contains(k, keys);
        // Reihenfolge: Kostformen nach dem Leistungsumfang, No-Show nach dem Nichterscheinen
        Assert.Equal(keys.IndexOf("LEISTUNGSUMFANG") + 1, keys.IndexOf("ERNAEHRUNG_ALLERGENE"));
        Assert.Equal(keys.IndexOf("NICHTERSCHEINEN") + 1, keys.IndexOf("NOSHOW_PAUSCHALE"));
    }

    [Fact]
    public void StandardfragenEinzelnUndGeschaeftskunde()
    {
        string vid = Feier("B2B");
        Aendere(vid, ("Vegetarier", 1), ("Kinder", 1), ("HotelBenoetigt", 1), ("HotelZimmer", 1), ("HotelNaechte", 1), ("NoShowGebuehrPP", 20));
        var ctx = Contract.BuildContext(vid);
        Assert.Equal("1 vegetarische Person(en)", ctx.S("P_ERNAEHRUNG"));
        Assert.Equal("1 Kind", ctx.S("P_KINDER"));
        Assert.Equal("1 Zimmer für 1 Nacht", ctx.S("P_HOTEL"));
        Assert.Equal("20,00 € zzgl. gesetzlicher USt je Person", ctx.S("P_NOSHOW_GEBUEHR"));
        Assert.Equal(0, ctx.N("ALLERGIEN"));
        Assert.Equal(0, ctx.N("ANZAHL_GAENGE"));
        // Hotel benötigt, aber Zimmerzahl fehlt: Pflichtangabe im Vertrag wird als fehlend markiert
        Aendere(vid, ("HotelZimmer", 0));
        Assert.Contains(Contract.Fehlt + "HOTEL]", Contract.VirtualText(vid));
        // Menügänge zählen
        Catalog.AddPosition(vid, 38);
        Catalog.AddPosition(vid, 44);
        Catalog.AddPosition(vid, 53);
        Catalog.AddPosition(vid, 57);      // Kindergericht zählt nicht als Gang
        Assert.Equal(3, Contract.BuildContext(vid).N("ANZAHL_GAENGE"));
    }

    [Theory]
    [InlineData("B2C")]
    [InlineData("B2B")]
    public void NeueKlauselnBestehenDieRegelpruefungOhneRot(string typ)
    {
        string vid = Feier(typ);
        Aendere(vid, ("Vegetarier", 2), ("Allergien", "Sellerie"), ("Kinder", 3), ("KinderAlter", "4 bis 8"), ("HotelBenoetigt", 1),
            ("HotelZimmer", 4), ("HotelNaechte", 1));
        Pricing.ApplyNoShow(vid);
        int cid = Contract.CreateDraft(vid);
        string w = LegalCheck.Run(cid);
        Assert.True(LegalCheck.Rank(w) < 4, LegalCheck.Report(cid, "VALIDIERUNG"));
        foreach (var key in new[] { "ERNAEHRUNG_ALLERGENE", "KINDER", "HOTELZIMMER", "NOSHOW_PAUSCHALE" })
        {
            var r = ClauseRow(cid, key);
            Assert.True(r != null, key);
            // keine inhaltliche Feststellung: nur GRAU, weil die Rechtsgrundlagen noch nicht verifiziert sind
            Assert.True("GRAU" == LegalCheck.ClauseLevel(cid, r!.I("Nr")), key + "\n" + LegalCheck.Report(cid, "VALIDIERUNG", r.I("Nr")));
            Assert.Single(LegalCheck.Findings(cid, "VALIDIERUNG"), f => f.I("KlauselNr") == r.I("Nr"));
        }
        // nach Verifizierung der Rechtsgrundlagen: GRUEN
        foreach (var key in new[] { "ERNAEHRUNG_ALLERGENE", "KINDER", "HOTELZIMMER", "NOSHOW_PAUSCHALE" })
            foreach (var rid in ClauseRow(cid, key)!.S("Rechtsgrundlagen").Split(';')) LegalKb.MarkVerified(rid, "Testlauf");
        LegalCheck.Run(cid);
        foreach (var key in new[] { "ERNAEHRUNG_ALLERGENE", "KINDER", "HOTELZIMMER", "NOSHOW_PAUSCHALE" })
            Assert.Equal("GRUEN", LegalCheck.ClauseLevel(cid, ClauseRow(cid, key)!.I("Nr")));
    }

    // ---------------------------------------------------------------- 2 Beratungsregeln
    private static List<string> Titel(string vid) => Rules.Evaluate(vid).Select(r => r.S("Titel")).ToList();

    [Fact]
    public void RegelnBuffetUndCircaPersonenzahl()
    {
        string vid = Feier("B2C", 30);
        Assert.DoesNotContain("Buffet erst ab 20 Personen", Titel(vid));
        Assert.DoesNotContain("Circa-Personenzahl", Titel(vid));
        Aendere(vid, ("Personen", 15), ("MindestPersonen", 10), ("PersonenCirca", 1));
        var regeln = Rules.Evaluate(vid);
        Assert.Equal("HINWEIS", regeln.Single(r => r.S("Titel") == "Buffet erst ab 20 Personen").S("Art"));
        Assert.Equal("PFLICHT", regeln.Single(r => r.S("Titel") == "Circa-Personenzahl").S("Art"));
        Assert.Equal(regeln.Select(r => r.N("Sort")).OrderBy(x => x).ToList(), regeln.Select(r => r.N("Sort")).ToList());   // sortiert
        Assert.Contains("[Pflicht] Absprache - Circa-Personenzahl", Rules.AsText(vid));
        Assert.False(Rules.HasSperre(vid));
    }

    [Fact]
    public void RegelnMenueKinderAllergienHotel()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2C"), "Hochzeit", 60, 120);       // Serviceform Menü
        Assert.Contains("Wahlgerichte nur bis 30 Personen", Titel(vid));
        Assert.DoesNotContain("Kinderstühle und Kindergericht klären", Titel(vid));
        Aendere(vid, ("Kinder", 2), ("Allergien", "Gluten"), ("HotelBenoetigt", 1), ("HotelZimmer", 20));
        var t = Titel(vid);
        Assert.Contains("Kinderstühle und Kindergericht klären", t);
        Assert.Contains("Allergien: Angaben spätestens mit der verbindlichen Teilnehmerzahl", t);
        Assert.Contains("Hotel: Kontingent und Abruffrist vereinbaren", t);
        Assert.Contains("Großes Zimmerkontingent", t);
        Assert.DoesNotContain("Allergien am Buffet", t);
        Aendere(vid, ("Personen", 25), ("MindestPersonen", 20));
        Assert.DoesNotContain("Wahlgerichte nur bis 30 Personen", Titel(vid));
    }

    [Fact]
    public void RegelSamstagInDerHochsaison()
    {
        string vid = Feier();
        var samstagImJuni = new DateTime(DateTime.Today.Year + 1, 6, 1);
        while (samstagImJuni.DayOfWeek != DayOfWeek.Saturday) samstagImJuni = samstagImJuni.AddDays(1);
        Aendere(vid, ("Datum", samstagImJuni));
        Assert.Contains("Samstag in der Hochsaison: Mindestumsatz prüfen", Titel(vid));
        Aendere(vid, ("Datum", samstagImJuni.AddDays(1)));                     // Sonntag
        Assert.DoesNotContain("Samstag in der Hochsaison: Mindestumsatz prüfen", Titel(vid));
        var samstagImJuli = new DateTime(DateTime.Today.Year + 1, 7, 1);
        while (samstagImJuli.DayOfWeek != DayOfWeek.Saturday) samstagImJuli = samstagImJuli.AddDays(1);
        Aendere(vid, ("Datum", samstagImJuli));
        Assert.DoesNotContain("Samstag in der Hochsaison: Mindestumsatz prüfen", Titel(vid));
    }

    [Fact]
    public void EingebauteSystemregeln()
    {
        string vid = Feier();
        Assert.DoesNotContain(Rules.Evaluate(vid), r => r.S("Bereich") == "System");
        Aendere(vid, ("Vegetarier", 3), ("Veganer", 1), ("Kinder", 12), ("HotelBenoetigt", 1));
        var sys = Rules.Evaluate(vid).Where(r => r.S("Bereich") == "System").ToList();
        Assert.Equal(4, sys.Count);
        Assert.Contains(sys, r => r.S("Titel") == "Vegetarische Gäste ohne passende Speise" && r.S("Text").Contains("3 vegetarische"));
        Assert.Contains(sys, r => r.S("Titel") == "Vegane Gäste ohne passende Speise");
        Assert.Contains(sys, r => r.S("Titel") == "Mindestpersonenzahl und Kinder" && r.S("Art") == "HINWEIS");   // 20 > 30 - 12
        Assert.Contains(sys, r => r.S("Titel") == "Hotelzimmer ohne Zimmerzahl");
        Catalog.AddPosition(vid, 49, 3);       // vegetarischer Hauptgang
        sys = Rules.Evaluate(vid).Where(r => r.S("Bereich") == "System").ToList();
        Assert.DoesNotContain(sys, r => r.S("Titel") == "Vegetarische Gäste ohne passende Speise");
        Assert.Contains(sys, r => r.S("Titel") == "Vegane Gäste ohne passende Speise");
        Catalog.AddPosition(vid, 52, 1);       // veganer Hauptgang
        Aendere(vid, ("HotelZimmer", 3), ("Kinder", 5));
        Assert.DoesNotContain(Rules.Evaluate(vid), r => r.S("Bereich") == "System");
        Assert.False(Policy.HasBlocker(vid) && Policy.AsText(vid).Contains("Beratungsregel"));
    }

    [Fact]
    public void SperrRegelBlockiertDieFreigabe()
    {
        string vid = Feier();
        Pricing.ApplySuggestion(vid, Pricing.Suggestions(vid)[0]);              // rentabel: keine sonstigen Richtliniensperren
        Assert.False(Policy.HasBlocker(vid), Policy.AsText(vid));
        int rid = Rules.SaveRule(new Row
        {
            ["Bereich"] = "Kinder", ["Titel"] = "Keine Kinderfeiern nach 22 Uhr", ["Bedingung"] = "KINDER>0;DAUER>5", ["Art"] = "sperre",
            ["Text"] = "Veranstaltungen mit Kindern enden spätestens nach fünf Stunden.",
        });
        Assert.True(rid > 0);
        Assert.False(Rules.HasSperre(vid));
        Aendere(vid, ("Kinder", 2));
        Assert.True(Rules.HasSperre(vid));
        Assert.Contains("[SPERRE] Kinder - Keine Kinderfeiern nach 22 Uhr", Rules.AsText(vid));
        var block = Policy.Check(vid).Single(d => d.S("Regel") == "BERATUNGSREGEL");
        Assert.Equal("BLOCK", block.S("Stufe"));
        Assert.Contains("Keine Kinderfeiern nach 22 Uhr", block.S("Text"));
        int cid = Contract.CreateDraft(vid);
        LegalCheck.Run(cid);
        // Mitarbeiter: keine Freigabe; Geschäftsführung nur mit dokumentierter Begründung
        Security.SetSession("Testlauf", "MA");
        Assert.Throws<AppError>(() => Contract.Approve(cid, "Begründung ausreichend lang"));
        Security.SetSession("Testlauf", "GF");
        var e = Assert.Throws<AppError>(() => Contract.Approve(cid, ""));
        Assert.Contains("Keine Kinderfeiern nach 22 Uhr", e.Message);
        Assert.NotEqual("Freigegeben", Contract.GetContract(cid).S("Status"));
        // Regel deaktivieren: Freigabe wieder im Standardweg möglich
        Rules.SaveRule(new Row { ["ID"] = rid, ["Titel"] = "Keine Kinderfeiern nach 22 Uhr", ["Art"] = "SPERRE", ["Aktiv"] = 0 });
        Assert.False(Rules.HasSperre(vid));
        Security.SetSession("Testlauf", "MA");
        Contract.Approve(cid, "");
        Assert.Equal("Freigegeben", Contract.GetContract(cid).S("Status"));
        Assert.Throws<AppError>(() => Rules.SaveRule(new Row { ["Titel"] = "X", ["Art"] = "HINWEIS" }));     // Mitarbeiter dürfen Regeln nicht pflegen
        Security.SetSession("Testlauf", "ADMIN");
        Assert.Throws<AppError>(() => Rules.SaveRule(new Row { ["Titel"] = "X", ["Art"] = "VERBOT" }));
    }

    [Fact]
    public void SeedSperrRegelMenuekomponenten()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2C"), "Hochzeit", 40, 120);       // Serviceform Menü
        foreach (int id in new[] { 38, 40, 43, 44, 45 }) Catalog.AddPosition(vid, id);
        Assert.False(Rules.HasSperre(vid));
        Catalog.AddPosition(vid, 53);                                          // sechste Menükomponente
        Assert.True(Rules.HasSperre(vid));
        Assert.Contains(Policy.Check(vid), d => d.S("Regel") == "BERATUNGSREGEL" && d.S("Stufe") == "BLOCK");
    }

    // ---------------------------------------------------------------- 3 UVP und individuelle Preise
    [Fact]
    public void MenuKomponentenUndUvp()
    {
        Assert.Equal(20, Catalog.MenuKomponenten().Count);
        var haupt = Catalog.MenuKomponenten("Hauptgang");
        Assert.Equal(9, haupt.Count);
        Assert.Contains(haupt, r => r.S("Kost") == "vegetarisch");
        Assert.Contains(haupt, r => r.S("Kost") == "vegan");
        Assert.Single(Catalog.MenuKomponenten("Kindergericht"));
        Assert.Equal(4, Catalog.MenuKomponenten("Vorspeise").Count);
        foreach (var r in Catalog.MenuKomponenten())
        {
            Assert.True(r.I("ID") >= 38);
            Assert.Equal("Speisen", r.S("Kategorie"));
            Assert.Equal("Person", r.S("Einheit"));
            Assert.Equal(7, r.N("UStSatz"));
            Assert.Equal(r.N("NettoVK"), r.N("UVP"));
            Assert.True(r.N("Selbstkosten") < r.N("NettoVK"));
            Assert.Equal("", Catalog.SaveItem(r));                             // Mindestmarge eingehalten
        }
        foreach (var r in Db.AllRows("tblKatalog")) Assert.Equal(r.N("NettoVK"), r.N("UVP"));
    }

    [Fact]
    public void IndividuellerPreisUndRichtlinie()
    {
        string vid = Feier();
        Pricing.ApplySuggestion(vid, Pricing.Suggestions(vid)[0]);
        Catalog.AddPosition(vid, 49, 5);                                       // Gemüsestrudel, UVP 15,50, SK 5,80
        var pos = Catalog.Positions(vid).Single(p => p.I("LeistungID") == 49);
        Assert.Equal(15.5, pos.N("UVPNetto"), 6);
        Assert.Equal(5, pos.N("Menge"));
        var info = Catalog.PreisInfo(pos);
        Assert.Equal(15.5, info.N("UVP"), 6);
        Assert.Equal(0, info.N("Abweichung"), 6);
        Assert.Equal(62.58, info.N("Marge"), 2);
        Assert.DoesNotContain(Policy.Check(vid), d => d.S("Regel").StartsWith("PREIS_"));

        // bis zur Kulanzgrenze (5 %) ohne Genehmigung zulässig
        Catalog.SetPreis(pos.I("ID"), 14.8);
        Assert.DoesNotContain(Policy.Check(vid), d => d.S("Regel") == "PREIS_UNTER_UVP");
        // 20 % unter UVP: Sperre
        Catalog.SetPreis(pos.I("ID"), 12.4);
        pos = Db.Get("tblPositionen", pos["ID"])!;
        Assert.Equal(12.4, pos.N("EinzelNetto"), 6);
        Assert.Equal(15.5, pos.N("UVPNetto"), 6);                              // Snapshot bleibt
        info = Catalog.PreisInfo(pos);
        Assert.Equal(-20, info.N("Abweichung"), 6);
        Assert.Equal(1, info.I("UnterUVP"));
        Assert.Equal(0, info.I("UnterKosten"));
        var block = Policy.Check(vid).Single(d => d.S("Regel") == "PREIS_UNTER_UVP");
        Assert.Equal("BLOCK", block.S("Stufe"));
        Assert.Contains("Gemüsestrudel", block.S("Text"));
        Assert.True(Policy.HasBlocker(vid));
        Assert.Contains(Db.AllRows("tblAudit"), a => a.S("Aktion") == "POSITION_PREIS" && a.S("Details").Contains("12,40 €"));
        Assert.Equal(1020 + 5 * 12.4 + Catalog.Totals(vid).N("NettoRaum"), Catalog.Totals(vid).N("Netto"), 6);
        // Preis über UVP ist zulässig
        Catalog.SetPreis(pos.I("ID"), 17);
        Assert.DoesNotContain(Policy.Check(vid), d => d.S("Regel").StartsWith("PREIS_"));
        // Genehmigung der Geschäftsführung hebt die UVP-Sperre auf, nicht aber die Sperre unter Selbstkosten
        Catalog.SetPreis(pos.I("ID"), 12.4);
        Security.SetSession("Testlauf", "MA");
        Assert.Throws<AppError>(() => Policy.RabattGenehmigen(vid));
        Security.SetSession("Testlauf", "GF");
        Policy.RabattGenehmigen(vid);
        Assert.DoesNotContain(Policy.Check(vid), d => d.S("Regel") == "PREIS_UNTER_UVP");
        Catalog.SetPreis(pos.I("ID"), 5);
        var kosten = Policy.Check(vid).Single(d => d.S("Regel") == "PREIS_UNTER_KOSTEN");
        Assert.Equal("BLOCK", kosten.S("Stufe"));
        Assert.Equal(1, Catalog.PreisInfo(Db.Get("tblPositionen", pos["ID"])!).I("UnterKosten"));
        Assert.Throws<AppError>(() => Catalog.SetPreis(pos.I("ID"), -1));
        Assert.Throws<AppError>(() => Catalog.SetPreis(99999, 10));
    }

    [Fact]
    public void IndividuellerPreisErscheintImVertragOhneInterneAngaben()
    {
        string vid = Feier();
        var pos = Catalog.Positions(vid)[0];
        Catalog.SetPreis(pos.I("ID"), 30);
        string txt = Contract.VirtualText(vid);
        Assert.Contains("32,10 €", txt);                                       // 30 netto + 7 %
        Assert.DoesNotContain("UVP", txt);
        Assert.DoesNotContain("Preisempfehlung", txt);
    }

    // ---------------------------------------------------------------- 4 No-Show-Vorschlag
    [Fact]
    public void NoShowVorschlagRechenbeispiel()
    {
        string vid = Feier();                                                  // 30 x Buffet 34,00 netto, Selbstkosten 15,00
        var s = Pricing.NoShowVorschlag(vid);
        // 34,00 - 15,00 x 80 % = 22,00; Obergrenze 90 % von 34,00 = 30,60 nicht erreicht
        Assert.Equal(22.0, s.N("BetragPPNetto"), 6);
        Assert.Equal(23.54, s.N("BetragPPBrutto"), 6);
        Assert.Contains("22,00 €", s.S("Text"));
        Assert.Contains("12,00 €", s.S("Text"));
        Assert.Contains("80 %", s.S("Text"));
        Assert.Equal(s.S("Text"), Pricing.Empfehlungen(vid).S("NoShowText"));
        // Abrunden auf 0,50: Ersparnis 50 % -> 34 - 7,50 = 26,50; Ersparnis 55 % -> 25,75 -> 25,50
        Db.SetCfg("POL_NOSHOW_ERSPARNIS_PROZENT", 55);
        Assert.Equal(25.5, Pricing.NoShowVorschlag(vid).N("BetragPPNetto"), 6);
        // Obergrenze: ohne Ersparnis höchstens 90 % von 34,00 = 30,60 -> 30,50
        Db.SetCfg("POL_NOSHOW_ERSPARNIS_PROZENT", 0);
        Assert.Equal(30.5, Pricing.NoShowVorschlag(vid).N("BetragPPNetto"), 6);
        Assert.Contains("begrenzt auf 90 %", Pricing.NoShowVorschlag(vid).S("Text"));
    }

    [Fact]
    public void NoShowOhnePersonenbezogeneLeistungen()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2C"), "Raumnutzung", 30, 60);
        Catalog.AddPosition(vid, 1);                                           // nur Raummiete
        var s = Pricing.NoShowVorschlag(vid);
        Assert.Equal(0, s.N("BetragPPNetto"));
        Assert.Equal(0, s.N("BetragPPBrutto"));
        Assert.Equal(0, Pricing.ApplyNoShow(vid));
        Assert.DoesNotContain("NOSHOW_PAUSCHALE", Contract.GenerateVirtual(vid).Select(k => k.S("KlauselKey")));
    }

    [Fact]
    public void NoShowKlauselImVertragOhneRoteFeststellung()
    {
        string vid = Feier();
        Assert.Equal(22.0, Pricing.ApplyNoShow(vid), 6);
        Assert.Equal(22.0, Agreement.GetVorgang(vid).N("NoShowGebuehrPP"), 6);
        int cid = Contract.CreateDraft(vid);
        var r = ClauseRow(cid, "NOSHOW_PAUSCHALE");
        Assert.NotNull(r);
        Assert.Equal("Nichterscheinen", r!.S("Thema"));
        Assert.Contains("23,54 € inkl. USt je Person", r.S("Text"));
        Assert.Contains("Toleranz von 5 %", r.S("Text"));
        Assert.Contains("Nachweis gestattet", r.S("Text"));
        Assert.Contains("erspart", r.S("Text"));
        Assert.Contains("nicht neben einer Stornopauschale", r.S("Text"));
        LegalCheck.Run(cid);
        Assert.DoesNotContain(LegalCheck.Findings(cid, "VALIDIERUNG"), f => f.I("KlauselNr") == r.I("Nr") && f.S("Stufe") is "ROT" or "ORANGE" or "GELB");
        Assert.DoesNotContain(LegalCheck.Findings(cid, "VALIDIERUNG"), f => f.S("Stufe") == "ROT");
        // Gegenprobe: dieselbe Klausel ohne Gegenbeweis wäre gegenüber Verbrauchern rot
        Db.Update("tblVertragsklauseln", r["ID"], new Row { ["Text"] = "(1) Für jede nicht erschienene Person wird eine Pauschale von 23,54 € fällig." });
        LegalCheck.Run(cid);
        Assert.Equal("ROT", FindingFor(cid, r.I("Nr"), "Nachweis"));
    }
}
