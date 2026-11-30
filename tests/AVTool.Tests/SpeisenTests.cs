using System.Text.Json;
using AVTool.Core;
using AVTool.Ui;
using Xunit;

namespace AVTool.Tests;

/// <summary>Schritt »Speisen & Getränke«: Begrüßungsgetränk, à la carte, kleines Menü, Menü- und Buffetpauschalen; Beispielartikel entfernen.</summary>
public class SpeisenTests : TestBase
{
    private static int Artikel(string gang, string name, double netto, string beschr = "", string kat = "Speisen")
    {
        Catalog.SaveItem(new Row { ["Kategorie"] = kat, ["Bezeichnung"] = name, ["Beschreibung"] = beschr, ["NettoVK"] = netto, ["UStSatz"] = kat == "Speisen" ? 7 : 19, ["Einheit"] = "Person", ["Gang"] = gang, ["Aktiv"] = 1 });
        return Db.AllRows("tblKatalog").Last().I("ID");
    }

    private string Vorgang(int personen = 40)
    {
        SetFirma();
        var vid = Agreement.NewVorgang(MakeKunde(), "Hochzeit");
        var v = Agreement.GetVorgang(vid);
        v["Datum"] = Heute(120); v["Beginn"] = "17:00"; v["Ende"] = "23:00"; v["Personen"] = personen; v["MindestPersonen"] = personen - 5; v["RaumID"] = 2;
        Agreement.SaveVorgang(v);
        return vid;
    }

    [Fact]
    public void Speisen_ModuswechselErsetztDiePosition()
    {
        var vid = Vorgang();
        int menue = Artikel(Catalog.GangMenue, "Festmenü", 40, "Suppe\nBraten\nEis"), menue2 = Artikel(Catalog.GangMenue, "Herbstmenü", 45);
        int basis = Artikel("Buffet Basis", "Buffet Basis", 25, "zwei Hauptgerichte"), premium = Artikel("Buffet Premium", "Buffet Premium", 55, "Fisch, Fleisch, vegetarisch, Dessertauswahl");
        Catalog.AddPosition(vid, 1);                       // Raummiete bleibt bei allem unberührt

        Catalog.SetSpeisen(vid, "Menü", menue);
        var p = Assert.Single(Catalog.Positions(vid), x => x.I("LeistungID") == menue);
        Assert.Equal(40, p.N("Menge"));
        Assert.Equal("Menü", Agreement.GetVorgang(vid).S("Serviceform"));
        Catalog.SetSpeisen(vid, "Menü", menue2);           // anderes Menü ersetzt das erste
        Assert.DoesNotContain(Catalog.Positions(vid), x => x.I("LeistungID") == menue);
        Assert.Contains(Catalog.Positions(vid), x => x.I("LeistungID") == menue2);

        Catalog.SetSpeisen(vid, "Buffet", premium);
        Assert.Equal(new[] { 1, premium }, Catalog.Positions(vid).Select(x => x.I("LeistungID")).ToArray());
        Assert.Contains("Fisch, Fleisch, vegetarisch", Contract.VirtualText(vid));
        Assert.Throws<AppError>(() => Catalog.SetSpeisen(vid, "Menü", basis));      // Buffet ist kein Menü
        Assert.Throws<AppError>(() => Catalog.SetSpeisen(vid, "Brunch"));

        // Personenzahl ändert die Menge der Pauschale
        Catalog.SyncPersonen(vid, 52);
        Assert.Equal(52, Catalog.Positions(vid).Single(x => x.I("LeistungID") == premium).N("Menge"));

        // À la carte: keine Speisenposition, Anmerkung im Vertrag
        Catalog.SetSpeisen(vid, "À-la-carte", 0, "Karte wird auf vier Hauptgerichte verkleinert");
        Assert.Equal(new[] { 1 }, Catalog.Positions(vid).Select(x => x.I("LeistungID")).ToArray());
        Assert.Equal("À-la-carte", Agreement.GetVorgang(vid).S("Serviceform"));
        Assert.Contains("Karte wird auf vier Hauptgerichte verkleinert", Contract.VirtualText(vid));

        Catalog.SetSpeisen(vid, "Ohne");
        Assert.Equal("Ohne", Agreement.GetVorgang(vid).S("Serviceform"));
        Assert.Single(Catalog.Positions(vid));
    }

