using AVTool.Core;
using Xunit;

namespace AVTool.Tests;

/// <summary>Einrichtung von Grund auf: Beispielwerte entfernen, nur Eingerichtetes erscheint im Vertrag.</summary>
public class SetupTests : TestBase
{
    [Fact]
    public void BeispieleEntfernen_LeertStammdatenUndRichtlinien()
    {
        var bericht = Setup.BeispieleEntfernen();
        Assert.Contains("gelöscht", bericht);
        Assert.Empty(Db.AllRows("tblKatalog"));
        Assert.Empty(Db.AllRows("tblRaeume"));
        Assert.Empty(Db.AllRows("tblRegeln"));
        Assert.Equal("", Db.Cfg("POL_STORNO_B2C"));
        Assert.Equal(0, Db.CfgN("KALK_LOHN_SERVICE"));
        Assert.False(Setup.Eingerichtet);
        Assert.False(Setup.Hat("STUNDEN"));
        Assert.Empty(Setup.Kategorien().Where(k => k is "Raummieten" or "Verlängerungsstunden" or "Sonderöffnungszeiten"));
        Assert.NotEmpty(Db.AllRows("tblKlauseln"));     // Vertragsbausteine und Rechtsdatenbank bleiben
        Assert.NotEmpty(Db.AllRows("tblRecht"));
    }

    [Fact]
    public void BeispieleEntfernen_VerwendeteArtikelWerdenNurAbgeschaltet()
    {
        var vid = Agreement.NewVorgang(MakeKunde(), "Hochzeit");
        var v = Agreement.GetVorgang(vid);
        v["Personen"] = 40; v["Datum"] = Heute(100); v["Beginn"] = "17:00"; v["Ende"] = "23:00";
        Agreement.SaveVorgang(v);
        Catalog.AddPosition(vid, 14);
        Setup.BeispieleEntfernen();
        var rest = Db.AllRows("tblKatalog");
        Assert.Single(rest);
        Assert.Equal(0, rest[0].N("Aktiv"));
        Assert.Single(Catalog.Positions(vid));
        Assert.True(Catalog.Totals(vid).N("Netto") > 0);
    }

    [Fact]
    public void LeererBetrieb_VertragOhneNichtEingerichteteRegelungen()
    {
        Setup.BeispieleEntfernen();
        SetFirma();
        Setup.Setze("SPEISEN", true);
        Db.SetCfg("POL_MELDEFRIST_TAGE", "7");
        Db.SetCfg("POL_TOLERANZ_PROZENT", "0");
        Db.SetCfg("POL_ZAHLUNGSZIEL_B2C", "14");
        Db.Insert("tblRaeume", new Row { ["ID"] = Db.NextId("tblRaeume"), ["Name"] = "Gaststube", ["KapazitaetMax"] = 60, ["Aktiv"] = 1 });
        Catalog.SaveItem(new Row { ["Kategorie"] = "Speisen", ["Bezeichnung"] = "Festmenü", ["NettoVK"] = 40.0, ["UStSatz"] = 7.0, ["Einheit"] = "Person", ["Aktiv"] = 1 });
        Setup.Abschliessen();
        Assert.Empty(Setup.Offen());

        var vid = Agreement.NewVorgang(MakeKunde(), "Geburtstagsfeier");
        var v = Agreement.GetVorgang(vid);
        v["Personen"] = 30; v["MindestPersonen"] = 30; v["Datum"] = Heute(90); v["Beginn"] = "17:00"; v["Ende"] = "23:30";
        v["RaumID"] = Db.AllRows("tblRaeume")[0].I("ID"); v["Serviceform"] = "Menü";
        Agreement.SaveVorgang(v);
        Assert.Equal(14, Agreement.GetVorgang(vid).N("ZahlungszielTage"));
        Catalog.AddPosition(vid, Db.AllRows("tblKatalog")[0].I("ID"));
        Assert.DoesNotContain(Policy.Check(vid), d => d.S("Stufe") == "BLOCK");

        var cid = Contract.CreateDraft(vid);
        var klauseln = Contract.StoredClauses(cid);
        var fehlend = klauseln.Where(k => k.S("Text").Contains(Contract.Fehlt)).Select(k => k.S("KlauselKey") + ": " + k.S("Text")).ToList();
        Assert.True(fehlend.Count == 0, "Fehlende Angaben: " + string.Join(" || ", fehlend));
        Assert.DoesNotContain(klauseln, k => k.S("KlauselKey").StartsWith("STORNO"));
        Assert.DoesNotContain(klauseln, k => k.S("KlauselKey") is "VERLAENGERUNG" or "MITGEBRACHTES" or "SONDEROEFFNUNG");

        // Mit eingerichteter Stornostaffel erscheint die Regelung
        Setup.SetzeStorno(new[] { (30, 50.0), (60, 25.0), (0, 80.0) });
        Assert.Equal("60:25;30:50;0:80", Db.Cfg("POL_STORNO_B2C"));
        Assert.Contains(Contract.SelectClauses(Contract.BuildContext(vid)), k => k.S("KlauselKey") == "STORNO_B2C");
        Assert.Throws<AppError>(() => Setup.SetzeStorno(new[] { (30, 50.0), (10, 20.0) }));
    }
}
