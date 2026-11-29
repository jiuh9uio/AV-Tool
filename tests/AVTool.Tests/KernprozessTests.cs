using AVTool.Core;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AVTool.Tests;

/// <summary>Kernprozess B2C, Versionierung/Nachtrag, Unveränderlichkeit unterzeichneter Versionen.</summary>
public class KernprozessTests : TestBase
{
    private static (int Kid, string Vid) B2cHochzeit()
    {
        SetFirma();
        int kid = MakeKunde("B2C");
        string vid = MakeVorgang(kid, "Hochzeit", 80, 200);
        Catalog.AddPosition(vid, 1);       // Raummiete Saal 600
        Catalog.AddPosition(vid, 14);      // 4-Gang-Menü 52 x 80
        Catalog.AddPosition(vid, 20);      // Getränke 7h 38 x 80
        return (kid, vid);
    }

    [Fact]
    public void VorgangAnlegen()
    {
        var (kid, vid) = B2cHochzeit();
        Assert.True(kid > 0);
        Assert.StartsWith("V-", vid);
        Assert.Equal("Vertrag über eine Hochzeitsfeier", Agreement.GetVorgang(vid).S("Vertragstyp"));
        Assert.Equal("01067", Db.Get("tblKunden", kid)!.S("PLZ"));
    }

    [Fact]
    public void SummenUndRegeln()
    {
        var (_, vid) = B2cHochzeit();
        var t = Catalog.Totals(vid);
        Assert.Equal(600 + 52 * 80 + 38 * 80, t.N("Netto"), 6);
        Assert.Equal(114 + 291.2 + 577.6, t.N("USt"), 6);
        Assert.Equal(7800 + 982.8, t.N("Brutto"), 6);
        Assert.Throws<AppError>(() => Catalog.AddPosition(vid, 19));                      // Ausschlussregel: zweite Getränkepauschale
        Assert.DoesNotContain("Kombinationsregel", Catalog.AddPosition(vid, 23));
        Catalog.RemovePosition(Catalog.Positions(vid)[^1].I("ID"));
        Catalog.AddPosition(vid, 7);
        Assert.Equal(2500, Agreement.GetVorgang(vid).N("Mindestumsatz"), 6);
        Assert.Equal(3, Catalog.Positions(vid).Count);
    }

    [Fact]
    public void LiveVorschau()
    {
        var (_, vid) = B2cHochzeit();
        Catalog.AddPosition(vid, 7);
        string txt = Contract.VirtualText(vid);
        Assert.Contains("Erika Mustermann", txt);
        Assert.Contains("Testhotel Elbblick GmbH", txt);
        Assert.DoesNotContain("{{", txt);
        Assert.DoesNotContain(Contract.Fehlt, txt);
        Assert.DoesNotContain("Deckungsbeitrag", txt);
        Assert.DoesNotContain("Selbstkosten", txt);
        Assert.DoesNotContain("Wareneinsatz", txt);
        Assert.Contains("8.782,80 € inkl. USt", txt);
        Assert.DoesNotContain("Gerichtsstand ist", txt);
        Assert.DoesNotContain("vertreten durch  (", txt);
        Assert.Contains("Mustermann, Hauptstraße 1, 01067 Dresden (nachfolgend", txt);
        Assert.Contains("80 Personen", txt);
        Assert.DoesNotContain("80.0", txt);
        Assert.DoesNotContain("70.0", txt);
        // die neuen Klauseln erscheinen nur, wenn die Standardfragen beantwortet sind
        Assert.DoesNotContain("Zimmerkontingent", txt);
        Assert.DoesNotContain("Pauschale für nicht erschienene Teilnehmer", txt);
    }