    [Fact]
    public void KleinesMenue_SpeisenStehenImVertrag_MitUndOhnePreis()
    {
        var vid = Vorgang();
        Catalog.SetSpeisen(vid, Catalog.SfKleinesMenue, 0, "Kürbissuppe\r\nRinderbraten mit Klößen\n\nApfelstrudel");
        Assert.Empty(Catalog.Positions(vid));               // ohne Preis keine Position …
        var ctx = Contract.BuildContext(vid);
        Assert.Equal("Kleines Menü: Kürbissuppe; Rinderbraten mit Klößen; Apfelstrudel", ctx.S("P_SERVICEFORM"));   // … aber im Vertrag
        Assert.Equal("Menü", ctx.S("SERVICEFORM"));         // Regeln und Klauseln behandeln es wie ein Menü
        Assert.Contains("Rinderbraten mit Klößen", Contract.VirtualText(vid));

        Catalog.SetSpeisen(vid, Catalog.SfKleinesMenue, 0, "Kürbissuppe\nRinderbraten", 30);
        var p = Assert.Single(Catalog.Positions(vid));
        Assert.Equal(("Speisen", "Person", 40.0, 30.0), (p.S("Kategorie"), p.S("Einheit"), p.N("Menge"), p.N("EinzelNetto")));
        Assert.Equal("Kürbissuppe; Rinderbraten", p.S("Hinweis"));
        Assert.Equal(Db.CfgN("KALK_UST_SPEISEN"), p.N("UStSatz"));
        Catalog.SetSpeisen(vid, Catalog.SfKleinesMenue, 0, "Kürbissuppe", 0);       // Preis entfernt ⇒ Position weg
        Assert.Empty(Catalog.Positions(vid));

        // vegetarische Gäste: der Hinweis verschwindet, wenn die Speisen etwas Vegetarisches nennen; bei à la carte entfällt er
        var v = Agreement.GetVorgang(vid); v["Vegetarier"] = 3; Agreement.SaveVorgang(v);
        Assert.Contains(Rules.Evaluate(vid), r => r.S("Titel") == "Vegetarische Gäste ohne passende Speise");
        Catalog.SetSpeisen(vid, Catalog.SfKleinesMenue, 0, "Kürbissuppe\nGemüsestrudel (vegetarisch)");
        Assert.DoesNotContain(Rules.Evaluate(vid), r => r.S("Titel") == "Vegetarische Gäste ohne passende Speise");
        Catalog.SetSpeisen(vid, "À-la-carte");
        Assert.DoesNotContain(Rules.Evaluate(vid), r => r.S("Titel") == "Vegetarische Gäste ohne passende Speise");
        Assert.True(Pricing.Calculate(vid).Count > 0);
    }

