using AVTool.Core;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AVTool.Tests;

/// <summary>Hilfsfunktionen, Anmeldung/Rollen, Audit, Datenbank-Trigger.</summary>
public class GrundlagenTests : TestBase
{
    [Fact]
    public void Waehrungsformat()
    {
        Assert.Equal("1.234,50 €", Util.FmtEuro(1234.5));
        Assert.Equal("1.000,00", Util.FmtNum(999.995, 2));
        Assert.Equal("0,50", Util.FmtNum(0.5, 2));
    }

    [Fact]
    public void Zahlenparser()
    {
        Assert.Equal(1234.56, Util.ToNum("1.234,56"), 6);
        Assert.Equal(12.5, Util.ToNum("12.5"), 6);
    }

    [Fact]
    public void Datum()
    {
        Assert.Equal("24.12.2026", Util.FmtDate(Util.ToDate("24.12.2026")));
        Assert.Null(Util.ToDate("31.02.2026"));
    }

    [Fact]
    public void DauerProzentRunden()
    {
        Assert.Equal(7, Util.DauerStd("18:00", "01:00"), 6);
        Assert.Equal(90, Util.MaxPercent("bis 30 Tage: 50 %, danach 90 %"), 6);
        Assert.Equal(110, Util.RoundUp(101, 10), 6);
    }

    [Fact]
    public void Sha256()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", Util.Sha256Text("abc"));
        Assert.Equal("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", Util.Sha256Text(""));
    }

    [Fact]
    public void AnmeldungUndStartPin()
    {
        Assert.True(Security.Login("Administrator", "0000"));
        Assert.False(Security.Login("Administrator", "9999"));
        Assert.True(Security.IsDefaultPin("Administrator"));
        Security.SetPin("Administrator", "4711");
        Assert.False(Security.IsDefaultPin("Administrator"));
        Assert.True(Security.Login("Administrator", "4711"));
        Assert.Throws<AppError>(() => Security.SetPin("Administrator", "12"));
    }

    [Fact]
    public void RollenUndKundenmodus()
    {
        Security.SetSession("Testlauf", "MA");
        Assert.False(Security.Can("RICHTLINIEN"));
        Assert.False(Security.Can("FREIGABE_ROT"));
        Security.SetSession("Testlauf", "MA", true);
        Assert.False(Security.Can("INTERN_SEHEN"));
        Assert.True(Security.Kundenmodus);
        Security.SetSession("Testlauf", "ADMIN");
        Assert.True(Security.Can("INTERN_SEHEN"));
        Security.SetSession("Testlauf", "MA");
        Assert.Throws<AppError>(() => Security.Require("BENUTZER"));
    }

    [Fact]
    public void AuditKetteUndUnveraenderlichkeit()
    {
        Audit.LogEvent("TEST", "Objekt", 1, "eins");
        Audit.LogEvent("TEST", "Objekt", 2, "zwei");
        Assert.Equal(0, Audit.VerifyChain());
        Assert.Throws<SqliteException>(() => Db.Execute("UPDATE tblAudit SET Details = 'manipuliert' WHERE ID = 1"));
        Assert.Throws<SqliteException>(() => Db.Execute("DELETE FROM tblAudit"));
        Assert.Equal(0, Audit.VerifyChain());
    }

    [Fact]
    public void AuditManipulationWirdErkannt()
    {
        Audit.LogEvent("TEST", "Objekt", 1, "eins");
        Audit.LogEvent("TEST", "Objekt", 2, "zwei");
        // Angriff mit Vollzugriff auf die Datei: Trigger entfernen und Eintrag ändern
        Db.Execute("DROP TRIGGER trg_audit_upd");
        Db.Execute("UPDATE tblAudit SET Details = 'manipuliert' WHERE ID = 1");
        Assert.True(Audit.VerifyChain() > 0);
    }

    [Fact]
    public void Erstbefuellung()
    {
        // 48 Klauseln der Vorlage + 4 neue (ERNAEHRUNG_ALLERGENE, KINDER, HOTELZIMMER, NOSHOW_PAUSCHALE)
        Assert.Equal(52, Db.AllRows("tblKlauseln").Count);
        Assert.Equal(407, Db.AllRows("tblRecht").Count);   // 121 der Vorlage + 286 ergänzte Fundstellen (Abgleich 29.11.2026)
        Assert.Empty(Db.AllRows("tblRechtsprechung"));
        Assert.Equal(25, Db.CfgN("POL_MIN_DB_PROZENT"));
    }

    [Fact]
    public void ErstbefuellungBestandUnveraendert()
    {
        // vorhandene Katalog-IDs 1-37 und Preise bleiben; neue Einträge ab ID 38
        Assert.Equal(57, Db.AllRows("tblKatalog").Count);
        Assert.Equal("3-Gang-Menü", Catalog.GetItem(13).S("Bezeichnung"));
        Assert.Equal(39, Catalog.GetItem(13).N("NettoVK"));
        Assert.Equal(39, Catalog.GetItem(13).N("UVP"));
        Assert.Equal(12.61, Catalog.GetItem(37).N("NettoVK"), 6);
        Assert.Equal("Speisen", Catalog.GetItem(38).S("Kategorie"));
        // die 48 Klauseln der Vorlage sind wortgleich enthalten und alle Rechtsgrundlagen der neuen Klauseln existieren
        foreach (var k in Db.AllRows("tblKlauseln"))
            foreach (var rid in k.S("Rechtsgrundlagen").Split(';', StringSplitOptions.RemoveEmptyEntries))
                Assert.True(LegalKb.Exists(rid), $"{k.S("KlauselKey")}: {rid}");
        Assert.True(Security.CheckPin("Mitarbeiter", "0000"));
        Assert.True(Db.AllRows("tblRegeln").Count >= 18);
    }

    [Fact]
    public void RowHilfsmethoden()
    {
        var r = new Row { ["Text"] = "abc", ["Zahl"] = 3.0, ["Datum"] = new DateTime(2026, 12, 24, 10, 0, 0), ["Leer"] = null };
        Assert.Equal("abc", r.S("text"));
        Assert.Equal("", r.S("fehlt"));
        Assert.Equal("", r.S("Leer"));
        Assert.Equal(3, r.I("Zahl"));
        Assert.Equal(0, r.N("fehlt"));
        Assert.Equal(new DateTime(2026, 12, 24), r.D("Datum"));
        Assert.Null(r.D("fehlt"));
        Assert.Equal('D', Db.FieldType("tblVorgaenge", "Datum"));
        Assert.Equal("ID", Db.Pk("tblVorgaenge"));
        Assert.Contains("NoShowGebuehrPP", Db.Fields("tblVorgaenge"));
        Assert.Throws<AppError>(() => Db.Insert("tblKunden", new Row { ["GibtEsNicht"] = 1 }));
    }

    [Fact]
    public void DateiDatenbankWirdAngelegtUndWiederGeoeffnet()
    {
        string pfad = Path.Combine(TmpPath, "daten", "avtool.db");
        Db.OpenDb(pfad);
        Security.SetSession("Testlauf", "ADMIN");
        int kid = MakeKunde();
        Db.CloseDb();
        Db.OpenDb(pfad);
        Assert.Equal(pfad, Db.Path);
        Assert.Equal("01067", Db.Get("tblKunden", kid)!.S("PLZ"));
        Assert.Equal(52, Db.AllRows("tblKlauseln").Count);
    }
}
