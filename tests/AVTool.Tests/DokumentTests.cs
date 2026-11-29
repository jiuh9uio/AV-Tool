using System.Text;
using AVTool.Core;
using Xunit;

namespace AVTool.Tests;

/// <summary>Dokumentmodell, PDF-Erzeugung (Entwurf und final mit Unterschriften), Unterschriftenspeicher, Vorgangsakte.</summary>
public class DokumentTests : TestBase
{
    private static string Hochzeit()
    {
        SetFirma();
        Db.SetCfg("FIRMA_TELEFON", "0351 000000");
        Db.SetCfg("FIRMA_REGISTER", "Amtsgericht Dresden HRB 00000");
        Db.SetCfg("FIRMA_BANK", "IBAN DE00 0000 0000 0000 0000 00");
        string vid = MakeVorgang(MakeKunde("B2C"), "Hochzeit", 80, 200);
        Catalog.AddPosition(vid, 1);
        Catalog.AddPosition(vid, 14);
        Catalog.AddPosition(vid, 20);
        return vid;
    }

    private static void PruefePdf(string pfad)
    {
        Assert.True(File.Exists(pfad));
        byte[] b = File.ReadAllBytes(pfad);
        Assert.True(b.Length > 5 * 1024, $"PDF zu klein: {b.Length} Bytes");
        Assert.Equal("%PDF", Encoding.ASCII.GetString(b, 0, 4));
    }