    [Fact]
    public void Begruessung_ArtikelEigeneAbspracheNein()
    {
        var vid = Vorgang();
        int sekt = Artikel(Catalog.GangBegruessung, "Sektempfang", 4, "ein Glas Sekt oder Orangensaft", "Getränkepauschalen");
        int menue = Artikel(Catalog.GangMenue, "Festmenü", 40);
        Catalog.SetSpeisen(vid, "Menü", menue);

        Catalog.SetBegruessung(vid, "ARTIKEL", sekt);
        Assert.Equal(40, Catalog.Positions(vid).Single(x => x.I("LeistungID") == sekt).N("Menge"));
        Assert.Equal("Sektempfang", Agreement.GetVorgang(vid).S("BegruessungText"));
        Assert.Throws<AppError>(() => Catalog.SetBegruessung(vid, "ARTIKEL", menue));

        Catalog.SetBegruessung(vid, "EIGEN", 0, "Hugo aus eigener Herstellung", 3.5);
        Assert.DoesNotContain(Catalog.Positions(vid), x => x.I("LeistungID") == sekt);
        var p = Catalog.Positions(vid).Single(x => x.I("LeistungID") == 0);
        Assert.Equal(("Getränkepauschalen", 3.5, 40.0, "Hugo aus eigener Herstellung"), (p.S("Kategorie"), p.N("EinzelNetto"), p.N("Menge"), p.S("Hinweis")));
        Assert.Contains("Begrüßungsgetränk: Hugo aus eigener Herstellung", Contract.BuildContext(vid).S("P_SONDERWUENSCHE"));
        Assert.Contains(Catalog.Positions(vid), x => x.I("LeistungID") == menue);      // Speisen bleiben

        Catalog.SetBegruessung(vid, "EIGEN", 0, "Gäste bringen Sekt mit");             // ohne Preis: nur Text
        Assert.Single(Catalog.Positions(vid));
        Assert.Contains("Gäste bringen Sekt mit", Contract.VirtualText(vid));
        Catalog.SetBegruessung(vid, "NEIN");
        Assert.Equal("NEIN", Agreement.GetVorgang(vid).S("BegruessungArt"));
        Assert.Contains("Begrüßungsgetränk: keines", Contract.BuildContext(vid).S("P_SONDERWUENSCHE"));
        Catalog.SetBegruessung(vid, "");
        Assert.DoesNotContain("Begrüßungsgetränk", Contract.BuildContext(vid).S("P_SONDERWUENSCHE"));
    }

    [Fact]
    public void BeispielartikelEntfernen_NurUnveraenderteMuster()
    {
        var vid = Vorgang();
        Catalog.AddPosition(vid, 1);                                                    // verwendet ⇒ nur abschalten
        var eigen = Artikel(Catalog.GangMenue, "Mein Menü", 33);
        var umbenannt = Catalog.GetItem(13); umbenannt["Bezeichnung"] = "Unser 3-Gang-Menü"; Catalog.SaveItem(umbenannt);
        var (geloescht, aus) = Setup.BeispielartikelEntfernen();
        Assert.Equal((Seed.Catalog.Length - 2, 1), (geloescht, aus));
        Assert.Equal(0, Catalog.GetItem(1).N("Aktiv"));
        Assert.Equal(1, Catalog.GetItem(13).N("Aktiv"));                                // umbenannt bleibt
        Assert.Equal(1, Catalog.GetItem(eigen).N("Aktiv"));                             // selbst angelegt bleibt
        Assert.Equal(3, Db.AllRows("tblKatalog").Count);
        Assert.Contains(Db.AllRows("tblAudit"), r => r.S("Aktion") == "BEISPIELARTIKEL_ENTFERNT");
        var protokoll = Db.AllRows("tblAudit").Count;
        Assert.Equal((0, 0), Setup.BeispielartikelEntfernen());                         // zweiter Aufruf ändert nichts
        Assert.Equal(protokoll, Db.AllRows("tblAudit").Count);
        Assert.NotEmpty(Db.AllRows("tblRaeume"));                                       // nur Artikel, sonst nichts
    }

