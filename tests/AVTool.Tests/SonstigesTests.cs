using System.Globalization;
using AVTool.Core;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AVTool.Tests;

/// <summary>Katalog, Versandwarteschlange, Stornierung, Dashboard, Löschkonzept, Ordnerstruktur, Datensicherung.</summary>
public class SonstigesTests : TestBase
{
    [Fact]
    public void KatalogErweiterbarUndMindestmarge()
    {
        string w = Catalog.SaveItem(new Row
        {
            ["Kategorie"] = "Speisen", ["Bezeichnung"] = "Testleistung Flying Buffet", ["NettoVK"] = 20, ["Selbstkosten"] = 15,
            ["UStSatz"] = 7, ["Einheit"] = "Person", ["Mindestmarge"] = 50,
        });
        Assert.Contains("Mindestmarge", w);
        Assert.Equal(21.4, Db.Find("tblKatalog", new Row { ["Bezeichnung"] = "Testleistung Flying Buffet" })[0].N("BruttoVK"), 6);
        Assert.Single(Catalog.CatalogRows("", "flying"));
        Assert.True(Catalog.CatalogRows("", "", true).Count >= 5);
        Assert.Throws<AppError>(() => Catalog.SaveItem(new Row { ["Kategorie"] = "Gibt es nicht", ["Bezeichnung"] = "X" }));
    }

