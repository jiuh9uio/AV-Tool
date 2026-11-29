using System.Text;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Schriften plattformunabhängig aus den eingebetteten DejaVu-Sans-Dateien (kein Zugriff auf Systemschriften).</summary>
public sealed class EmbeddedFontResolver : IFontResolver
{
    public const string Familie = "DejaVu Sans";
    private static readonly Dictionary<string, byte[]> Cache = new();
    private static readonly object Sperre = new();

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic)
    {
        // Jede angeforderte Familie wird auf DejaVu Sans abgebildet.
        string face = bold ? (italic ? "DejaVuSans-BoldOblique" : "DejaVuSans-Bold") : (italic ? "DejaVuSans-Oblique" : "DejaVuSans");
        return new FontResolverInfo(face);
    }

    public byte[]? GetFont(string faceName)
    {
        lock (Sperre)
        {
            if (!Cache.TryGetValue(faceName, out var b))
            {
                b = Db.ResourceBytes("Fonts." + faceName + ".ttf");
                Cache[faceName] = b;
            }
            return b;
        }
    }

    /// <summary>Registriert den Resolver einmalig (sofern die Anwendung keinen eigenen gesetzt hat).</summary>
    public static void Register()
    {
        lock (Sperre)
        {
            if (GlobalFontSettings.FontResolver == null) GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
        }
    }
}

/// <summary>Document Engine: Vertragsdokument als darstellungsneutrales Modell (Vorschau) und als PDF (MigraDoc), Unterschriften einbetten,
/// SHA-256-Prüfwert der finalen Datei, Export der Vorgangsakte.
///
/// Vorschau und PDF werden aus demselben <see cref="DocumentModel"/> erzeugt. Interne Kalkulationsdaten sind nicht Bestandteil.</summary>
public static class DocumentPdf
{
    private static readonly Color Grau = new Color(70, 70, 70);
    private static readonly Color Linie = new Color(136, 136, 136);

