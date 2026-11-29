using System.Text.RegularExpressions;
using AVTool.Core;
using Xunit;

namespace AVTool.Tests;

/// <summary>Rechtsdatenbank: Abgleich mit der eingebetteten recht.json, Konsistenz der Verweise, druckbare Prüfliste.</summary>
public class RechtsdatenbankTests : TestBase
{
    [Fact]
    public void ErstbefuellungBleibtUnverifiziert()
    {
        var alle = Db.AllRows("tblRecht");
        Assert.All(alle, r => Assert.Equal(LegalKb.StUnverifiziert, r.S("Verifiziert")));
        Assert.All(alle, r => Assert.False(r.D("LetztePruefung").HasValue));
        Assert.All(alle, r => Assert.True(r.B("Quelle"), r.S("ID")));
        Assert.All(alle, r => Assert.True(r.B("Kurzinhalt") && r.B("Anwendungsbereich"), r.S("ID")));
        Assert.Empty(Db.AllRows("tblRechtsprechung"));
    }

    [Fact]
    public void AlleKlauselverweiseExistierenInDerRechtsdatenbank()
    {
        foreach (var k in Db.AllRows("tblKlauseln"))
            foreach (var rid in k.S("Rechtsgrundlagen").Split(';', StringSplitOptions.RemoveEmptyEntries))
                Assert.True(LegalKb.Exists(rid.Trim()), $"Klausel {k.S("KlauselKey")}: Rechtsgrundlage {rid} fehlt in tblRecht");
    }

    [Fact]
    public void SyncUebernimmtAbgleichvermerkOhneVerifizierung()
    {
        int vorher = Db.AllRows("tblRecht").Count;
        var erg = LegalKb.SyncFromData();
        Assert.Equal(0, erg.Neu);
        Assert.Equal(0, erg.Entfernt);
        Assert.Equal(vorher, Db.AllRows("tblRecht").Count);
        var r = Db.Get("tblRecht", "BGB-312G")!;
        Assert.Matches(new Regex(@"^Abgleich mit gesetze-im-internet\.de am 29\.11\.2026: Paragraf vorhanden, (amtliche Überschrift ».+«|ohne amtliche Überschrift)$"), r.S("Stand"));
        Assert.Equal(LegalKb.StUnverifiziert, r.S("Verifiziert"));
        Assert.Equal("UNVERIFIZIERT", LegalKb.Status("BGB-312G"));
        // Vermerk hat überall dieselbe Form oder ist leer (EU-Recht, Landesrecht, ganze Gesetze)
        foreach (var x in Db.AllRows("tblRecht"))
        {
            Assert.Equal(LegalKb.StUnverifiziert, x.S("Verifiziert"));
            if (x.B("Stand")) Assert.StartsWith("Abgleich mit gesetze-im-internet.de am ", x.S("Stand"));
        }
        Assert.Equal("", Db.Get("tblRecht", "DSGVO-6")!.S("Stand"));
        // zweiter Lauf: nichts mehr zu tun
        Assert.Equal(0, LegalKb.SyncFromData().Aenderungen);
    }