    [Fact]
    public void EntwurfPruefungFreigabeAbschluss()
    {
        var (_, vid) = B2cHochzeit();
        Catalog.AddPosition(vid, 7);
        int cid = Contract.CreateDraft(vid);
        Assert.True(cid > 0);
        Assert.Equal(cid, Contract.CreateDraft(vid));
        Assert.Equal(64, Contract.GetContract(cid).S("TextHash").Length);
        Assert.Throws<AppError>(() => Contract.Approve(cid, ""));                         // ohne Prüfung
        string w = LegalCheck.Run(cid);
        Assert.True(LegalCheck.Rank(w) < 4, LegalCheck.Report(cid, "VALIDIERUNG"));
        Assert.Equal("GRAU", LegalCheck.ClauseLevel(cid, 1));
        Assert.Equal("Geprüft", Contract.GetContract(cid).S("Status"));
        int n = Adversarial.Run(cid);
        Assert.True(n >= 1);
        Assert.True(HasAttack(cid, "elektronische Unterschrift"));
        Assert.Throws<AppError>(() => Contract.MarkSigned(cid, "x.pdf", "abc"));          // ohne Freigabe
        Assert.Throws<AppError>(() => SignatureStore.Save(cid, "KUNDE", "Erika Mustermann", TestPng(), null));   // ohne Freigabe
        Contract.Approve(cid, "Testfreigabe durch Geschäftsführung dokumentiert");
        Assert.Equal("Freigegeben", Contract.GetContract(cid).S("Status"));
        Assert.Throws<AppError>(() => Contract.MarkSigned(cid, "x.pdf", "abc"));          // ohne Bestätigung/Unterschriften
        Contract.SetBestaetigt(cid, true);
        byte[] png = TestPng();
        SignatureStore.Save(cid, "KUNDE", "Erika Mustermann", png, new byte[] { 9, 8, 7 });
        SignatureStore.Save(cid, "KUNDE", "Erika Mustermann", png, new byte[] { 9, 8, 7 });   // Wiederholen ersetzt
        Assert.Single(Db.Find("tblSignaturen", new Row { ["VertragID"] = cid }));
        SignatureStore.Save(cid, "FIRMA", "Anna Test", TestPng(240, 80, 2), null);
        var sig = SignatureStore.Get(cid, "KUNDE");
        Assert.NotNull(sig);
        Assert.Equal("Erika Mustermann", sig!.S("Name"));
        Assert.Equal(png, SignatureStore.Png(sig));
        Assert.Equal(new byte[] { 9, 8, 7 }, SignatureStore.Ink(sig));
        Contract.MarkSigned(cid, "", "");
        Assert.True(Contract.IsLocked(cid));
        Assert.Equal("Unterzeichnet", Agreement.GetVorgang(vid).S("Status"));
        Assert.Throws<AppError>(() => LegalCheck.Run(cid));
        Assert.Throws<AppError>(() => Contract.SetBestaetigt(cid, true));
        Assert.Throws<AppError>(() => SignatureStore.Save(cid, "KUNDE", "Test", png, null));
        Assert.Contains("unverändert", Contract.VerifyIntegrity(cid));
        Assert.Single(Agreement.KpiList("ANZAHLUNG_OFFEN"));
        Assert.Equal(2634.84, Db.AllRows("tblZahlungen")[0].N("Betrag"), 6);
    }

    [Fact]
    public void GesperrteVersionIstInDerDatenbankUnveraenderlich()
    {
        var (_, vid) = B2cHochzeit();
        int cid = Abschliessen(vid);
        var row = ClauseRow(cid, "HAFTUNG")!;
        Assert.Throws<AppError>(() => Db.Update("tblVertragsklauseln", row["ID"], new Row { ["Text"] = "manipuliert" }));
        Assert.Throws<SqliteException>(() => Db.Execute("UPDATE tblVertragsklauseln SET Text = 'manipuliert' WHERE VertragID = ?", cid));
        Assert.Throws<AppError>(() => Db.Delete("tblVertragsklauseln", row["ID"]));
        Assert.Throws<AppError>(() => Db.Update("tblVertraege", cid, new Row { ["Gesperrt"] = 0 }));
        Assert.Throws<AppError>(() => Db.Delete("tblVertraege", cid));
        Assert.Throws<SqliteException>(() => Db.Insert("tblVertragsklauseln", new Row { ["VertragID"] = cid, ["Nr"] = 99, ["KlauselKey"] = "X", ["Titel"] = "X", ["Text"] = "X" }));
        Assert.Throws<SqliteException>(() => Db.Execute("DELETE FROM tblSignaturen WHERE VertragID = ?", cid));
        Assert.Throws<SqliteException>(() => Db.Execute("UPDATE tblSignaturen SET Name = 'Fremd' WHERE VertragID = ?", cid));
        Assert.Equal(row.S("Text"), ClauseRow(cid, "HAFTUNG")!.S("Text"));
        Assert.Contains("unverändert", Contract.VerifyIntegrity(cid));
    }