    /// <summary>Modell des Vertragsdokuments. cid = gespeicherte Version; cid = 0 und vorschauVid gesetzt = Live-Vorschau (nicht gespeichert).
    /// final = true bettet die gespeicherten Unterschriften und das Signaturprotokoll ein.</summary>
    public static DocumentModel Build(int cid, bool final = false, string? vorschauVid = null)
    {
        var m = new DocumentModel { Final = final };
        Row c;
        string vid;
        List<Row> klauseln;
        if (cid > 0)
        {
            c = Contract.GetContract(cid);
            vid = c.S("VorgangID");
            klauseln = Contract.StoredClauses(cid);
            m.Version = c.I("Version");
            m.Art = c.S("Art");
        }
        else
        {
            if (string.IsNullOrEmpty(vorschauVid)) throw new AppError("Für die Vorschau ist ein Vorgang anzugeben.");
            c = new Row();
            vid = vorschauVid;
            klauseln = Contract.GenerateVirtual(vid);
            m.Version = 0;
            m.Art = "Vertrag";
            m.IstVorschau = true;
        }
        m.VertragID = cid > 0 ? cid : 0;
        m.VorgangID = vid;
        m.IstNachtrag = m.Art == "Nachtrag";
        var v = Agreement.GetVorgang(vid);
        string typ = Nz(v.S("Vertragstyp"), "Veranstaltungsvertrag");

        // Briefkopf
        m.FirmaName = Nz(Db.Cfg("FIRMA_NAME"), "[Firmenname]");
        string tel = Db.Cfg("FIRMA_TELEFON");
        m.Kontaktzeile = string.Join(" | ", new[] { Db.Cfg("FIRMA_ANSCHRIFT"), tel.Length > 0 ? "Tel. " + tel : "", Db.Cfg("FIRMA_EMAIL") }.Where(x => x.Length > 0));
        string logo = Db.Cfg("FIRMA_LOGO");
        m.LogoPfad = logo.Length > 0 && File.Exists(logo) ? logo : "";
        if (!final)
            m.Entwurfsvermerk = cid > 0 ? $"ENTWURF - nicht unterzeichnet - Version {m.Version}" : "LIVE-VORSCHAU - nicht gespeichert";
        m.Seitenkopf = cid > 0 ? $"Vorgang {vid} - Version {m.Version}{(final ? "" : " - ENTWURF")}" : $"Vorgang {vid} - LIVE-VORSCHAU";

        // Fußzeilen
        string z1 = string.Join(" | ", new[] { Db.Cfg("FIRMA_NAME"), Db.Cfg("FIRMA_ANSCHRIFT") }.Where(x => x.Length > 0));
        string z2 = string.Join(" | ", new[] { Db.Cfg("FIRMA_REGISTER"), Db.Cfg("FIRMA_UST_ID") }.Where(x => x.Length > 0));
        m.Fusszeilen = new[] { z1, z2, Db.Cfg("FIRMA_BANK") }.Where(x => x.Length > 0).ToList();

        // Inhalt
        if (m.IstNachtrag)
        {
            var zeilen = Contract.ContractText(cid).Split('\n');
            m.Titel = zeilen[0];
            DocumentSection? akt = null;
            foreach (var z in zeilen.Skip(1))
            {
                if (z.Trim().Length == 0) continue;
                bool nummer = z.Length > 0 && char.IsDigit(z[0]);
                bool regel = nummer && z.Substring(0, Math.Min(20, z.Length)).Contains(". Die Regelung");
                if (regel)
                {
                    akt = new DocumentSection { Ueberschrift = z };
                    m.Abschnitte.Add(akt);
                }
                else if (nummer && z.Contains(". Im Übrigen bleibt der Vertrag"))
                {
                    akt = new DocumentSection();
                    akt.Absaetze.Add(z);
                    m.Abschnitte.Add(akt);
                }
                else if (akt == null) m.Kopfzeilen.Add(z);
                else akt.Absaetze.Add(z);
            }
        }
        else
        {
            m.Titel = typ.ToUpperInvariant();
            m.Kopfzeilen.Add("Vorgangsnummer " + vid + (cid > 0 ? $" - Version {m.Version}" : ""));
            foreach (var k in klauseln)
            {
                if (k.S("KlauselKey") == "ANLAGE_1") continue;
                var a = new DocumentSection { Ueberschrift = $"§ {k.I("Nr")}  {k.S("Titel")}" };
                a.Absaetze.AddRange(k.S("Text").Split('\n').Where(z => z.Trim().Length > 0));
                m.Abschnitte.Add(a);
            }
            foreach (var k in klauseln)
            {
                if (k.S("KlauselKey") != "ANLAGE_1") continue;
                m.AnlageTitel = "Anlage 1 - Leistungsverzeichnis";
                m.AnlageUntertitel = $"zum {typ}, Vorgangsnummer {vid}" + (cid > 0 ? $", Version {m.Version}" : "");
                foreach (var z in k.S("Text").Split('\n'))
                {
                    var t = z.Split('\t').ToList();
                    while (t.Count < 5) t.Add("");
                    m.Leistungsverzeichnis.Add(t.Take(5).ToArray());
                }
            }
        }

        // Unterschriftsblock
        string anschrift = Db.Cfg("FIRMA_ANSCHRIFT");
        string ort = Nz(anschrift.Length > 0 ? anschrift.Split(' ')[^1] : "", "Ort");
        var sig = m.Signatur;
        sig.OrtDatum = $"{ort}, den {(final ? FmtDate(DateTime.Today) : "____________")}";
        sig.KundeName = c.S("SigKundeName");
        sig.FirmaName = c.S("SigFirmaName");
        sig.KundeZeit = c.S("SigKundeAm");
        sig.FirmaZeit = c.S("SigFirmaAm");
        if (final && cid > 0)
        {
            var pk = SignatureStore.Png(SignatureStore.Get(cid, "KUNDE"));
            var pf = SignatureStore.Png(SignatureStore.Get(cid, "FIRMA"));
            sig.KundePng = pk.Length > 0 ? pk : null;
            sig.FirmaPng = pf.Length > 0 ? pf : null;
            m.Protokolltext = $"Signaturprotokoll: Vertragsversion {m.Version} ({m.Art}) zu Vorgang {vid}. "
                              + "Der Auftraggeber hat den Vertragsinhalt vor Unterzeichnung ausdrücklich bestätigt. "
                              + $"Unterzeichnet auf einem elektronischen Eingabegerät: Auftraggeber {c.S("SigKundeName")} am {c.S("SigKundeAm")}; "
                              + $"Auftragnehmer {c.S("SigFirmaName")} am {c.S("SigFirmaAm")}. "
                              + "Es handelt sich um einfache elektronische Signaturen; sie sind keine qualifizierten elektronischen Signaturen und ersetzen "
                              + $"nicht die gesetzliche Schriftform. Prüfwert des Vertragstextes (SHA-256): {c.S("TextHash")}";
        }
        return m;
    }