    [Fact]
    public void MailVorlageUndWarteschlange()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2C"), "Geburtstagsfeier", 40, 20);
        Catalog.AddPosition(vid, 15);
        string txt = Mail.RenderTemplate("VERTRAG_ENTWURF", vid, 0, false);
        Assert.Contains("Sehr geehrte Frau Mustermann", txt);
        Assert.DoesNotContain("{{", txt);
        int mid = Mail.Enqueue(vid, 0, "kunde@example.org", "", "Betreff", "Text", "");
        Assert.Equal("WARTEND", Db.Get("tblVersand", mid)!.S("Status"));
        Assert.Throws<AppError>(() => Mail.Enqueue(vid, 0, "keine-adresse", "", "B", "T", ""));
        // ohne Netz / ohne Konfiguration: Fehler, bleibt in der Warteschlange
        Mail.Transport = _ => "Keine Internetverbindung";
        Assert.False(Mail.SendOne(mid));
        var r = Db.Get("tblVersand", mid)!;
        Assert.Equal("FEHLER", r.S("Status"));
        Assert.Contains("Internetverbindung", r.S("Fehler"));
        Assert.Equal(1, r.N("Versuche"));
        Assert.Equal(1, Mail.QueueCount());
        // erneuter Versand erfolgreich
        Mail.Transport = _ => "";
        Assert.StartsWith("1 gesendet, 0 fehlgeschlagen", Mail.SendQueued());
        r = Db.Get("tblVersand", mid)!;
        Assert.Equal("GESENDET", r.S("Status"));
        Assert.NotEqual("", r.S("GesendetAm"));
        Assert.Equal(2, r.N("Versuche"));
        Assert.Equal(0, Mail.QueueCount());
        Assert.Contains(Db.Find("tblJournal", new Row { ["VorgangID"] = vid }), j => j.S("Typ") == "E-Mail");
        Assert.True(File.Exists(Path.Combine(Paths.BereichsOrdner("Versandprotokolle"), $"Versand_{DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture)}.log")));
    }

    [Fact]
    public void MailOhneKonfigurationScheitertVerstaendlich()
    {
        string vid = MakeVorgang(MakeKunde("B2C"), "Geburtstagsfeier", 40, 20);
        Db.SetCfg("MAIL_WEG", "SMTP");
        int mid = Mail.Enqueue(vid, 0, "kunde@example.org", "", "Betreff", "Text", "");
        Assert.False(Mail.SendOne(mid));
        Assert.Contains("SMTP-Server ist nicht konfiguriert", Db.Get("tblVersand", mid)!.S("Fehler"));
        int mid2 = Mail.Enqueue(vid, 0, "kunde@example.org", "", "Betreff", "Text", "/gibt/es/nicht.pdf");
        Assert.False(Mail.SendOne(mid2));
        Assert.Contains("Anhang nicht gefunden", Db.Get("tblVersand", mid2)!.S("Fehler"));
    }

    [Fact]
    public void MailWegeUndSchluesselspeicher()
    {
        string vid = MakeVorgang(MakeKunde("B2C"), "Geburtstagsfeier", 40, 20);
        // Outlook: ohne Anbindung verständlicher Fehler, mit bereitgestellter Anbindung Erfolg
        int mid = Mail.Enqueue(vid, 0, "kunde@example.org", "", "Betreff", "Text", "");
        Assert.False(Mail.SendOne(mid));
        Assert.Contains("Outlook-Anbindung auf diesem System nicht verfügbar", Db.Get("tblVersand", mid)!.S("Fehler"));
        Row? gesehen = null;
        Mail.OutlookSender = row => { gesehen = row; return ""; };
        Assert.True(Mail.SendOne(mid));
        Assert.Equal("kunde@example.org", gesehen!.S("An"));
        // SMTP: Passwort liegt nur im Schlüsselspeicher
        Db.SetCfg("MAIL_WEG", "SMTP");
        Db.SetCfg("SMTP_HOST", "smtp.invalid");
        Db.SetCfg("SMTP_BENUTZER", "post@example.org");
        Assert.False(Mail.HasSmtpPassword());
        int mid2 = Mail.Enqueue(vid, 0, "kunde@example.org", "", "Betreff", "Text", "");
        Assert.False(Mail.SendOne(mid2));
        Assert.Contains("Kein SMTP-Passwort", Db.Get("tblVersand", mid2)!.S("Fehler"));
        Mail.SetSmtpPassword("geheim");
        Assert.True(Mail.HasSmtpPassword());
        Assert.Equal("geheim", Mail.Secrets.Get(Mail.CredService, "post@example.org"));
        Assert.DoesNotContain(Db.AllRows("tblConfig"), c => c.S("Wert").Contains("geheim"));
    }

    [Fact]
    public void VersandSetztVertragsstatus()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2C"), "Geburtstagsfeier", 40, 60);
        Catalog.AddPosition(vid, 15);
        int cid = Contract.CreateDraft(vid);
        LegalCheck.Run(cid);
        Contract.Approve(cid, "Freigabe für Test dokumentiert");
        Mail.Transport = _ => "";
        Assert.True(Mail.SendOne(Mail.Enqueue(vid, cid, "kunde@example.org", "", "B", "T", "")));
        Assert.Equal("Versendet", Contract.GetContract(cid).S("Status"));
        Assert.Equal("Versendet", Agreement.GetVorgang(vid).S("Status"));
    }

    [Fact]
    public void StornierungOhneUndMitVertrag()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2C"), "Geburtstagsfeier", 40, 20);
        Catalog.AddPosition(vid, 15);
        string w = Agreement.Stornieren(vid, "Krankheit", DateTime.Today);
        Assert.Contains("kein unterzeichneter Vertrag", w);
        Assert.Equal("Storniert", Agreement.GetVorgang(vid).S("Status"));
        string vid2 = MakeVorgang(MakeKunde("B2C"), "Geburtstagsfeier", 40, 45);
        Catalog.AddPosition(vid2, 15);
        Catalog.AddPosition(vid2, 1);
        int cid = Contract.CreateDraft(vid2);
        LegalCheck.Run(cid);
        Contract.Approve(cid, "Freigabe für Test dokumentiert");
        Contract.SetBestaetigt(cid, true);
        SignatureStore.Save(cid, "KUNDE", "Erika Mustermann", TestPng(), null);
        SignatureStore.Save(cid, "FIRMA", "Anna Test", TestPng(), null);
        Contract.MarkSigned(cid, "", "");
        w = Agreement.Stornieren(vid2, "", DateTime.Today);
        Assert.Contains("50 %", w);
        Assert.Contains("45 Tage", w);
    }

    [Fact]
    public void DashboardKennzahlen()
    {
        SetFirma();
        string vid = MakeVorgang(MakeKunde("B2C"), "Geburtstagsfeier", 40, 20);
        Catalog.AddPosition(vid, 15);
        Assert.Equal(new[] { vid }, Agreement.KpiList("OFFENE_ABSPRACHEN").Select(x => x.Vid).ToArray());
        Assert.Single(Agreement.KpiList("UNRENTABEL"));
        Assert.True(Agreement.KpiList("RECHT_WARNUNG").Count >= 1);
        Assert.Single(Agreement.KpiList("RISIKO"));
        Assert.Equal(vid, Agreement.KpiList("UMSATZ")[0].Vid);
        Assert.Equal(34 * 40, Agreement.ErwarteterUmsatz(), 6);
        foreach (var code in new[] { "UNBESTAETIGT", "UNTERSCHRIFT_OFFEN", "ANSTEHEND", "ANZAHLUNG_OFFEN", "ANGEBOT_LAEUFT_AB" })
            Assert.Empty(Agreement.KpiList(code));
    }

    [Fact]
    public void Loeschkonzept()
    {
        int kid = MakeKunde("B2C");
        string vid = MakeVorgang(kid, "Geburtstagsfeier", 40, 20);
        Assert.Equal(0, Agreement.AnonymisiereAbgelaufene(false));
        Db.Update("tblKunden", kid, new Row { ["LetzteAktivitaet"] = new DateTime(2010, 1, 1) });
        Db.Update("tblVorgaenge", vid, new Row { ["Datum"] = new DateTime(2010, 1, 1) });
        Assert.Equal(1, Agreement.AnonymisiereAbgelaufene(true));
        var k = Db.Get("tblKunden", kid)!;
        Assert.Equal("", k.S("Email"));
        Assert.Equal("[anonymisiert]", k.S("Nachname"));
        Assert.Equal(1, k.N("Anonymisiert"));
        Assert.Equal(0, Agreement.AnonymisiereAbgelaufene(true));
        Assert.Equal(0, Audit.VerifyChain());
    }

    [Fact]
    public void Ordnerstruktur()
    {
        Paths.EnsureFolders();
        string basis = Path.Combine(TmpPath, "Vertragsmanagement");
        Assert.Equal(basis, Paths.BasePath());
        foreach (var b in Paths.Bereiche) Assert.True(Directory.Exists(Path.Combine(basis, b)));
        Assert.Equal(11, Paths.Bereiche.Length);
        string p = Paths.VorgangsOrdner("V-2026-0001", "Vertragsentwürfe");
        Assert.EndsWith(Path.Combine("Vertragsentwürfe", "V-2026-0001"), p);
        Assert.True(Directory.Exists(p));
        File.WriteAllText(Path.Combine(p, "Entwurf_v1.pdf"), "");
        File.WriteAllText(Path.Combine(Paths.VorgangsOrdner("V-2026-0001", "Absprachen"), "Akte.txt"), "");
        Assert.Equal(2, Paths.ListFiles("V-2026-0001").Count);
        Assert.Single(Paths.ListFiles("V-2026-0001", "entwurf"));
    }

    [Fact]
    public void ZahlungUndJournal()
    {
        string vid = MakeVorgang(MakeKunde("B2C"), "Geburtstagsfeier", 40, 20);
        int zid = Agreement.AddZahlung(vid, "Anzahlung", 500, DateTime.Today);
        Agreement.ZahlungErhalten(zid, DateTime.Today);
        Assert.Equal("ERHALTEN", Db.Get("tblZahlungen", zid)!.S("Status"));
        Assert.Contains(Db.Find("tblJournal", new Row { ["VorgangID"] = vid }), j => j.S("Typ") == "Zahlung");
    }

    [Fact]
    public void DatensicherungErzeugtLesbareKopie()
    {
        string ext = Path.Combine(TmpPath, "extern");
        Directory.CreateDirectory(ext);
        Db.SetCfg("PFAD_BACKUP_EXTERN", ext);
        string text = Backup.BackupNow(true);
        string pfad = text.Split('\n')[0];
        Assert.True(File.Exists(pfad));
        Assert.Single(Directory.GetFiles(ext));
        using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = pfad, Pooling = false, Mode = SqliteOpenMode.ReadOnly }.ToString()))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM tblKlauseln";
            Assert.Equal(52L, cmd.ExecuteScalar());     // 48 der Vorlage + 4 neue Klauseln
        }
        Assert.NotEqual("", Db.Cfg("SYS_LETZTES_BACKUP"));
        Assert.True(File.Exists(Backup.BackupTo(ext)));
        Assert.Throws<AppError>(() => Backup.BackupTo(Path.Combine(TmpPath, "gibt-es-nicht")));
    }

    [Fact]
    public void AutomatischeSicherungNurEinmalAmTag()
    {
        Backup.AutoBackupIfDue();
        string ordner = Paths.BereichsOrdner("Datensicherungen");
        Assert.Single(Directory.GetFiles(ordner));
        Backup.AutoBackupIfDue();
        Assert.Single(Directory.GetFiles(ordner));
    }
}