    [Fact]
    public void SyncUeberschreibtKeineManuellGeprueftenEintraege()
    {
        LegalKb.SyncFromData();
        // manuell geprüfter Eintrag mit abweichendem Inhalt bleibt vollständig erhalten
        Db.Update("tblRecht", "BGB-305", new Row { ["Kurzinhalt"] = "Vom Anwalt angepasst" });
        LegalKb.MarkVerified("BGB-305", "Fassung vom Testtag");
        // unverifizierter Eintrag mit altem Inhalt wird aktualisiert, fehlender Eintrag ergänzt
        string soll = Db.Get("tblRecht", "BGB-307")!.S("Kurzinhalt");
        Db.Update("tblRecht", "BGB-307", new Row { ["Kurzinhalt"] = "veralteter Text", ["Stand"] = "" });
        Db.Delete("tblRecht", "BGB-309-5");
        // eigener (importierter) Eintrag, der nicht in recht.json steht
        Db.Insert("tblRecht", new Row { ["ID"] = "EIGEN-1", ["Gesetz"] = "Hausordnung", ["Paragraf"] = "§ 1", ["Quelle"] = "intern", ["Verifiziert"] = LegalKb.StUnverifiziert });

        var erg = LegalKb.SyncFromData();
        Assert.Equal(1, erg.Neu);
        Assert.Equal(1, erg.Aktualisiert);
        Assert.Equal(1, erg.Geschuetzt);
        var g = Db.Get("tblRecht", "BGB-305")!;
        Assert.Equal("Vom Anwalt angepasst", g.S("Kurzinhalt"));
        Assert.Equal("Fassung vom Testtag", g.S("Stand"));
        Assert.Equal(LegalKb.StGeprueft, g.S("Verifiziert"));
        Assert.Equal("OK", LegalKb.Status("BGB-305"));
        Assert.Equal(soll, Db.Get("tblRecht", "BGB-307")!.S("Kurzinhalt"));
        Assert.Equal("UNVERIFIZIERT", LegalKb.Status("BGB-309-5"));
        Assert.True(LegalKb.Exists("EIGEN-1"));
    }

    [Fact]
    public void SyncLoeschtEntfernteEintraegeNurWennUnverifiziert()
    {
        // In der mitgelieferten Liste steht derzeit kein entfernter Eintrag; keine der IDs darf noch in recht.json vorkommen.
        Assert.All(LegalKb.EntfernteIds, id => Assert.False(LegalKb.Exists(id)));
        const string a = "ALT-ENTFERNT-1";
        var weg = new[] { a };
        Db.Insert("tblRecht", new Row { ["ID"] = a, ["Gesetz"] = "X", ["Paragraf"] = "§ 1", ["Quelle"] = "q", ["Verifiziert"] = LegalKb.StUnverifiziert });
        Assert.Equal(1, LegalKb.SyncFromData(weg).Entfernt);
        Assert.False(LegalKb.Exists(a));
        Db.Insert("tblRecht", new Row { ["ID"] = a, ["Gesetz"] = "X", ["Paragraf"] = "§ 1", ["Quelle"] = "q", ["Verifiziert"] = LegalKb.StUnverifiziert });
        LegalKb.MarkVerified(a, "vom Benutzer geprüft");
        var erg = LegalKb.SyncFromData(weg);
        Assert.Equal(0, erg.Entfernt);
        Assert.Equal(1, erg.Geschuetzt);
        Assert.True(LegalKb.Exists(a));
        Assert.Equal("OK", LegalKb.Status(a));
    }

    [Fact]
    public void PrueflisteAlsPdf()
    {
        SetFirma();
        LegalKb.SyncFromData();
        string pfad = LegalPruefliste.Export(Path.Combine(TmpPath, "pruefliste", "Pruefliste_Rechtsgrundlagen.pdf"));
        Assert.True(File.Exists(pfad));
        Assert.True(new FileInfo(pfad).Length > 5 * 1024);
        byte[] kopf = File.ReadAllBytes(pfad).Take(5).ToArray();
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(kopf));
        Assert.Equal(Db.AllRows("tblRecht").Count, LegalPruefliste.Rechtsgrundlagen().Count);
        Assert.Equal(52, LegalPruefliste.AktiveKlauseln().Count);
        Assert.Equal("§ 309 Nr. 5 BGB", LegalPruefliste.Fundstelle(Db.Get("tblRecht", "BGB-309-5")!));
        // Reihenfolge: § 13 vor § 104 vor § 312 vor § 312a
        var ids = LegalPruefliste.Rechtsgrundlagen().Select(r => r.S("ID")).ToList();
        Assert.True(ids.IndexOf("BGB-13") < ids.IndexOf("BGB-126"));
        Assert.True(ids.IndexOf("BGB-126") < ids.IndexOf("BGB-312"));
        Assert.True(ids.IndexOf("BGB-312") < ids.IndexOf("BGB-312A"));
        Assert.True(ids.IndexOf("BGB-309-5") < ids.IndexOf("BGB-309-12"));
    }
}