    private static string Bild(byte[] png) => "base64:" + Convert.ToBase64String(png);

    /// <summary>Schreibt das Modell als A4-PDF mit Briefkopf, Firmenfußzeile und Seitenzahlen.</summary>
    public static void WritePdf(string pfad, DocumentModel m)
    {
        EmbeddedFontResolver.Register();
        var doc = new Document();
        doc.Info.Title = m.Seitenkopf;
        doc.Info.Author = m.FirmaName;
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.Familie;
        normal.Font.Size = 10;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(4);

        var sec = doc.AddSection();
        sec.PageSetup = doc.DefaultPageSetup.Clone();
        sec.PageSetup.PageFormat = PageFormat.A4;
        sec.PageSetup.Orientation = Orientation.Portrait;
        sec.PageSetup.LeftMargin = Unit.FromMillimeter(22);
        sec.PageSetup.RightMargin = Unit.FromMillimeter(16);
        sec.PageSetup.TopMargin = Unit.FromMillimeter(24);
        sec.PageSetup.BottomMargin = Unit.FromMillimeter(22 + 4 * m.Fusszeilen.Count);
        sec.PageSetup.HeaderDistance = Unit.FromMillimeter(10);
        sec.PageSetup.FooterDistance = Unit.FromMillimeter(8);
        double breite = 210 - 22 - 16;

        // Kopfvermerk und Fußzeile je Seite
        var kp = sec.Headers.Primary.AddParagraph(m.Seitenkopf);
        kp.Format.Alignment = ParagraphAlignment.Right;
        kp.Format.Font.Size = 7;
        kp.Format.Font.Color = Grau;
        var fuss = sec.Footers.Primary;
        bool erste = true;
        foreach (var z in m.Fusszeilen)
        {
            var fp = fuss.AddParagraph(z);
            fp.Format.Alignment = ParagraphAlignment.Center;
            fp.Format.Font.Size = 7;
            fp.Format.Font.Color = Grau;
            fp.Format.SpaceAfter = 0;
            if (erste)
            {
                fp.Format.Borders.Top.Width = 0.5;
                fp.Format.Borders.Top.Color = Linie;
                fp.Format.Borders.DistanceFromTop = 3;
            }
            erste = false;
        }
        var sp = fuss.AddParagraph();
        sp.Format.Alignment = ParagraphAlignment.Right;
        sp.Format.Font.Size = 7;
        sp.Format.Font.Color = Grau;
        sp.Format.SpaceAfter = 0;
        if (erste)
        {
            sp.Format.Borders.Top.Width = 0.5;
            sp.Format.Borders.Top.Color = Linie;
            sp.Format.Borders.DistanceFromTop = 3;
        }
        sp.AddText("Seite ");
        sp.AddPageField();
        sp.AddText(" von ");
        sp.AddNumPagesField();

        // Briefkopf
        var kopf = sec.AddTable();
        kopf.Borders.Width = 0;
        kopf.AddColumn(Unit.FromMillimeter(breite - 45));
        kopf.AddColumn(Unit.FromMillimeter(45));
        var kr = kopf.AddRow();
        var fn = kr.Cells[0].AddParagraph(m.FirmaName);
        fn.Format.Font.Size = 16;
        fn.Format.Font.Bold = true;
        fn.Format.SpaceAfter = 2;
        var kz = kr.Cells[0].AddParagraph(m.Kontaktzeile);
        kz.Format.Font.Size = 8;
        kz.Format.Font.Color = new Color(51, 51, 51);
        if (m.LogoPfad.Length > 0 && LogoLesbar(m.LogoPfad))
        {
            kr.Cells[1].Format.Alignment = ParagraphAlignment.Right;
            var img = kr.Cells[1].AddParagraph().AddImage(m.LogoPfad);
            img.LockAspectRatio = true;
            img.Height = Unit.FromMillimeter(17);
        }
        var strich = sec.AddParagraph();
        strich.Format.Borders.Bottom.Width = 0.75;
        strich.Format.Borders.Bottom.Color = new Color(34, 34, 34);
        strich.Format.SpaceAfter = 4;
        strich.Format.Font.Size = 2;

        if (m.Entwurfsvermerk.Length > 0)
        {
            var e = sec.AddParagraph(m.Entwurfsvermerk);
            e.Format.Alignment = ParagraphAlignment.Right;
            e.Format.Font.Bold = true;
            e.Format.Font.Size = 9;
            e.Format.Font.Color = new Color(160, 32, 32);
        }

        var t1 = sec.AddParagraph(m.Titel);
        t1.Format.Alignment = ParagraphAlignment.Center;
        t1.Format.Font.Size = 15;
        t1.Format.Font.Bold = true;
        t1.Format.SpaceBefore = 10;
        t1.Format.SpaceAfter = 2;
        for (int i = 0; i < m.Kopfzeilen.Count; i++)
        {
            var p = sec.AddParagraph(m.Kopfzeilen[i]);
            if (m.IstNachtrag && i > 0)
            {
                p.Format.SpaceBefore = 6;
            }
            else
            {
                p.Format.Alignment = ParagraphAlignment.Center;
                p.Format.Font.Size = 8;
                p.Format.Font.Color = new Color(51, 51, 51);
            }
        }

        foreach (var a in m.Abschnitte)
        {
            if (a.Ueberschrift.Length > 0)
            {
                var h = sec.AddParagraph(a.Ueberschrift);
                h.Format.Font.Bold = true;
                h.Format.Font.Size = m.IstNachtrag ? 10 : 11;
                h.Format.SpaceBefore = 9;
                h.Format.SpaceAfter = 3;
                h.Format.KeepWithNext = true;
            }
            foreach (var z in a.Absaetze)
            {
                var p = sec.AddParagraph(z);
                p.Format.Alignment = ParagraphAlignment.Left;
                if (a.Ueberschrift.Length == 0) p.Format.SpaceBefore = 9;
            }
        }

        // Unterschriftsblock
        var od = sec.AddParagraph(m.Signatur.OrtDatum);
        od.Format.SpaceBefore = 18;
        od.Format.KeepWithNext = true;
        var st = sec.AddTable();
        st.Borders.Width = 0;
        st.KeepTogether = true;
        double sb = breite * 0.46;
        st.AddColumn(Unit.FromMillimeter(sb));
        st.AddColumn(Unit.FromMillimeter(breite - 2 * sb));
        st.AddColumn(Unit.FromMillimeter(sb));
        var r1 = st.AddRow();
        r1.Height = Unit.FromMillimeter(24);
        r1.HeightRule = RowHeightRule.AtLeast;
        r1.VerticalAlignment = VerticalAlignment.Bottom;
        r1.Cells[0].Borders.Bottom.Width = 0.75;
        r1.Cells[2].Borders.Bottom.Width = 0.75;
        void Unterschrift(Cell zelle, byte[]? png)
        {
            if (png == null || png.Length == 0) return;
            var img = zelle.AddParagraph().AddImage(Bild(png));
            img.LockAspectRatio = true;
            img.Height = Unit.FromMillimeter(20);
        }
        Unterschrift(r1.Cells[0], m.Signatur.KundePng);
        Unterschrift(r1.Cells[2], m.Signatur.FirmaPng);
        var r2 = st.AddRow();
        foreach (var (i, text) in new[] { (0, m.Signatur.KundeZeile), (2, m.Signatur.FirmaZeile) })
        {
            var p = r2.Cells[i].AddParagraph(text);
            p.Format.Font.Size = 8;
            p.Format.Font.Color = new Color(51, 51, 51);
        }
        if (m.Protokolltext.Length > 0)
        {
            var p = sec.AddParagraph(m.Protokolltext);
            p.Format.Font.Size = 8;
            p.Format.Font.Color = new Color(51, 51, 51);
            p.Format.SpaceBefore = 12;
        }

        // Anlage 1 auf neuer Seite
        if (m.Leistungsverzeichnis.Count > 0)
        {
            sec.AddPageBreak();
            var at = sec.AddParagraph(m.AnlageTitel);
            at.Format.Font.Size = 13;
            at.Format.Font.Bold = true;
            at.Format.SpaceAfter = 3;
            var au = sec.AddParagraph(m.AnlageUntertitel);
            au.Format.Font.Size = 8;
            au.Format.Font.Color = new Color(51, 51, 51);
            au.Format.SpaceAfter = 8;
            var lv = sec.AddTable();
            lv.Borders.Width = 0;
            lv.Format.Font.Size = 9;
            lv.Format.SpaceAfter = 0;
            lv.TopPadding = 3;
            lv.BottomPadding = 3;
            double[] spalten = { breite - 100, 18, 22, 30, 30 };
            foreach (var w in spalten) lv.AddColumn(Unit.FromMillimeter(w));
            for (int i = 0; i < m.Leistungsverzeichnis.Count; i++)
            {
                var z = m.Leistungsverzeichnis[i];
                var row = lv.AddRow();
                bool kopfzeile = i == 0;
                bool fett = kopfzeile || m.IstSummenzeile(i);
                if (kopfzeile) row.HeadingFormat = true;
                row.Borders.Bottom.Width = kopfzeile ? 1.25 : 0.5;
                row.Borders.Bottom.Color = kopfzeile ? new Color(34, 34, 34) : Linie;
                bool breit = !kopfzeile && z[1].Length == 0 && z[2].Length == 0 && z[3].Length == 0;
                if (breit) row.Cells[0].MergeRight = 3;
                for (int j = 0; j < 5; j++)
                {
                    if (breit && j > 0 && j < 4) continue;
                    var p = row.Cells[j].AddParagraph(z.Length > j ? z[j] : "");
                    p.Format.Font.Bold = fett;
                    p.Format.Alignment = j == 0 ? ParagraphAlignment.Left : ParagraphAlignment.Right;
                }
            }
        }

        var renderer = new PdfDocumentRenderer { Document = doc };
        renderer.RenderDocument();
        renderer.PdfDocument.Save(pfad);
    }

