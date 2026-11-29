using System.IO.Compression;
using AVTool.Core;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AVTool.Tests;

/// <summary>Basis aller Tests: frische Datenbank im Arbeitsspeicher, Sitzung als ADMIN, temporärer Basisordner.</summary>
public abstract class TestBase : IDisposable
{
    protected readonly string TmpPath;

    protected TestBase()
    {
        TmpPath = Path.Combine(Path.GetTempPath(), "avtool_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(TmpPath);
        Db.OpenDb(":memory:");
        Security.SetSession("Testlauf", "ADMIN");
        Db.SetCfg("PFAD_BASIS", TmpPath);
        Mail.Transport = Mail.DefaultTransport;
        Mail.OutlookSender = null;
        Mail.Secrets = new MemorySecretStore();
    }

    public void Dispose()
    {
        Db.CloseDb();
        Security.SetSession("", "");
        Mail.Transport = Mail.DefaultTransport;
        try
        {
            foreach (var f in Directory.GetFiles(TmpPath, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(TmpPath, true);
        }
        catch (Exception)
        {
        }
    }

    protected static DateTime Heute(int plus = 0) => DateTime.Today.AddDays(plus);

    protected static void SetFirma()
    {
        Db.SetCfg("FIRMA_NAME", "Testhotel Elbblick GmbH");
        Db.SetCfg("FIRMA_ANSCHRIFT", "Uferweg 5, 01067 Dresden");
        Db.SetCfg("FIRMA_VERTRETER", "Geschäftsführerin Anna Test");
        Db.SetCfg("FIRMA_EMAIL", "info@example.org");
        Db.SetCfg("GERICHTSSTAND_ORT", "Dresden");
    }

    protected static int MakeKunde(string typ = "B2C", int kaufmann = 0)
    {
        var d = new Row
        {
            ["Typ"] = typ, ["Kaufmann"] = kaufmann, ["Strasse"] = "Hauptstraße 1", ["PLZ"] = "01067", ["Ort"] = "Dresden", ["Email"] = "kunde@example.org",
        };
        if (typ == "B2C")
        {
            d["Anrede"] = "Frau"; d["Vorname"] = "Erika"; d["Nachname"] = "Mustermann";
        }
        else
        {
            d["Firma"] = "Beispiel Maschinenbau GmbH"; d["Vertreter"] = "Geschäftsführer Max Beispiel";
            d["Anrede"] = "Herr"; d["Vorname"] = "Max"; d["Nachname"] = "Beispiel";
        }
        return Agreement.NewKunde(d);
    }

    protected static string MakeVorgang(int kid, string art, int personen, int tageVoraus)
    {
        string vid = Agreement.NewVorgang(kid, art);
        var v = Agreement.GetVorgang(vid);
        v["Datum"] = Heute(tageVoraus); v["Beginn"] = "17:00"; v["Ende"] = "23:00"; v["Personen"] = personen;
        v["MindestPersonen"] = personen - 10; v["RaumID"] = 2; v["AnzahlungProzent"] = 30; v["AnzahlungFaellig"] = Heute(14);
        Agreement.SaveVorgang(v);
        return vid;
    }

    protected static void Aendere(string vid, params (string Feld, object? Wert)[] werte)
    {
        var v = Agreement.GetVorgang(vid);
        foreach (var (f, w) in werte) v[f] = w;
        Agreement.SaveVorgang(v);
    }

    protected static Row? ClauseRow(int cid, string key)
    {
        var rows = Db.Find("tblVertragsklauseln", new Row { ["VertragID"] = cid, ["KlauselKey"] = key });
        return rows.Count > 0 ? rows[^1] : null;
    }

    /// <summary>Stufe der (letzten) Feststellung einer Klausel, deren Begründung/Rechtsgrundlage den Teiltext enthält.</summary>
    protected static string FindingFor(int cid, int nr, string teil)
    {
        string st = "";
        foreach (var r in Db.Find("tblPruefung", new Row { ["VertragID"] = cid, ["Instanz"] = "VALIDIERUNG" }, "ID"))
            if (r.I("KlauselNr") == nr && (r.S("Begruendung") + r.S("Rechtsgrundlage")).ToLowerInvariant().Contains(teil.ToLowerInvariant()))
                st = r.S("Stufe");
        return st;
    }

    protected static bool HasAttack(int cid, string teil)
        => Db.Find("tblPruefung", new Row { ["VertragID"] = cid, ["Instanz"] = "GEGENPRUEFUNG" }).Any(r => r.S("Titel").ToLowerInvariant().Contains(teil.ToLowerInvariant()));

    // ---------------------------------------------------------------- Test-PNG (Unterschrift)
    private static uint Crc(byte[] daten)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in daten)
        {
            c ^= b;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return c ^ 0xFFFFFFFF;
    }

    private static void Chunk(Stream s, string typ, byte[] daten)
    {
        byte[] t = System.Text.Encoding.ASCII.GetBytes(typ);
        byte[] td = t.Concat(daten).ToArray();
        void U32(uint v) => s.Write(new[] { (byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v });
        U32((uint)daten.Length);
        s.Write(td);
        U32(Crc(td));
    }

    /// <summary>Erzeugt ein gültiges PNG (RGBA) mit einer schrägen blauen Linie - Ersatz für die von der Oberfläche gerenderte Unterschrift.</summary>
    protected static byte[] TestPng(int w = 240, int h = 80, int variante = 0)
    {
        var roh = new MemoryStream();
        for (int y = 0; y < h; y++)
        {
            roh.WriteByte(0);
            for (int x = 0; x < w; x++)
            {
                bool strich = Math.Abs(y - (h / 2 + (int)(Math.Sin((x + variante * 7) / 12.0) * h / 3))) <= 1;
                roh.Write(strich ? new byte[] { 20, 20, 90, 255 } : new byte[] { 255, 255, 255, 0 });
            }
        }
        var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Optimal, true)) zs.Write(roh.ToArray());
        var png = new MemoryStream();
        png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        Chunk(png, "IHDR", new byte[] { (byte)(w >> 24), (byte)(w >> 16), (byte)(w >> 8), (byte)w, (byte)(h >> 24), (byte)(h >> 16), (byte)(h >> 8), (byte)h, 8, 6, 0, 0, 0 });
        Chunk(png, "IDAT", z.ToArray());
        Chunk(png, "IEND", Array.Empty<byte>());
        return png.ToArray();
    }

    /// <summary>Entwurf erzeugen, prüfen, freigeben, bestätigen und beide Unterschriften erfassen (ohne Abschluss).</summary>
    protected static int BisUnterschrift(string vid, string kunde = "Erika Mustermann")
    {
        int cid = Contract.CreateDraft(vid);
        LegalCheck.Run(cid);
        Contract.Approve(cid, "Testfreigabe durch Geschäftsführung dokumentiert");
        Contract.SetBestaetigt(cid, true);
        SignatureStore.Save(cid, "KUNDE", kunde, TestPng(), new byte[] { 1, 2, 3 });
        SignatureStore.Save(cid, "FIRMA", "Anna Test", TestPng(240, 80, 3), null);
        return cid;
    }

    protected static int Abschliessen(string vid, string pdf = "", string pdfHash = "", string kunde = "Erika Mustermann")
    {
        int cid = BisUnterschrift(vid, kunde);
        Contract.MarkSigned(cid, pdf, pdfHash);
        return cid;
    }
}
