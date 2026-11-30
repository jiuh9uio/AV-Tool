using System.Text.Json;
using AVTool.Core;
using AVTool.Ui;
using Xunit;

namespace AVTool.Tests;

/// <summary>Schnittstelle der HTML-Oberfläche (UiApi) von Ende zu Ende: Anmeldung, Einrichtung, Artikel, Vorgang in sieben Schritten,
/// Vertrag mit Prüfung und Freigabe, Unterschrift, Abschluss, Kundenmodus, Tabellenpflege, Zurücksetzen.</summary>
public class UiApiTests : TestBase
{
    private const string Png1x1 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";
    private readonly NullHost _host;

    public UiApiTests()
    {
        _host = new NullHost { DataDir = TmpPath };
        UiApi.Host = _host;
        Security.SetSession("", "");
        Assert.True(Ok("auth.login", new { name = "Administrator", pin = "0000" }).GetProperty("session").GetProperty("loggedIn").GetBoolean());
    }

    private static JsonElement Raw(string method, object? args = null)
    {
        using var doc = JsonDocument.Parse(UiApi.Call(method, args == null ? "{}" : JsonSerializer.Serialize(args)));
        return doc.RootElement.Clone();
    }

    private static JsonElement Ok(string method, object? args = null)
    {
        var r = Raw(method, args);
        Assert.True(r.GetProperty("ok").GetBoolean(), method + ": " + (r.TryGetProperty("error", out var e) ? e.GetString() : ""));
        return r.GetProperty("result");
    }

    private static (string Error, string Kind) Fail(string method, object? args = null)
    {
        var r = Raw(method, args);
        Assert.False(r.GetProperty("ok").GetBoolean(), method + " hätte fehlschlagen müssen");
        return (r.GetProperty("error").GetString()!, r.GetProperty("kind").GetString()!);
    }

    private static IEnumerable<JsonElement> Felder(JsonElement data) =>
        data.GetProperty("abschnitte").EnumerateArray().SelectMany(s => s.GetProperty("felder").EnumerateArray());

    private static bool HatFeld(JsonElement data, string id) => Felder(data).Any(f => f.GetProperty("id").GetString() == id);

    /// <summary>Legt über die Schnittstelle einen Vorgang mit Kunde, Termin, Gästen und einer Leistung an.</summary>
    private static string Vorgang()
    {
        SetFirma();
        var vid = Ok("vorgang.neu", new { typ = "B2C", art = "Hochzeit", kundeId = 0 }).GetProperty("vid").GetString()!;
        Ok("vorgang.open", new { vid, view = "kunde" });
        var k = new Dictionary<string, object> { ["k.Typ"] = "B2C", ["k.Anrede"] = "Frau", ["k.Vorname"] = "Erika", ["k.Nachname"] = "Mustermann", ["k.Strasse"] = "Hauptstraße 1", ["k.PLZ"] = "01067", ["k.Ort"] = "Dresden", ["k.Email"] = "kunde@example.org" };
        Ok("vorgang.open", new { vid, view = "veranstaltung", save = new { view = "kunde", werte = k } });
        var v = new Dictionary<string, object> { ["v.Datum"] = Heute(200).ToString("yyyy-MM-dd"), ["v.Beginn"] = "16:00", ["v.Ende"] = "23:00", ["v.RaumID"] = "2", ["v.Veranstaltungsart"] = "Hochzeit" };
        Ok("vorgang.open", new { vid, view = "gaeste", save = new { view = "veranstaltung", werte = v } });
        var g = new Dictionary<string, object> { ["v.Personen"] = 80, ["v.MindestPersonen"] = 70, ["v.Serviceform"] = "Menü", ["v.PersonenCirca"] = false };
        var l = Ok("vorgang.open", new { vid, view = "leistungen", save = new { view = "gaeste", werte = g } });
        var id = l.GetProperty("data").GetProperty("katalog").GetProperty("tiles")[0].GetProperty("id").GetInt32();
        var r = Ok("vorgang.posAdd", new { vid, id });
        Assert.True(r.GetProperty("auswahl").GetProperty("pos").GetArrayLength() >= 1);
        return vid;
    }

    [Fact]
    public void Anmeldung_FalschePinUndOhneAnmeldungGesperrt()
    {
        Ok("auth.logout");
        Assert.Equal("auth", Fail("dashboard.get").Kind);
        Assert.False(Ok("app.boot").GetProperty("loggedIn").GetBoolean());
        Assert.Equal(3, Ok("app.boot").GetProperty("users").GetArrayLength());
        var f = Fail("auth.login", new { name = "Administrator", pin = "1234" });
        Assert.Equal("app", f.Kind);
        Assert.Contains("Anmeldung fehlgeschlagen", f.Error);
        var r = Ok("auth.login", new { name = "Administrator", pin = "0000" });
        Assert.Equal("ADMIN", r.GetProperty("session").GetProperty("role").GetString());
        Assert.Contains(r.GetProperty("meldungen").EnumerateArray(), m => m.GetString()!.Contains("Start-PIN 0000"));
        Assert.Equal(10, Ok("dashboard.get").GetProperty("kpis").GetArrayLength());
    }