    private static int Seiten(string pfad)
    {
        using var doc = PdfSharp.Pdf.IO.PdfReader.Open(pfad, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        return doc.PageCount;
    }

    [Fact]
    public void ModellDerLiveVorschau()
    {
        string vid = Hochzeit();
        var m = DocumentPdf.Build(0, false, vid);
        Assert.True(m.IstVorschau);
        Assert.False(m.IstNachtrag);
        Assert.Equal("VERTRAG ÜBER EINE HOCHZEITSFEIER", m.Titel);
        Assert.Equal("Testhotel Elbblick GmbH", m.FirmaName);
        Assert.Equal("Uferweg 5, 01067 Dresden | Tel. 0351 000000 | info@example.org", m.Kontaktzeile);
        Assert.Equal("LIVE-VORSCHAU - nicht gespeichert", m.Entwurfsvermerk);
        Assert.Equal(new[] { "Vorgangsnummer " + vid }, m.Kopfzeilen);
        Assert.Equal(Contract.GenerateVirtual(vid).Count - 1, m.Abschnitte.Count);
        Assert.StartsWith("§ 1  ", m.Abschnitte[0].Ueberschrift);
        Assert.All(m.Abschnitte, a => Assert.NotEmpty(a.Absaetze));
        Assert.Equal("Dresden, den ____________", m.Signatur.OrtDatum);
        Assert.Null(m.Signatur.KundePng);
        Assert.Equal("", m.Protokolltext);
        Assert.Equal("Anlage 1 - Leistungsverzeichnis", m.AnlageTitel);
        Assert.Equal(1 + 3 + 3, m.Leistungsverzeichnis.Count);                 // Kopf, 3 Positionen, 3 Summenzeilen
        Assert.All(m.Leistungsverzeichnis, z => Assert.Equal(5, z.Length));
        Assert.Equal(new[] { "Leistung", "Menge", "Einheit", "Einzelpreis inkl. USt", "Gesamt inkl. USt" }, m.Leistungsverzeichnis[0]);
        Assert.Equal("8.782,80 €", m.Leistungsverzeichnis[^1][4]);
        Assert.True(m.IstSummenzeile(m.Leistungsverzeichnis.Count - 1));
        Assert.False(m.IstSummenzeile(1));
        Assert.Equal(3, m.Fusszeilen.Count);
        Assert.Throws<AppError>(() => DocumentPdf.Build(0, false, null));
        PruefePdf(DocumentPdf.ExportVorschau(vid));
    }

    [Fact]
    public void PdfEntwurf()
    {
        string vid = Hochzeit();
        int cid = Contract.CreateDraft(vid);
        var m = DocumentPdf.Build(cid, false);
        Assert.Equal("ENTWURF - nicht unterzeichnet - Version 1", m.Entwurfsvermerk);
        Assert.Equal($"Vorgang {vid} - Version 1 - ENTWURF", m.Seitenkopf);
        string pfad = DocumentPdf.ExportPdf(cid, false);
        PruefePdf(pfad);
        Assert.Contains("Vertragsentwürfe", pfad);
        Assert.Contains("_Vertrag_v1_Entwurf_", Path.GetFileName(pfad));
        Assert.True(Seiten(pfad) >= 3);                                        // Vertragstext und Anlage 1 auf neuer Seite
        Assert.Contains(Db.AllRows("tblAudit"), a => a.S("Aktion") == "PDF_EXPORT");
        Assert.Contains(pfad, Paths.ListFiles(vid));
    }

    [Fact]
    public void PdfMitLogo()
    {
        string vid = Hochzeit();
        string logo = Path.Combine(TmpPath, "logo.png");
        File.WriteAllBytes(logo, TestPng(120, 60));
        Db.SetCfg("FIRMA_LOGO", logo);
        int cid = Contract.CreateDraft(vid);
        Assert.Equal(logo, DocumentPdf.Build(cid, false).LogoPfad);
        string mit = DocumentPdf.ExportPdf(cid, false);
        PruefePdf(mit);
        // defekte oder fehlende Logo-Datei verhindert den Export nicht
        File.WriteAllText(logo, "kein Bild");
        string pfad2 = Path.Combine(TmpPath, "ohne.pdf");
        DocumentPdf.WritePdf(pfad2, DocumentPdf.Build(cid, false));
        PruefePdf(pfad2);
        Db.SetCfg("FIRMA_LOGO", Path.Combine(TmpPath, "fehlt.png"));
        Assert.Equal("", DocumentPdf.Build(cid, false).LogoPfad);
    }

    [Fact]
    public void PdfFinalMitUnterschriften()
    {
        string vid = Hochzeit();
        int cid0 = Contract.CreateDraft(vid);
        Assert.Throws<AppError>(() => DocumentPdf.FinalizeSigned(cid0));       // nicht freigegeben
        int cid = BisUnterschrift(vid);
        Assert.Equal(cid0, cid);
        var m = DocumentPdf.Build(cid, true);
        Assert.True(m.Final);
        Assert.Equal("", m.Entwurfsvermerk);
        Assert.Equal(TestPng(), m.Signatur.KundePng);
        Assert.NotNull(m.Signatur.FirmaPng);
        Assert.Equal("Auftraggeber: Erika Mustermann", m.Signatur.KundeZeile);
        Assert.Equal("Auftragnehmer: Anna Test", m.Signatur.FirmaZeile);
        Assert.Equal("Dresden, den " + Util.FmtDate(DateTime.Today), m.Signatur.OrtDatum);
        Assert.Contains("Signaturprotokoll: Vertragsversion 1 (Vertrag) zu Vorgang " + vid, m.Protokolltext);
        Assert.Contains("einfache elektronische Signaturen", m.Protokolltext);
        Assert.Contains(Contract.GetContract(cid).S("TextHash"), m.Protokolltext);
        // Entwurfsansicht derselben Version enthält keine Unterschriftsbilder
        Assert.Null(DocumentPdf.Build(cid, false).Signatur.KundePng);

        string entwurf = DocumentPdf.ExportPdf(cid, false);
        string pfad = DocumentPdf.FinalizeSigned(cid);
        PruefePdf(pfad);
        Assert.EndsWith("_Vertrag_v1_unterzeichnet.pdf", pfad);
        Assert.Contains("Unterzeichnete Verträge", pfad);
        Assert.True(new FileInfo(pfad).Length > new FileInfo(entwurf).Length);          // eingebettete Unterschriftsbilder
        var c = Contract.GetContract(cid);
        Assert.Equal(1, c.N("Gesperrt"));
        Assert.Equal("Unterzeichnet", c.S("Status"));
        Assert.Equal(pfad, c.S("PdfPfad"));
        Assert.Equal(Util.Sha256File(pfad), c.S("PdfHash"));
        Assert.Equal(64, c.S("PdfHash").Length);
        string sha = File.ReadAllText(pfad + ".sha256.txt");
        Assert.StartsWith(c.S("PdfHash") + "  " + Path.GetFileName(pfad), sha);
        Assert.Contains("Vorgang " + vid + " | Version 1", sha);
        Assert.True(File.GetAttributes(pfad).HasFlag(FileAttributes.ReadOnly));          // Schreibschutz
        string integritaet = Contract.VerifyIntegrity(cid);
        Assert.Contains("PDF-Datei: unverändert", integritaet);
        Assert.DoesNotContain("ACHTUNG", integritaet);
        Assert.Equal("Unterzeichnet", Agreement.GetVorgang(vid).S("Status"));
        Assert.Single(Agreement.KpiList("ANZAHLUNG_OFFEN"));
        // nicht wiederholbar, vorhandene Datei wird nicht überschrieben
        Assert.Throws<AppError>(() => DocumentPdf.FinalizeSigned(cid));
        Assert.Throws<AppError>(() => DocumentPdf.ExportPdf(cid, true));
        Assert.Equal(c.S("PdfHash"), Util.Sha256File(pfad));
    }

    [Fact]
    public void FinalisierenVerlangtBestaetigungUndBeideUnterschriften()
    {
        string vid = Hochzeit();
        int cid = Contract.CreateDraft(vid);
        LegalCheck.Run(cid);
        Contract.Approve(cid, "Testfreigabe durch Geschäftsführung dokumentiert");
        Assert.Contains("Bestätigung", Assert.Throws<AppError>(() => DocumentPdf.FinalizeSigned(cid)).Message);
        Contract.SetBestaetigt(cid, true);
        SignatureStore.Save(cid, "KUNDE", "Erika Mustermann", TestPng(), null);
        Assert.Contains("Unterschriften", Assert.Throws<AppError>(() => DocumentPdf.FinalizeSigned(cid)).Message);
        Assert.False(Contract.IsLocked(cid));
        Assert.Empty(Paths.ListFiles(vid, "unterzeichnet"));
    }

    [Fact]
    public void NachtragAlsModellUndPdf()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2B", 1), "Firmenveranstaltung", 60, 90);
        Catalog.AddPosition(vid, 11);
        int cid = BisUnterschrift(vid, "Max Beispiel");
        DocumentPdf.FinalizeSigned(cid);
        Aendere(vid, ("Personen", 75), ("MindestPersonen", 65));
        Catalog.SyncPersonen(vid, 75);
        int cid2 = Contract.CreateDraft(vid);
        var m = DocumentPdf.Build(cid2, false);
        Assert.True(m.IstNachtrag);
        Assert.StartsWith("NACHTRAG (VERSION 2) ZUM", m.Titel);
        Assert.Equal("Vorgangsnummer " + vid, m.Kopfzeilen[0]);
        Assert.Contains("wie folgt:", m.Kopfzeilen[^1]);
        Assert.Empty(m.Leistungsverzeichnis);
        Assert.Contains(m.Abschnitte, a => a.Ueberschrift.Contains("wird wie folgt neu gefasst"));
        Assert.Equal("", m.Abschnitte[^1].Ueberschrift);
        Assert.Contains("Im Übrigen bleibt der Vertrag unverändert", m.Abschnitte[^1].Absaetze[0]);
        // jede Zeile des Nachtragstextes ist im Modell enthalten
        var zeilen = Contract.ContractText(cid2).Split('\n').Where(z => z.Trim().Length > 0).ToList();
        var imModell = new List<string> { m.Titel };
        imModell.AddRange(m.Kopfzeilen);
        foreach (var a in m.Abschnitte)
        {
            if (a.Ueberschrift.Length > 0) imModell.Add(a.Ueberschrift);
            imModell.AddRange(a.Absaetze);
        }
        Assert.Equal(zeilen, imModell);
        PruefePdf(DocumentPdf.ExportPdf(cid2, false));
        LegalCheck.Run(cid2);
        Contract.Approve(cid2, "Freigabe des Nachtrags für Test dokumentiert");
        Contract.SetBestaetigt(cid2, true);
        SignatureStore.Save(cid2, "KUNDE", "Max Beispiel", TestPng(), null);
        SignatureStore.Save(cid2, "FIRMA", "Anna Test", TestPng(), null);
        string pfad = DocumentPdf.FinalizeSigned(cid2);
        PruefePdf(pfad);
        Assert.Contains("Vertragsnachträge", pfad);
        Assert.EndsWith("_Nachtrag_v2_unterzeichnet.pdf", pfad);
    }