    [Fact]
    public void IntegritaetDerPdfDatei()
    {
        var (_, vid) = B2cHochzeit();
        string pdf = Path.Combine(TmpPath, "vertrag.pdf");
        File.WriteAllBytes(pdf, System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 Testinhalt"));
        int cid = Abschliessen(vid, pdf, Util.Sha256File(pdf));
        string s = Contract.VerifyIntegrity(cid);
        Assert.Contains("PDF-Datei: unverändert", s);
        Assert.DoesNotContain("ACHTUNG", s);
        File.WriteAllBytes(pdf, System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 veraendert"));
        Assert.Contains("ACHTUNG: Die PDF-Datei wurde nach Vertragsabschluss verändert", Contract.VerifyIntegrity(cid));
        File.Delete(pdf);
        Assert.Contains("PDF-Datei nicht gefunden", Contract.VerifyIntegrity(cid));
    }

    [Fact]
    public void NachtragStattUeberschreiben()
    {
        SetFirma();
        int kid = MakeKunde("B2B", 1);
        string vid = MakeVorgang(kid, "Firmenveranstaltung", 60, 90);
        Catalog.AddPosition(vid, 11);
        int cid = Contract.CreateDraft(vid);
        LegalCheck.Run(cid);
        Contract.Approve(cid, "Freigabe für Test dokumentiert");
        Contract.SetBestaetigt(cid, true);
        SignatureStore.Save(cid, "KUNDE", "Max Beispiel", TestPng(), null);
        SignatureStore.Save(cid, "FIRMA", "Anna Test", TestPng(), null);
        Contract.MarkSigned(cid, "", "");
        string alt = Contract.ContractText(cid);
        Assert.Throws<AppError>(() => Contract.CreateDraft(vid));                         // ohne Änderung kein Nachtrag
        var v = Agreement.GetVorgang(vid);
        v["Personen"] = 75; v["MindestPersonen"] = 65;
        Assert.Equal(2, Agreement.SaveVorgang(v).Count);
        Catalog.SyncPersonen(vid, 75);
        Assert.Contains("Leistungsverzeichnis", Contract.ChangeImpactText(vid));
        int cid2 = Contract.CreateDraft(vid);
        Assert.NotEqual(cid, cid2);
        var c2 = Contract.GetContract(cid2);
        Assert.Equal("Nachtrag", c2.S("Art"));
        Assert.Equal(2, c2.N("Version"));
        Assert.Equal(alt, Contract.ContractText(cid));
        string txt = Contract.ContractText(cid2);
        Assert.Contains("NACHTRAG", txt);
        Assert.Contains("Im Übrigen bleibt der Vertrag unverändert", txt);
        Assert.Contains("wird wie folgt neu gefasst", txt);
        Assert.Contains("GEÄNDERT", Contract.DiffAsText(Contract.DiffVersions(cid, cid2)));
        Assert.True(Contract.IsLocked(cid));
        Assert.False(Contract.IsLocked(cid2));
        Assert.Contains(Db.Find("tblJournal", new Row { ["VorgangID"] = vid }), j => j.S("Typ") == "Änderung" && j.N("Vertragsrelevant") == 1);
    }

    [Fact]
    public void KlauselNeueVersionStattUeberschreiben()
    {
        var alt = Db.Find("tblKlauseln", new Row { ["KlauselKey"] = "HAUSRECHT" })[0];
        var d = alt.Clone();
        d["Text"] = alt.S("Text") + "\n(9) Testabsatz.";
        int nid = Contract.NewClauseVersion(d);
        var rows = Db.Find("tblKlauseln", new Row { ["KlauselKey"] = "HAUSRECHT" }, "Version");
        Assert.Equal(2, rows.Count);
        Assert.Equal(0, rows[0].N("Aktiv"));
        Assert.Equal(alt.S("Text"), rows[0].S("Text"));
        Assert.Equal(nid, rows[1].I("ID"));
        Assert.Equal(2, rows[1].N("Version"));
        Assert.Equal(1, rows[1].N("Aktiv"));
        Security.SetSession("Testlauf", "MA");
        Assert.Throws<AppError>(() => Contract.NewClauseVersion(d));
    }

    [Fact]
    public void Bedingungsauswertung()
    {
        var ctx = new Row { ["KUNDENTYP"] = "B2B", ["KAUFMANN"] = 1, ["MINDESTUMSATZ"] = 2500.0, ["EXKLUSIV"] = 0 };
        Assert.True(Contract.EvalCond("", ctx));
        Assert.True(Contract.EvalCond("KUNDENTYP=B2B|OEFF;KAUFMANN=1", ctx));
        Assert.False(Contract.EvalCond("KUNDENTYP=B2C", ctx));
        Assert.True(Contract.EvalCond("MINDESTUMSATZ>0;EXKLUSIV=0", ctx));
        Assert.False(Contract.EvalCond("MINDESTUMSATZ<=0", ctx));
        Assert.True(Contract.EvalCond("KUNDENTYP<>B2C", ctx));
        Assert.Equal("a 1 b {{Y}}", Contract.FillText("a {{X}} b {{Y}}", new Row { ["P_X"] = "1" }));
    }
}