    [Fact]
    public void Start_OhneAnmeldungNurWennEingeschaltet()
    {
        Security.SetSession("", "");
        var r = Ok("app.start");
        Assert.False(r.GetProperty("session").GetProperty("loggedIn").GetBoolean());
        Assert.False(r.GetProperty("auto").GetBoolean());
        Db.SetCfg("SYS_OHNE_ANMELDUNG", "1");
        r = Ok("app.start");
        Assert.True(r.GetProperty("auto").GetBoolean());
        Assert.True(r.GetProperty("session").GetProperty("loggedIn").GetBoolean());
        Assert.Equal("ADMIN", Security.UserRole);
        Assert.False(Ok("settings.anmeldung").GetProperty("mitPin").GetBoolean());
        Assert.True(Ok("settings.anmeldung", new { an = true }).GetProperty("mitPin").GetBoolean());
        Security.SetSession("", "");
        Assert.False(Ok("app.start").GetProperty("session").GetProperty("loggedIn").GetBoolean());
    }

    [Fact]
    public void Nachricht_DesFensterprogramms()
    {
        using var ok = JsonDocument.Parse(UiApi.HandleMessage("{\"id\":7,\"method\":\"app.boot\",\"args\":{}}")!);
        Assert.Equal(7, ok.RootElement.GetProperty("id").GetInt32());
        Assert.True(ok.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("Administrator", ok.RootElement.GetProperty("result").GetProperty("user").GetString());
        using var err = JsonDocument.Parse(UiApi.HandleMessage("{\"id\":8,\"method\":\"vorgang.open\",\"args\":{\"vid\":\"X\"}}")!);
        Assert.Equal(8, err.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("app", err.RootElement.GetProperty("kind").GetString());
        Assert.Null(UiApi.HandleMessage("{\"selftestShot\":\"01\"}"));
        Assert.Null(UiApi.HandleMessage("kein json"));
    }

    [Fact]
    public void Aufruf_WirftNie()
    {
        Assert.Equal("bug", Fail("gibt.es.nicht").Kind);
        using var doc = JsonDocument.Parse(UiApi.Call("vorgang.open", "{kaputt"));
        Assert.False(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("app", Fail("vorgang.open", new { vid = "V-0000-0000" }).Kind);
    }

    [Fact]
    public void Einrichtung_SpeichertAlleSchritte()
    {
        Ok("setup.reset", new { wahl = "BEISPIELE" });
        Assert.False(Setup.Eingerichtet);
        var s = Ok("setup.open", new { schritt = 0 }).GetProperty("step");
        Assert.Equal(6, s.GetProperty("titel").GetArrayLength());
        Ok("setup.open", new { schritt = 1, save = new { schritt = 0, daten = new Dictionary<string, object> { ["FIRMA_NAME"] = "Gasthof Test GmbH", ["FIRMA_ANSCHRIFT"] = "Weg 1, 01067 Dresden" } } });
        Assert.Equal("Gasthof Test GmbH", Db.Cfg("FIRMA_NAME"));
        Ok("setup.open", new { schritt = 2, save = new { schritt = 1, daten = new Dictionary<string, object> { ["SPEISEN"] = true, ["HOTEL"] = false, ["KALKULATION"] = true } } });
        Assert.True(Setup.Hat("SPEISEN"));
        Assert.False(Setup.Hat("HOTEL"));
        Ok("setup.open", new { schritt = 3, save = new { schritt = 2, daten = new { zeilen = new object[] { new { id = 0, name = "Wintergarten", kap = 45, weg = false }, new { id = 0, name = "", kap = 10, weg = false } } } } });
        var raum = Assert.Single(Db.AllRows("tblRaeume"), r => r.N("Aktiv") == 1);
        Assert.Equal("Wintergarten", raum.S("Name"));
        Assert.Equal(45, raum.I("KapazitaetMax"));
        var zahlung = new Dictionary<string, object>
        {
            ["POL_ZAHLUNGSZIEL_B2C"] = 14, ["POL_ZAHLUNGSZIEL_B2B"] = 21, ["POL_ZAHLUNGSZIEL_OEFF"] = 30, ["POL_ANZAHLUNG_VORBELEGEN"] = "1",
            ["POL_ANZAHLUNG_STANDARD_PROZENT"] = 30, ["POL_MELDEFRIST_TAGE"] = 7, ["POL_TOLERANZ_PROZENT"] = 5, ["POL_KINDER_REGEL"] = "Kinder bis 5 Jahre frei", ["POL_KORKGELD"] = 12.5,
        };
        var st = Ok("setup.open", new { schritt = 4, save = new { schritt = 3, daten = zahlung } }).GetProperty("step");
        Assert.Equal(14, Db.CfgN("POL_ZAHLUNGSZIEL_B2C"));
        Assert.Equal("1", Db.Cfg("POL_ANZAHLUNG_VORBELEGEN"));
        Assert.Equal("7", Db.Cfg("POL_MELDEFRIST_TAGE"));
        Assert.Contains("ersetzen keine Rechtsberatung", st.GetProperty("data").GetProperty("rechtshinweis").GetString());
        // Staffel muss zum Termin hin steigen – fachlicher Fehler statt Absturz
        var f = Fail("setup.open", new { schritt = 5, save = new { schritt = 4, daten = new { ja = true, zeilen = new[] { new { tage = 30, pct = 80 }, new { tage = 7, pct = 50 } } } } });
        Assert.Equal("app", f.Kind);
        var fertig = Ok("setup.open", new { schritt = 5, save = new { schritt = 4, daten = new { ja = true, zeilen = new[] { new { tage = 30, pct = 50 }, new { tage = 7, pct = 80 }, new { tage = 0, pct = 0 } } } } }).GetProperty("step");
        Assert.Equal(2, Setup.Storno().Count);
        Assert.Contains("mindestens ein Artikel", fertig.GetProperty("data").GetProperty("offen").GetString());
        Assert.True(Ok("setup.open", new { abschliessen = true }).GetProperty("fertig").GetBoolean());
        Assert.True(Setup.Eingerichtet);
    }

    [Fact]
    public void Artikel_AnlegenAendernUndBereiche()
    {
        var vorher = Db.AllRows("tblKatalog").Count;
        var form = Ok("artikel.form", new { id = 0, kat = "Speisen", gang = "Hauptgang" });
        Assert.Equal("Neuer Artikel", form.GetProperty("titel").GetString());
        Assert.Equal("Hauptgang", form.GetProperty("werte").GetProperty("gang").GetString());
        Assert.Equal("app", Fail("artikel.save", new { id = 0, name = " ", kat = "Speisen", ust = "19", netto = 10 }).Kind);
        Ok("artikel.save", new { id = 0, name = "Testbraten", beschr = "mit Klößen", kat = "Speisen", ust = "7", netto = 20.0, einheit = "Person", gang = "Hauptgang", kost = "", schnell = true, aktiv = true, kosten = 8.0, mind = 1 });
        Assert.Equal(vorher + 1, Db.AllRows("tblKatalog").Count);
        var neu = Db.AllRows("tblKatalog").Last();
        Assert.Equal("Testbraten", neu.S("Bezeichnung"));
        Assert.Equal(20, neu.N("UVP"));
        Assert.Equal(1, neu.N("Schnellwahl"));
        var liste = Ok("artikel.list", new { kat = "Speisen" });
        var eintrag = liste.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("id").GetInt32() == neu.I("ID"));
        Assert.Equal("21,40 €", eintrag.GetProperty("brutto").GetString());
        Assert.Contains("★", eintrag.GetProperty("name").GetString());
        Ok("artikel.save", new { id = neu.I("ID"), name = "Testbraten", beschr = "", kat = "Technik", ust = "19", netto = 25.0, einheit = "Pauschal", gang = "Hauptgang", kost = "vegan", schnell = false, aktiv = false, kosten = 0, mind = 1 });
        var geaendert = Catalog.GetItem(neu.I("ID"));
        Assert.Equal("", geaendert.S("Gang"));       // Gang und Kostform gibt es nur bei Speisen
        Assert.Equal("", geaendert.S("Kost"));
        Assert.Equal(0, geaendert.N("Aktiv"));
    }

    [Fact]
    public void Kernprozess_VonDerAbspracheBisZurUnterzeichnetenPdf()
    {
        var vid = Vorgang();
        var head = Ok("vorgang.open", new { vid, view = "konditionen" }).GetProperty("head");
        Assert.Equal("Erika Mustermann", head.GetProperty("kunde").GetString());
        Assert.EndsWith("€", head.GetProperty("summe").GetString());      // Privatkunde: Bruttosumme ohne Zusatz
        Assert.Equal(7, head.GetProperty("ablauf").GetArrayLength());
        Assert.Equal(80, Agreement.GetVorgang(vid).I("Personen"));
        Assert.Equal(2, Agreement.GetVorgang(vid).I("RaumID"));

        // Live-Vorschau, dann speichern und prüfen
        var live = Ok("vorgang.open", new { vid, view = "vertrag" }).GetProperty("data");
        Assert.Equal(0, live.GetProperty("cid").GetInt32());
        Assert.Contains("Mustermann", live.GetProperty("html").GetString());
        Assert.Equal("app", Fail("vertrag.approve", new { vid, cid = 0 }).Kind);
        var s = Ok("vertrag.save", new { vid });
        var cid = s.GetProperty("data").GetProperty("cid").GetInt32();
        Assert.True(cid > 0);
        Assert.True(s.GetProperty("data").GetProperty("findings").GetArrayLength() > 0);
        Assert.Contains(s.GetProperty("meldungen").EnumerateArray(), m => m.GetString()!.Contains(LegalCheck.DISCLAIMER));
        Assert.Contains(LegalCheck.DISCLAIMER, s.GetProperty("data").GetProperty("detail").GetString());
        Assert.Contains("Verifizierungsstatus", s.GetProperty("data").GetProperty("findings")[0].GetProperty("detail").GetString());
        var adv = Ok("vertrag.adversarial", new { vid, cid });
        Assert.Contains("ANGRIFFSPUNKTE", adv.GetProperty("text").GetString());

        // Unterschrift erst nach Freigabe und Bestätigung
        Assert.Equal("app", Fail("abschluss.bestaetigen", new { vid, wert = true }).Kind);
        var a = Ok("vertrag.approve", new { vid, cid });
        if (a.GetProperty("eingabe").ValueKind != JsonValueKind.Null) a = Ok("vertrag.approve", new { vid, cid, hinweis = "Test: dokumentierte Freigabe" });
        Assert.Contains("freigegeben", a.GetProperty("meldung").GetString());
        Assert.Equal("app", Fail("abschluss.signInfo", new { vid, rolle = "KUNDE" }).Kind);
        Assert.True(Ok("abschluss.bestaetigen", new { vid, wert = true }).GetProperty("bestaetigt").GetBoolean());
        var info = Ok("abschluss.signInfo", new { vid, rolle = "KUNDE" });
        Assert.Equal("Erika Mustermann", info.GetProperty("name").GetString());
        Assert.Equal("app", Fail("abschluss.sign", new { vid, rolle = "KUNDE", name = "Erika Mustermann", png = "kein-bild" }).Kind);
        Assert.True(Ok("abschluss.sign", new { vid, rolle = "KUNDE", name = "Erika Mustermann", png = "data:image/png;base64," + Png1x1, tinte = "[[[1,1,0.5]]]" }).GetProperty("sigKunde").GetBoolean());
        Assert.True(Ok("abschluss.sign", new { vid, rolle = "FIRMA", name = "Administrator", png = Png1x1 }).GetProperty("sigFirma").GetBoolean());
        Assert.True(SignatureStore.Ink(SignatureStore.Get(cid, "KUNDE")).Length > 0);

        var fin = Ok("abschluss.final", new { vid });
        var pdf = fin.GetProperty("pfad").GetString()!;
        Assert.True(File.Exists(pdf) && new FileInfo(pdf).Length > 5000);
        Assert.True(fin.GetProperty("data").GetProperty("abgeschlossen").GetBoolean());
        Assert.Equal(1, Contract.GetContract(cid).N("Gesperrt"));
        Assert.Contains("PDF-Datei: unverändert", Ok("abschluss.integritaet", new { vid }).GetProperty("meldung").GetString());
        Ok("abschluss.openSigned", new { vid });
        Assert.Contains(pdf, _host.Opened);
        var unterzeichnet = Ok("vertrag.view", new { vid, cid }).GetProperty("html").GetString()!;
        Assert.Equal(2, unterzeichnet.Split("data:image/png;base64,").Length - 1);

        // E-Mail in die Warteschlange, Akte, Übersicht
        var mail = Ok("mail.prepare", new { vid, vorlage = "VERTRAG" });
        Assert.Equal("VERTRAG_UNTERZEICHNET", mail.GetProperty("vorlage").GetString());
        Assert.Equal("kunde@example.org", mail.GetProperty("an").GetString());
        Ok("mail.send", new { vid, vorlage = "VERTRAG", an = "kunde@example.org", cc = "", betreff = mail.GetProperty("betreff").GetString(), text = mail.GetProperty("text").GetString(), sofort = false });
        Assert.Equal(1, Mail.QueueCount());
        var akte = Ok("akte.note", new { vid, typ = "Aushandlung", betreff = "Preis", inhalt = "Kunde wünschte …", relevant = true });
        Assert.Equal("Aushandlung", akte.GetProperty("journal")[0].GetProperty("typ").GetString());
        Assert.True(Ok("vorgang.open", new { vid, view = "akte" }).GetProperty("data").GetProperty("dokumente").GetArrayLength() >= 1);
        Assert.Contains(Ok("vorgaenge.list").GetProperty("rows").EnumerateArray(), r => r.GetProperty("vid").GetString() == vid);

        // Nach dem Abschluss: Änderung ⇒ Nachtrag statt neuer Vertragsversion
        Ok("vorgang.save", new { vid, view = "gaeste", werte = new Dictionary<string, object> { ["v.Personen"] = 90 } });
        var n = Ok("vertrag.save", new { vid }).GetProperty("data");
        Assert.Contains(n.GetProperty("versionen").EnumerateArray(), x => x.GetProperty("text").GetString()!.Contains("Nachtrag"));
        Assert.Contains("Vergleich", Ok("vertrag.compare", new { vid, cid = n.GetProperty("cid").GetInt32() }).GetProperty("titel").GetString());
    }

    [Fact]
    public void Kundenmodus_VerbirgtAlleInternenAngaben()
    {
        var vid = Vorgang();
        var anderer = Ok("vorgang.neu", new { typ = "B2B", art = "Tagung", kundeId = 0 }).GetProperty("vid").GetString()!;
        Ok("vorgang.save", new { vid, view = "konditionen", werte = new Dictionary<string, object> { ["v.RabattProzent"] = 5, ["v.Budget"] = 9000 } });
        Assert.Equal(5, Agreement.GetVorgang(vid).N("RabattProzent"));

        // intern: Kalkulationszeile, Reiter, Rabattfeld vorhanden
        var intern = Ok("vorgang.open", new { vid, view = "leistungen" });
        Assert.NotEqual(JsonValueKind.Null, intern.GetProperty("data").GetProperty("auswahl").GetProperty("intern").ValueKind);
        Assert.True(intern.GetProperty("head").GetProperty("tabs").GetProperty("kalkulation").GetBoolean());
        Assert.True(HatFeld(Ok("vorgang.open", new { vid, view = "konditionen" }).GetProperty("data"), "v.RabattProzent"));
        Assert.Contains("Selbstkosten", Ok("vorgang.posPreisInfo", new { vid, posId = Catalog.Positions(vid)[0].I("ID") }).GetProperty("intern").GetString());

        Assert.True(Ok("auth.kundenmodus", new { an = true, vid }).GetProperty("kundenmodus").GetBoolean());
        foreach (var view in new[] { "kunde", "veranstaltung", "gaeste", "leistungen", "konditionen", "vertrag", "unterschrift", "kalkulation", "akte" })
        {
            var roh = UiApi.Call("vorgang.open", JsonSerializer.Serialize(new { vid, view }));
            foreach (var wort in new[] { "Deckungsbeitrag", "Selbstkosten", "Marge", "INTERN", "Richtlinie", "RabattProzent", "Budget", "Prüfergebnis", "Angriffspunkte", "journal" })
                Assert.DoesNotContain(wort, roh);
        }
        var k = Ok("vorgang.open", new { vid, view = "kalkulation" });
        Assert.Equal("leistungen", k.GetProperty("view").GetString());          // interne Ansichten werden umgeleitet
        Assert.False(k.GetProperty("head").GetProperty("tabs").GetProperty("akte").GetBoolean());
        Assert.Equal("", k.GetProperty("head").GetProperty("hinweis").GetString());
        Assert.Equal(JsonValueKind.Null, k.GetProperty("data").GetProperty("auswahl").GetProperty("intern").ValueKind);
        Assert.False(k.GetProperty("data").GetProperty("katalog").GetProperty("pflegen").GetBoolean());
        Assert.Equal("", Ok("vorgang.posPreisInfo", new { vid, posId = Catalog.Positions(vid)[0].I("ID") }).GetProperty("intern").GetString());
        var v = Ok("vorgang.open", new { vid, view = "vertrag" }).GetProperty("data");
        Assert.Equal(0, v.GetProperty("findings").GetArrayLength());
        Assert.Equal("", v.GetProperty("impact").GetString());

        // interne Felder lassen sich im Kundenmodus auch nicht speichern
        Ok("vorgang.save", new { vid, view = "konditionen", werte = new Dictionary<string, object> { ["v.RabattProzent"] = 50, ["v.ZahlungszielTage"] = 10 } });
        Assert.Equal(5, Agreement.GetVorgang(vid).N("RabattProzent"));
        Assert.Equal(10, Agreement.GetVorgang(vid).N("ZahlungszielTage"));

        // alles Interne ist im Kern gesperrt – auch andere Vorgänge
        foreach (var (m, args) in new (string, object)[] { ("kalk.apply", new { vid, i = 0 }), ("akte.note", new { vid, typ = "Telefonat", betreff = "x" }), ("settings.get", new { }), ("table.get", new { id = "audit" }),
                     ("dashboard.get", new { }), ("vorgaenge.list", new { }), ("artikel.list", new { }), ("setup.open", new { schritt = 0 }), ("vertrag.adversarial", new { vid, cid = 1 }), ("vorgang.open", new { vid = anderer, view = "kunde" }) })
            Assert.Equal("app", Fail(m, args).Kind);

        // Verlassen nur mit PIN
        Assert.Contains("PIN falsch", Fail("auth.kundenmodus", new { an = false, pin = "9999" }).Error);
        Assert.True(Security.Kundenmodus);
        Assert.False(Ok("auth.kundenmodus", new { an = false, pin = "0000" }).GetProperty("kundenmodus").GetBoolean());
        Ok("dashboard.get");
    }

    [Fact]
    public void Leistungen_PreisMengeUndGeschaeftskundeNetto()
    {
        var vid = Vorgang();
        var pos = Catalog.Positions(vid)[0];
        var info = Ok("vorgang.posPreisInfo", new { vid, posId = pos.I("ID") });
        Assert.Contains("inkl. USt", info.GetProperty("label").GetString());
        var brutto = info.GetProperty("wert").GetDouble();
        Ok("vorgang.posPreis", new { vid, posId = pos.I("ID"), wert = brutto - 5 });
        var p2 = Db.Get("tblPositionen", pos.I("ID"))!;
        Assert.Equal(Util.Round2((brutto - 5) / (1 + pos.N("UStSatz") / 100)), p2.N("EinzelNetto"), 2);
        var a = Ok("vorgang.posMenge", new { vid, posId = pos.I("ID"), delta = 1 }).GetProperty("auswahl");
        Assert.True(a.GetProperty("pos")[0].GetProperty("warn").GetBoolean());
        Assert.Contains("zur Empfehlung", a.GetProperty("pos")[0].GetProperty("zeile").GetString());
        Assert.Equal("app", Fail("vorgang.posMenge", new { vid, posId = 0, delta = 1 }).Kind);
        Assert.Equal(0, Ok("vorgang.posRemove", new { vid, posId = pos.I("ID") }).GetProperty("auswahl").GetProperty("pos").GetArrayLength());

        // Geschäftskunde: Preise netto, Firmenfelder sichtbar
        var b2b = Ok("vorgang.neu", new { typ = "B2B", art = "Tagung", kundeId = 0 }).GetProperty("vid").GetString()!;
        Assert.True(HatFeld(Ok("vorgang.open", new { vid = b2b, view = "kunde" }).GetProperty("data"), "k.Firma"));
        Assert.False(HatFeld(Ok("vorgang.open", new { vid, view = "kunde" }).GetProperty("data"), "k.Firma"));
        var t = Ok("vorgang.tiles", new { vid = b2b, tag = "A:", suche = "" }).GetProperty("tiles")[0];
        Assert.EndsWith("netto", t.GetProperty("preis").GetString());
        Ok("vorgang.posAdd", new { vid = b2b, id = t.GetProperty("id").GetInt32() });
        Assert.EndsWith("netto", Ok("vorgang.open", new { vid = b2b, view = "leistungen" }).GetProperty("head").GetProperty("summe").GetString());
    }

    [Fact]
    public void Tabellen_BearbeitenMitSchutzDerGesperrtenFelder()
    {
        var firma = Ok("table.get", new { id = "firma" });
        Assert.All(firma.GetProperty("rows").EnumerateArray(), r => Assert.StartsWith("FIRMA_", r.GetProperty("key").GetString()!.Replace("GERICHTSSTAND", "FIRMA_")));
        var r1 = Ok("table.save", new { id = "firma", key = "FIRMA_TELEFON", werte = new Dictionary<string, string> { ["Schluessel"] = "HACK", ["Wert"] = "0351 123", ["Gruppe"] = "Pfade" } });
        Assert.Equal("0351 123", Db.Cfg("FIRMA_TELEFON"));
        Assert.Equal("Firma", Db.Get("tblConfig", "FIRMA_TELEFON")!.S("Gruppe"));
        Assert.Equal("FIRMA_TELEFON", r1.GetProperty("key").GetString());
        Assert.Equal("app", Fail("table.row", new { id = "firma", key = "POL_MIN_MARGE" }).Kind);      // andere Gruppe

        // Benutzer: Zugangsdaten gelangen nie in die Oberfläche; PIN nur über den eigenen Aufruf
        var benutzer = Ok("table.get", new { id = "benutzer" });
        Assert.DoesNotContain(benutzer.GetProperty("felder").EnumerateArray(), f => f.GetProperty("name").GetString()!.StartsWith("Pin"));
        Assert.DoesNotContain("PinHash", UiApi.Call("table.row", "{\"id\":\"benutzer\",\"key\":\"3\"}"));
        var hash = Db.Get("tblBenutzer", 3)!.S("PinHash");
        Ok("table.save", new { id = "benutzer", key = "3", werte = new Dictionary<string, string> { ["Name"] = "Mitarbeiter", ["Rolle"] = "MA", ["Aktiv"] = "1", ["PinHash"] = "x" } });
        Assert.Equal(hash, Db.Get("tblBenutzer", 3)!.S("PinHash"));
        Assert.Contains("mindestens 4", Ok("table.pin", new { id = "benutzer", key = "3" }).GetProperty("frage").GetString());
        Ok("table.pin", new { id = "benutzer", key = "3", pin = "4711" });
        Assert.True(Security.CheckPin("Mitarbeiter", "4711"));

        // Rechtsdatenbank: Speichern setzt »nicht verifiziert«, Prüfung wird gesondert dokumentiert
        var recht = Ok("table.get", new { id = "recht" });
        Assert.Contains("NICHT verifiziert", recht.GetProperty("hinweis").GetString());
        var key = recht.GetProperty("rows")[0].GetProperty("key").GetString()!;
        Assert.Contains("amtliche Quelle", Ok("table.verify", new { id = "recht", key }).GetProperty("frage").GetString());
        Ok("table.verify", new { id = "recht", key, stand = "Stand geprüft am Testtag" });
        Assert.Equal(LegalKb.ST_GEPRUEFT, Db.Get("tblRecht", key)!.S("Verifiziert"));
        var werte = Ok("table.row", new { id = "recht", key }).GetProperty("werte").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
        werte["Kurzinhalt"] = "geändert";
        werte["Verifiziert"] = LegalKb.ST_GEPRUEFT;
        Ok("table.save", new { id = "recht", key, werte });
        Assert.Equal(LegalKb.ST_UNVERIFIZIERT, Db.Get("tblRecht", key)!.S("Verifiziert"));
        Assert.Equal("app", Fail("table.save", new { id = "recht", werte = new Dictionary<string, string> { ["ID"] = "TEST-1" } }).Kind);     // ohne Quelle

        // Klauseln: neue Version nur nach Rückfrage
        var kl = Ok("table.get", new { id = "klauseln" }).GetProperty("rows")[0].GetProperty("key").GetString()!;
        var kw = Ok("table.row", new { id = "klauseln", key = kl }).GetProperty("werte").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
        var anzahl = Db.AllRows("tblKlauseln").Count;
        kw["Text"] += " (Testzusatz)";
        Assert.Contains("neue Version", Ok("table.save", new { id = "klauseln", key = kl, werte = kw }).GetProperty("frage").GetString());
        Assert.Equal(anzahl, Db.AllRows("tblKlauseln").Count);
        Ok("table.save", new { id = "klauseln", key = kl, werte = kw, bestaetigt = true });
        Assert.Equal(anzahl + 1, Db.AllRows("tblKlauseln").Count);

        // Audit: nur lesend, Kette unversehrt
        Assert.False(Ok("table.get", new { id = "audit" }).GetProperty("knoepfe").GetProperty("speichern").GetBoolean());
        Assert.Equal("app", Fail("table.save", new { id = "audit", key = "1", werte = new Dictionary<string, string> { ["Aktion"] = "x" } }).Kind);
        Assert.Contains("unversehrt", Ok("table.kette", new { id = "audit" }).GetProperty("meldung").GetString());
        Assert.Equal("app", Fail("table.get", new { id = "tblKunden" }).Kind);
    }

    [Fact]
    public void Rechte_MitarbeiterDarfStammdatenNichtAendern()
    {
        Ok("auth.logout");
        Ok("auth.login", new { name = "Mitarbeiter", pin = "0000" });
        Assert.Equal("app", Fail("artikel.save", new { id = 0, name = "X", kat = "Speisen", ust = "19", netto = 1 }).Kind);
        Assert.Equal("app", Fail("setup.open", new { schritt = 0 }).Kind);
        Assert.Equal("app", Fail("table.save", new { id = "firma", key = "FIRMA_NAME", werte = new Dictionary<string, string> { ["Wert"] = "X" } }).Kind);
        Assert.Equal("app", Fail("table.get", new { id = "audit" }).Kind);
        Assert.Equal("app", Fail("setup.reset", new { wahl = "NEU" }).Kind);
        Ok("vorgang.neu", new { typ = "B2C", art = "Hochzeit", kundeId = 0 });
    }

    [Fact]
    public void Zuruecksetzen_BeispielwerteUndKomplettNeu()
    {
        var vid = Vorgang();
        Assert.Contains("Beispielartikel", Ok("setup.reset", new { wahl = "BEISPIELE" }).GetProperty("meldung").GetString());
        Assert.DoesNotContain(Db.AllRows("tblKatalog"), r => r.N("Aktiv") == 1);
        Assert.NotNull(Db.Get("tblVorgaenge", vid));            // Vorgänge bleiben erhalten
        var r = Ok("setup.reset", new { wahl = "NEU" });
        Assert.Contains("PIN 0000", r.GetProperty("meldung").GetString());
        Assert.Equal("Administrator", r.GetProperty("session").GetProperty("user").GetString());
        Assert.Empty(Db.AllRows("tblVorgaenge"));
        Assert.False(Setup.Eingerichtet);
        Assert.True(Db.AllRows("tblRecht").Count > 0);
    }

    [Fact]
    public void Einstellungen_KachelnSmtpPrueflisteDiagnose()
    {
        var s = Ok("settings.get");
        var kacheln = s.GetProperty("gruppen").EnumerateArray().SelectMany(g => g.GetProperty("kacheln").EnumerateArray()).ToList();
        Assert.Equal(23, kacheln.Count);
        foreach (var k in kacheln.Where(k => k.GetProperty("typ").GetString() == "tabelle")) Ok("table.get", new { id = k.GetProperty("id").GetString() });
        Assert.Contains("nicht in der Datenbank", Ok("settings.smtp", new { }).GetProperty("frage").GetString());
        Ok("settings.smtp", new { pw = "geheim-123" });
        Assert.True(Mail.HasSmtpPassword());
        Assert.DoesNotContain(Db.AllRows("tblConfig"), r => r.S("Wert").Contains("geheim-123"));
        var p = Ok("settings.pruefliste").GetProperty("meldung").GetString()!;
        Assert.Contains(_host.Opened, f => f.EndsWith(".pdf") && p.Contains(f) && File.Exists(f));
        _host.FolderAnswer = Path.Combine(TmpPath, "extern");
        Directory.CreateDirectory(_host.FolderAnswer);
        Assert.Contains("Sicherung erstellt", Ok("settings.backupExtern").GetProperty("meldung").GetString());
        Assert.Contains("Aufbewahrungsfrist", Ok("settings.loeschkonzept", new { }).GetProperty("meldung").GetString());
        Assert.True(Ok("diagnose.get", new { }).GetProperty("befunde").GetArrayLength() >= 1);
        Ok("app.quit");
        Assert.True(_host.QuitCalled);
    }

    [Fact]
    public void Vertragsvorschau_MaskiertAlleTexte()
    {
        var vid = Vorgang();
        Ok("vorgang.save", new { vid, view = "kunde", werte = new Dictionary<string, object> { ["k.Nachname"] = "<script>alert(1)</script>", ["k.Vorname"] = "A&B" } });
        var html = Ok("vertrag.view", new { vid, cid = 0 }).GetProperty("html").GetString()!;
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.Contains("A&amp;B", html);
    }

    [Fact]
    public void Oberflaeche_IstEingebettetUndOhneExterneQuellen()
    {
        var index = UiAssets.Get("index.html");
        Assert.NotNull(index);
        Assert.StartsWith("text/html", index!.Value.ContentType);
        Assert.Equal(index.Value.Data, UiAssets.Get("/")!.Value.Data);
        Assert.StartsWith("text/javascript", UiAssets.Get("js/app.js?v=1")!.Value.ContentType);
        Assert.Equal("image/png", UiAssets.Get("/img/logo.png")!.Value.ContentType);
        Assert.Null(UiAssets.Get("../AVTool.Ui.csproj"));
        Assert.Null(UiAssets.Get("js/gibt-es-nicht.js"));
        foreach (var pfad in UiAssets.Paths.Where(p => p.EndsWith(".js") || p.EndsWith(".css") || p.EndsWith(".html")))
        {
            var text = System.Text.Encoding.UTF8.GetString(UiAssets.Get(pfad)!.Value.Data);
            Assert.DoesNotContain("http://", text);          // kein CDN, keine externen Schriften oder Skripte
            Assert.DoesNotContain("https://", text);
            Assert.DoesNotContain("type=\"number\"", text);  // Zahlen, Datum und Uhrzeit nur über die eigene Touch-Auswahl
            Assert.DoesNotContain("type=\"date\"", text);
            Assert.DoesNotContain("type=\"time\"", text);
        }
    }
}