    private static bool LogoLesbar(string pfad)
    {
        try
        {
            using var img = PdfSharp.Drawing.XImage.FromFile(pfad);
            return img.PixelWidth > 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string PdfName(Row c, bool final)
    {
        string bereich = final ? (c.S("Art") == "Nachtrag" ? "Vertragsnachträge" : "Unterzeichnete Verträge") : "Vertragsentwürfe";
        string name = $"{SafeName(c.S("VorgangID"))}_{(c.S("Art") == "Nachtrag" ? "Nachtrag" : "Vertrag")}_v{c.I("Version")}{(final ? "_unterzeichnet" : "_Entwurf_" + FileStamp())}.pdf";
        return Path.Combine(Paths.VorgangsOrdner(c.S("VorgangID"), bereich), name);
    }

    /// <summary>Exportiert die Version als PDF. Rückgabe: Dateipfad.</summary>
    public static string ExportPdf(int cid, bool final = false)
    {
        var c = Contract.GetContract(cid);
        string pfad = PdfName(c, final);
        if (final && File.Exists(pfad))
            throw new AppError("Das unterzeichnete Dokument existiert bereits und wird nicht überschrieben: " + pfad);
        var m = Build(cid, final);
        try
        {
            WritePdf(pfad, m);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new AppError("PDF-Export fehlgeschlagen: " + e.Message);
        }
        Audit.LogEvent("PDF_EXPORT", "Vertrag", cid, pfad);
        return pfad;
    }

    /// <summary>Exportiert die Live-Vorschau eines Vorgangs (nicht gespeicherter Stand) als PDF in den Ordner Vertragsentwürfe. Rückgabe: Dateipfad.</summary>
    public static string ExportVorschau(string vid)
    {
        string pfad = Path.Combine(Paths.VorgangsOrdner(vid, "Vertragsentwürfe"), $"{SafeName(vid)}_Vorschau_{FileStamp()}.pdf");
        try
        {
            WritePdf(pfad, Build(0, false, vid));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new AppError("PDF-Export fehlgeschlagen: " + e.Message);
        }
        return pfad;
    }

    /// <summary>Finalisiert eine unterzeichnete Version: finale PDF mit Unterschriften, SHA-256, Sperre. Rückgabe: Pfad.</summary>
    public static string FinalizeSigned(int cid)
    {
        Contract.AssertEditable(cid);
        var c = Contract.GetContract(cid);
        if (c.S("Status") != "Freigegeben" && c.S("Status") != "Versendet")
            throw new AppError("Nur freigegebene Vertragsversionen können unterzeichnet werden.");
        if (c.N("Bestaetigt") != 1)
            throw new AppError("Die ausdrückliche Bestätigung des Vertragsinhalts fehlt.");
        if (!c.B("SigKundeAm") || !c.B("SigFirmaAm"))
            throw new AppError("Es fehlen Unterschriften (Auftraggeber und Unternehmensvertreter erforderlich).");
        string pfad = ExportPdf(cid, true);
        string h = Sha256File(pfad);
        if (h.Length != 64) throw new AppError("Der Prüfwert der PDF-Datei konnte nicht berechnet werden.");
        Contract.MarkSigned(cid, pfad, h);
        try
        {
            File.WriteAllText(pfad + ".sha256.txt",
                $"{h}  {Path.GetFileName(pfad)}\nErstellt: {IsoStamp()} | Vorgang {c.S("VorgangID")} | Version {c.I("Version")}\n", new UTF8Encoding(false));
            File.SetAttributes(pfad, File.GetAttributes(pfad) | FileAttributes.ReadOnly);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Prüfwertdatei und Schreibschutz sind ergänzend; der Prüfwert steht in der Datenbank
        }
        return pfad;
    }

    /// <summary>Exportiert die Vorgangsakte (Journal) als Textdatei in den Ordner Absprachen.</summary>
    public static string ExportAkte(string vid)
    {
        string pfad = Path.Combine(Paths.VorgangsOrdner(vid, "Absprachen"), $"{SafeName(vid)}_Akte_{FileStamp()}.txt");
        var sb = new StringBuilder();
        sb.Append($"Vorgangsakte {vid} - exportiert {IsoStamp()}\n");
        foreach (var j in Db.Find("tblJournal", new Row { ["VorgangID"] = vid }))
        {
            sb.Append(new string('-', 70)).Append('\n');
            sb.Append($"{j.S("Zeit")} | {j.S("Typ")} | {j.S("Benutzer")}{(j.N("Vertragsrelevant") == 1 ? " | VERTRAGSRELEVANT" : "")}\n");
            sb.Append(j.S("Betreff")).Append('\n').Append(j.S("Inhalt")).Append('\n');
        }
        File.WriteAllText(pfad, sb.ToString(), new UTF8Encoding(false));
        return pfad;
    }
}