    // ---------------------------------------------------------------- Schnittstelle der Oberfläche
    private static JsonElement Ok(string method, object args)
    {
        using var doc = JsonDocument.Parse(UiApi.Call(method, JsonSerializer.Serialize(args)));
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean(), method + ": " + (doc.RootElement.TryGetProperty("error", out var e) ? e.GetString() : ""));
        return doc.RootElement.GetProperty("result").Clone();
    }

    [Fact]
    public void Oberflaeche_SpeisenUndGetraenkeAlsKonfigurator()
    {
        UiApi.Host = new NullHost { DataDir = TmpPath };
        Security.SetSession("", "");
        Ok("auth.login", new { name = "Administrator", pin = "0000" });
        Setup.BeispielartikelEntfernen();
        var vid = Vorgang();
        Assert.Equal("Speisen & Getränke", Ok("vorgang.open", new { vid, view = "gaeste" }).GetProperty("head").GetProperty("ablauf")[3].GetProperty("titel").GetString());
        Assert.DoesNotContain("v.Serviceform", UiApi.Call("vorgang.open", JsonSerializer.Serialize(new { vid, view = "gaeste" })));

        // Artikelverwaltung: drei einfache Bereiche oben, je Buffetstufe ein Artikel
        var liste = Ok("artikel.list", new { kat = "G:Buffet" });
        Assert.Equal(new[] { "Menüs", "Buffets", "Begrüßungsgetränke", "Alle Artikel" }, liste.GetProperty("bereiche").EnumerateArray().Take(4).Select(b => b.GetProperty("text").GetString()).ToArray());
        Assert.Contains("Noch kein Buffet", liste.GetProperty("leer").GetString());
        Assert.Equal("BUFFET", Ok("artikel.form", new { id = 0, kat = "G:Buffet", stufe = "Buffet Premium" }).GetProperty("einfach").GetString());
        object Buffet(string name, string stufe, bool ersetzen = false) => new { id = 0, einfach = "BUFFET", stufe, name, beschr = "Suppe\nzwei Hauptgerichte\nDessert", ust = "7", netto = 30.0, aktiv = true, ersetzen };
        Ok("artikel.save", Buffet("Buffet Standard", "Buffet Standard"));
        Assert.Contains("bereits", Ok("artikel.save", Buffet("Neues Standardbuffet", "Buffet Standard")).GetProperty("frage").GetString());
        Assert.Single(Db.AllRows("tblKatalog"));
        Ok("artikel.save", Buffet("Neues Standardbuffet", "Buffet Standard", true));
        var buffets = Db.AllRows("tblKatalog");
        Assert.Equal(new[] { 0.0, 1.0 }, buffets.Select(r => r.N("Aktiv")).ToArray());
        Assert.All(buffets, r => Assert.Equal(("Speisen", "Person", "Buffet Standard"), (r.S("Kategorie"), r.S("Einheit"), r.S("Gang"))));
        Ok("artikel.save", new { id = 0, einfach = "MENUE", name = "Festmenü", beschr = "Suppe\nBraten\nEis", ust = "7", netto = 40.0, aktiv = true });
        Ok("artikel.save", new { id = 0, einfach = "BEGRUESSUNG", name = "Sektempfang", beschr = "", ust = "19", netto = 4.0, aktiv = true });
        Ok("artikel.save", new { id = 0, name = "Beamer", beschr = "", kat = "Technik", ust = "19", netto = 50.0, einheit = "Pauschal", schnell = true, aktiv = true, kosten = 0, mind = 1 });
        int menue = Db.AllRows("tblKatalog").Single(r => r.S("Gang") == Catalog.GangMenue).I("ID"), sekt = Db.AllRows("tblKatalog").Single(r => r.S("Gang") == Catalog.GangBegruessung).I("ID");
        int buffet = buffets[1].I("ID");

        var d = Ok("vorgang.open", new { vid, view = "leistungen" }).GetProperty("data");
        Assert.Equal("Menü", d.GetProperty("speisen").GetProperty("modus").GetString());            // Vorgabe der Veranstaltungsart
        Assert.Equal(5, d.GetProperty("speisen").GetProperty("modi").GetArrayLength());             // ohne Tagungsverpflegung
        Assert.Equal("42,80 €", d.GetProperty("speisen").GetProperty("menues")[0].GetProperty("preis").GetString());
        Assert.Equal(3, d.GetProperty("speisen").GetProperty("buffets").GetArrayLength());          // intern: leere Stufen zum Anlegen
        Assert.Equal("Sektempfang", d.GetProperty("begruessung").GetProperty("artikel")[0].GetProperty("name").GetString());
        var kacheln = d.GetProperty("katalog").GetProperty("tiles").EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToArray();
        Assert.Equal(new[] { "Beamer" }, kacheln);                                                   // Menüs, Buffets, Begrüßung nicht unter »Weitere Leistungen«

        var r = Ok("vorgang.begruessung", new { vid, art = "ARTIKEL", leistungId = sekt });
        Assert.Equal(sekt, r.GetProperty("data").GetProperty("begruessung").GetProperty("leistungId").GetInt32());
        r = Ok("vorgang.speisen", new { vid, modus = "Buffet", leistungId = buffet });
        Assert.True(r.GetProperty("data").GetProperty("speisen").GetProperty("buffets").EnumerateArray().Single(b => b.GetProperty("id").GetInt32() == buffet).GetProperty("an").GetBoolean());
        Assert.Equal(2, r.GetProperty("data").GetProperty("auswahl").GetProperty("pos").GetArrayLength());
        Assert.EndsWith("€", r.GetProperty("head").GetProperty("summe").GetString());
        r = Ok("vorgang.speisen", new { vid, modus = "Kleines Menü", text = "Suppe\nBraten", preis = 32.1 });   // Privatkunde: brutto eingegeben
        Assert.Equal(30.0, Catalog.Positions(vid).Single(p => p.I("LeistungID") == 0).N("EinzelNetto"), 2);
        Assert.Equal(32.1, r.GetProperty("data").GetProperty("speisen").GetProperty("preis").GetDouble(), 2);
        r = Ok("vorgang.speisen", new { vid, modus = "À-la-carte" });
        Assert.Single(r.GetProperty("data").GetProperty("auswahl").GetProperty("pos").EnumerateArray());      // nur noch der Sekt
        Assert.Contains("keine Speisen vorab", r.GetProperty("data").GetProperty("speisen").GetProperty("alacarte").GetString());

        // Kundenmodus: nichts zum Anlegen, leere Buffetstufen ausgeblendet
        Ok("auth.kundenmodus", new { an = true, vid });
        var k = Ok("vorgang.open", new { vid, view = "leistungen" }).GetProperty("data");
        Assert.False(k.GetProperty("speisen").GetProperty("pflegen").GetBoolean());
        Assert.False(k.GetProperty("begruessung").GetProperty("anlegen").GetBoolean());
        Assert.Single(k.GetProperty("speisen").GetProperty("buffets").EnumerateArray());
        Ok("vorgang.speisen", new { vid, modus = "Menü", leistungId = menue });                               // Auswahl bleibt möglich
        Ok("auth.kundenmodus", new { an = false, pin = "0000" });

        // »Was rechne ich ab?«: ohne Speisen bzw. Getränke entfallen die Karten; Tagung bietet Tagungsverpflegung
        Setup.Setze("SPEISEN", false); Setup.Setze("GETRAENKE", false);
        var ohne = Ok("vorgang.open", new { vid, view = "leistungen" }).GetProperty("data");
        Assert.Equal(JsonValueKind.Null, ohne.GetProperty("speisen").ValueKind);
        Assert.Equal(JsonValueKind.Null, ohne.GetProperty("begruessung").ValueKind);
        Setup.Setze("SPEISEN", true);
        var tagung = Agreement.NewVorgang(MakeKunde("B2B"), "Tagung");
        var t = Ok("vorgang.open", new { vid = tagung, view = "leistungen" }).GetProperty("data").GetProperty("speisen");
        Assert.Equal("Tagung", t.GetProperty("modus").GetString());
        Assert.Contains(t.GetProperty("modi").EnumerateArray(), m => m.GetProperty("v").GetString() == "Tagung");
    }
}