    [Fact]
    public void UnterschriftenspeicherPrueftEingaben()
    {
        string vid = Hochzeit();
        int cid = Contract.CreateDraft(vid);
        LegalCheck.Run(cid);
        Assert.Throws<AppError>(() => SignatureStore.Save(cid, "KUNDE", "Erika Mustermann", TestPng(), null));      // nicht freigegeben
        Contract.Approve(cid, "Testfreigabe durch Geschäftsführung dokumentiert");
        Assert.Null(SignatureStore.Get(cid, "KUNDE"));
        Assert.Equal(0, SignatureStore.Id(cid, "KUNDE"));
        Assert.Empty(SignatureStore.Png(null));
        Assert.Contains("leer", Assert.Throws<AppError>(() => SignatureStore.Save(cid, "KUNDE", "Erika Mustermann", Array.Empty<byte>(), null)).Message);
        Assert.Contains("Namen", Assert.Throws<AppError>(() => SignatureStore.Save(cid, "KUNDE", "  ", TestPng(), null)).Message);
        Assert.Throws<AppError>(() => SignatureStore.Save(cid, "GAST", "Erika Mustermann", TestPng(), null));
        Assert.Throws<AppError>(() => SignatureStore.Save(cid, "KUNDE", "Erika Mustermann", new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }, null));   // kein PNG
        Assert.Equal("", Contract.GetContract(cid).S("SigKundeAm"));
        byte[] png = TestPng(300, 100, 1);
        int id1 = SignatureStore.Save(cid, "kunde", "Erika Mustermann", png, new byte[] { 5, 6 });
        Assert.Equal(id1, SignatureStore.Id(cid, "KUNDE"));
        var c = Contract.GetContract(cid);
        Assert.Equal("Erika Mustermann", c.S("SigKundeName"));
        Assert.NotEqual("", c.S("SigKundeAm"));
        Assert.Equal("", c.S("SigFirmaAm"));
        var sig = SignatureStore.Get(cid, "KUNDE")!;
        Assert.Equal(c.S("SigKundeAm"), sig.S("Zeit"));
        Assert.Equal("KUNDE", sig.S("Rolle"));
        Assert.Equal("Testlauf", sig.S("Benutzer"));
        Assert.Equal(png, SignatureStore.Png(sig));
        Assert.Equal(new byte[] { 5, 6 }, SignatureStore.Ink(sig));
        // Wiederholen ersetzt Bild und Namen
        byte[] png2 = TestPng(300, 100, 5);
        SignatureStore.Save(cid, "KUNDE", "E. Mustermann", png2, null);
        Assert.Single(Db.Find("tblSignaturen", new Row { ["VertragID"] = cid }));
        sig = SignatureStore.Get(cid, "KUNDE")!;
        Assert.Equal("E. Mustermann", sig.S("Name"));
        Assert.Equal(png2, SignatureStore.Png(sig));
        Assert.Empty(SignatureStore.Ink(sig));
        Assert.Null(SignatureStore.Get(cid, "FIRMA"));
        Assert.Contains(Db.AllRows("tblAudit"), a => a.S("Aktion") == "UNTERSCHRIFT_ERFASST");
        Assert.DoesNotContain("tblSigStriche", Schema.Tables.Keys);
    }

    [Fact]
    public void VorgangsakteExportieren()
    {
        string vid = Hochzeit();
        Agreement.AddJournal(vid, "Telefonat", "Menüabsprache", "Kunde wünscht vegetarische Alternative", 1);
        string pfad = DocumentPdf.ExportAkte(vid);
        Assert.Contains("Absprachen", pfad);
        string txt = File.ReadAllText(pfad);
        Assert.StartsWith("Vorgangsakte " + vid, txt);
        Assert.Contains("Telefonat | Testlauf | VERTRAGSRELEVANT", txt);
        Assert.Contains("Kunde wünscht vegetarische Alternative", txt);
    }
}
