using System.Text.RegularExpressions;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Druckbare Prüfliste der Rechtsdatenbank (tblRecht) und der Klauselbibliothek (tblKlauseln) als PDF.
///
/// Die Liste ist eine Arbeitshilfe für die manuelle Prüfung durch Inhaber bzw. Rechtsanwalt. Sie nimmt selbst keine Verifizierung vor
/// und gibt den Status der Einträge unverändert wieder.</summary>
public static class LegalPruefliste
{
    public const string Titel = "Prüfliste Rechtsgrundlagen";

    public const string Hinweis =
        "Alle Einträge sind unverbindliche Arbeitshilfen und keine Rechtsberatung. Die Kurzinhalte sind eigene Zusammenfassungen und ersetzen "
        + "nicht den Gesetzestext. Einträge mit dem Status »nicht verifiziert« wurden von niemandem rechtlich geprüft; ein Vermerk »Abgleich mit "
        + "gesetze-im-internet.de« belegt nur, dass die Fundstelle zum genannten Datum unter der angegebenen Adresse vorhanden war (technischer "
        + "Abgleich), nicht die inhaltliche Richtigkeit oder Aktualität. Bitte jede Fundstelle gegen die amtliche Quelle prüfen, in der Spalte "
        + "»geprüft« abzeichnen und die Prüfung anschließend in der Rechtsdatenbank dokumentieren.";

    private static readonly string[] GesetzFolge =
    {
        "BGB", "EGBGB", "HGB", "PAngV", "DL-InfoV", "VSBG", "ProdHaftG", "ZPO", "UStG", "UStDV", "AO", "DSGVO", "BDSG", "eIDAS-VO",
    };

    private static readonly Color Grau = new Color(70, 70, 70);
    private static readonly Color Linie = new Color(136, 136, 136);
    private static readonly Color KopfGrund = new Color(228, 228, 228);
    private static readonly Color GruppeGrund = new Color(242, 242, 242);

    /// <summary>Fundstelle in üblicher Zitierweise, z. B. »§ 312g BGB« oder »§ 309 Nr. 5 BGB«.</summary>
    public static string Fundstelle(Row r)
    {
        string p = (r.S("Paragraf") + " " + r.S("Absatz")).Trim();
        return p.StartsWith("(") ? r.S("Gesetz") + " " + p : p + " " + r.S("Gesetz");
    }

    /// <summary>Zitate einer mit ; getrennten Liste von Rechtsgrundlagen-IDs; fehlende IDs werden ausdrücklich ausgewiesen.</summary>
    private static string ZitatListe(string ids)
        => string.Join("; ", ids.Split(';').Select(p => p.Trim()).Where(p => p.Length > 0).Select(id =>
        {
            var r = Db.Get("tblRecht", id);
            return r == null ? id + " (nicht in Rechtsdatenbank)" : Fundstelle(r);
        }));

    /// <summary>Vergleich mit numerischer Auswertung von Ziffernfolgen (§ 13 vor § 104, § 312 vor § 312a, Nr. 5 vor Nr. 12).</summary>
    private static int Natuerlich(string a, string b)
    {
        var ta = Regex.Matches(a, @"\d+|\D+");
        var tb = Regex.Matches(b, @"\d+|\D+");
        for (int i = 0; i < Math.Min(ta.Count, tb.Count); i++)
        {
            string x = ta[i].Value, y = tb[i].Value;
            int c = char.IsDigit(x[0]) && char.IsDigit(y[0])
                ? (x.TrimStart('0').Length != y.TrimStart('0').Length
                    ? x.TrimStart('0').Length.CompareTo(y.TrimStart('0').Length)
                    : string.CompareOrdinal(x.TrimStart('0'), y.TrimStart('0')))
                : string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
        }
        return ta.Count.CompareTo(tb.Count);
    }

    private static int GesetzRang(string gesetz)
    {
        int i = Array.IndexOf(GesetzFolge, gesetz);
        return i >= 0 ? i : GesetzFolge.Length;
    }

    /// <summary>Rechtsgrundlagen sortiert nach Gesetz und Fundstelle.</summary>
    public static List<Row> Rechtsgrundlagen()
    {
        var rows = Db.AllRows("tblRecht");
        rows.Sort((a, b) =>
        {
            int c = GesetzRang(a.S("Gesetz")).CompareTo(GesetzRang(b.S("Gesetz")));
            if (c == 0) c = string.Compare(a.S("Gesetz"), b.S("Gesetz"), StringComparison.OrdinalIgnoreCase);
            if (c == 0) c = Natuerlich(a.S("Paragraf"), b.S("Paragraf"));
            if (c == 0) c = Natuerlich(a.S("Absatz"), b.S("Absatz"));
            return c != 0 ? c : string.CompareOrdinal(a.S("ID"), b.S("ID"));
        });
        return rows;
    }

    /// <summary>Aktive Klauseln, je Klauselschlüssel nur die höchste Version, in Vertragsreihenfolge.</summary>
    public static List<Row> AktiveKlauseln()
        => Db.AllRows("tblKlauseln")
            .Where(k => k.N("Aktiv") == 1)
            .GroupBy(k => k.S("KlauselKey"))
            .Select(g => g.OrderByDescending(k => k.N("Version")).ThenByDescending(k => k.N("ID")).First())
            .OrderBy(k => k.N("Sort")).ThenBy(k => k.N("ID"))
            .ToList();

    private static string StatusText(Row r)
    {
        string s;
        if (r.S("Verifiziert") == LegalKb.StGeprueft)
        {
            s = "verifiziert (manuell geprüft";
            if (r.D("LetztePruefung").HasValue) s += " am " + FmtDate(r.D("LetztePruefung"));
            if (r.B("GeprueftVon")) s += " von " + r.S("GeprueftVon");
            s += ")";
            if (LegalKb.Status(r.S("ID")) == "VERALTET") s += " - Prüfung veraltet";
        }
        else s = "nicht verifiziert";
        if (r.B("Stand")) s += "\n" + r.S("Stand");
        return s;
    }

    /// <summary>Zerlegt lange Zeichenfolgen ohne Leerzeichen (Internetadressen) in Zeilen, die in die Tabellenspalte passen.</summary>
    private static List<string> Umbrechen(string text, int max)
    {
        var zeilen = new List<string>();
        string rest = text;
        while (rest.Length > max)
        {
            int i = rest.LastIndexOf('/', max - 1);
            if (i < 12) i = max - 1;
            zeilen.Add(rest.Substring(0, i + 1));
            rest = rest.Substring(i + 1);
        }
        if (rest.Length > 0) zeilen.Add(rest);
        return zeilen;
    }

    private static void Zelle(Cell zelle, string text, bool fett = false)
    {
        string[] teile = (text ?? "").Split('\n');
        var p = zelle.AddParagraph();
        p.Format.Font.Bold = fett;
        for (int i = 0; i < teile.Length; i++)
        {
            if (i > 0) p.AddLineBreak();
            p.AddText(teile[i]);
        }
    }

    private static Table NeueTabelle(Section sec, double[] spalten, string[] kopf)
    {
        var t = sec.AddTable();
        t.Borders.Width = 0.5;
        t.Borders.Color = Linie;
        t.Format.Font.Size = 7;
        t.Format.SpaceAfter = 0;
        t.TopPadding = 2;
        t.BottomPadding = 2;
        t.LeftPadding = 2;
        t.RightPadding = 2;
        foreach (double w in spalten) t.AddColumn(Unit.FromMillimeter(w));
        var k = t.AddRow();
        k.HeadingFormat = true;
        k.Shading.Color = KopfGrund;
        for (int i = 0; i < kopf.Length; i++) Zelle(k.Cells[i], kopf[i], true);
        return t;
    }

    private static void Gruppenzeile(Table t, string text, int spalten)
    {
        var g = t.AddRow();
        g.Shading.Color = GruppeGrund;
        g.KeepWith = 1;
        g.Cells[0].MergeRight = spalten - 1;
        Zelle(g.Cells[0], text, true);
    }

    private const string Abzeichnen = "☐ geprüft\nDatum: ________\nKürzel: _______";

    /// <summary>Schreibt die Prüfliste als PDF (A4 quer) nach <paramref name="pfad"/> und liefert den geschriebenen Pfad zurück.</summary>
    public static string Export(string pfad)
    {
        if (string.IsNullOrWhiteSpace(pfad)) throw new AppError("Bitte einen Dateipfad für die Prüfliste angeben.");
        pfad = Path.GetFullPath(pfad);
        if (!pfad.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) pfad += ".pdf";
        string? ordner = Path.GetDirectoryName(pfad);
        if (!string.IsNullOrEmpty(ordner)) Directory.CreateDirectory(ordner);

        var recht = Rechtsgrundlagen();
        var klauseln = AktiveKlauseln();
        int geprueft = recht.Count(r => r.S("Verifiziert") == LegalKb.StGeprueft);
        string firma = Db.Cfg("FIRMA_NAME");

        EmbeddedFontResolver.Register();
        var doc = new Document();
        doc.Info.Title = Titel;
        doc.Info.Author = firma;
        var normal = doc.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.Familie;
        normal.Font.Size = 9;
        normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(3);

        var sec = doc.AddSection();
        sec.PageSetup = doc.DefaultPageSetup.Clone();
        // A4 quer: Maße ausdrücklich setzen (die geklonten Standardmaße sind Hochformat und würden sonst beibehalten).
        sec.PageSetup.Orientation = Orientation.Portrait;
        sec.PageSetup.PageWidth = Unit.FromMillimeter(297);
        sec.PageSetup.PageHeight = Unit.FromMillimeter(210);
        sec.PageSetup.LeftMargin = Unit.FromMillimeter(14);
        sec.PageSetup.RightMargin = Unit.FromMillimeter(14);
        sec.PageSetup.TopMargin = Unit.FromMillimeter(18);
        sec.PageSetup.BottomMargin = Unit.FromMillimeter(16);
        sec.PageSetup.HeaderDistance = Unit.FromMillimeter(8);
        sec.PageSetup.FooterDistance = Unit.FromMillimeter(7);
        const double breite = 297 - 14 - 14;

        var kp = sec.Headers.Primary.AddParagraph(Titel + " - Stand " + FmtDate(DateTime.Today) + " - nicht verifizierte Arbeitshilfe, keine Rechtsberatung");
        kp.Format.Alignment = ParagraphAlignment.Right;
        kp.Format.Font.Size = 7;
        kp.Format.Font.Color = Grau;
        var fp = sec.Footers.Primary.AddParagraph();
        fp.Format.Alignment = ParagraphAlignment.Center;
        fp.Format.Font.Size = 7;
        fp.Format.Font.Color = Grau;
        fp.AddText("Seite ");
        fp.AddPageField();
        fp.AddText(" von ");
        fp.AddNumPagesField();

        var t1 = sec.AddParagraph(Titel);
        t1.Format.Font.Size = 16;
        t1.Format.Font.Bold = true;
        t1.Format.SpaceAfter = 2;
        var dz = sec.AddParagraph("Erstellt am " + FmtDate(DateTime.Today) + (firma.Length > 0 ? " - " + firma : "")
                                  + $" - {recht.Count} Rechtsgrundlagen (davon {geprueft} manuell geprüft, {recht.Count - geprueft} nicht verifiziert), "
                                  + $"{klauseln.Count} aktive Klauseln");
        dz.Format.Font.Size = 8;
        dz.Format.Font.Color = Grau;
        var hw = sec.AddParagraph(Hinweis);
        hw.Format.Font.Size = 8;
        hw.Format.Borders.Width = 0.75;
        hw.Format.Borders.Color = Linie;
        hw.Format.Borders.Distance = 4;
        hw.Format.SpaceBefore = 6;
        hw.Format.SpaceAfter = 10;
        hw.Format.LeftIndent = Unit.FromMillimeter(1.5);
        hw.Format.RightIndent = Unit.FromMillimeter(1.5);

        // ---------------------------------------------------------------- Teil 1: Rechtsgrundlagen
        var h1 = sec.AddParagraph("Teil 1: Rechtsgrundlagen der Rechtsdatenbank");
        h1.Format.Font.Size = 12;
        h1.Format.Font.Bold = true;
        h1.Format.SpaceAfter = 4;
        h1.Format.KeepWithNext = true;

        double[] sp1 = { 27, 72, 58, 46, 38, breite - 27 - 72 - 58 - 46 - 38 };
        string[] kopf1 = { "Fundstelle", "Kurzinhalt", "Wofür im Programm verwendet", "Quelle", "Status / Stand", "geprüft ☐ / Datum / Kürzel" };
        foreach (var gesetz in recht.GroupBy(r => r.S("Gesetz")))
        {
            int anzahl = gesetz.Count();
            var gh = sec.AddParagraph($"{gesetz.Key} ({anzahl} {(anzahl == 1 ? "Eintrag" : "Einträge")})");
            gh.Format.Font.Size = 10;
            gh.Format.Font.Bold = true;
            gh.Format.SpaceBefore = 8;
            gh.Format.SpaceAfter = 3;
            gh.Format.KeepWithNext = true;
            var t = NeueTabelle(sec, sp1, kopf1);
            string gebiet = "\u0000";
            foreach (var r in gesetz)
            {
                if (r.S("Rechtsgebiet") != gebiet)
                {
                    gebiet = r.S("Rechtsgebiet");
                    Gruppenzeile(t, gesetz.Key + " - " + Nz(gebiet, "ohne Rechtsgebiet"), sp1.Length);
                }
                var z = t.AddRow();
                Zelle(z.Cells[0], Fundstelle(r), true);
                Zelle(z.Cells[1], r.S("Kurzinhalt"));
                Zelle(z.Cells[2], r.S("Anwendungsbereich"));
                var qp = z.Cells[3].AddParagraph();
                qp.Format.Font.Size = 6;
                string url = r.S("Quelle");
                if (url.Length > 0)
                {
                    var teile = Umbrechen(url, 36);
                    FormattedText ziel = url.StartsWith("http", StringComparison.OrdinalIgnoreCase)
                        ? qp.AddHyperlink(url, HyperlinkType.Web).AddFormattedText()
                        : qp.AddFormattedText();
                    for (int i = 0; i < teile.Count; i++)
                    {
                        if (i > 0) ziel.AddLineBreak();
                        ziel.AddText(teile[i]);
                    }
                }
                Zelle(z.Cells[4], StatusText(r));
                Zelle(z.Cells[5], Abzeichnen);
            }
        }

        // ---------------------------------------------------------------- Teil 2: Klauseln
        sec.AddPageBreak();
        var h2 = sec.AddParagraph("Teil 2: Vertragsklauseln der Klauselbibliothek (aktive, jeweils neueste Version)");
        h2.Format.Font.Size = 12;
        h2.Format.Font.Bold = true;
        h2.Format.SpaceAfter = 2;
        var h2b = sec.AddParagraph("Zu prüfen sind der Klauseltext (in der Klauselbibliothek des Programms) und die Zuordnung der zitierten Rechtsgrundlagen. "
                                   + "Der Prüfstatus »ENTWURF_UNGEPRUEFT« bedeutet: Klauseltext nicht anwaltlich geprüft.");
        h2b.Format.Font.Size = 8;
        h2b.Format.Font.Color = Grau;
        h2b.Format.SpaceAfter = 5;
        double[] sp2 = { 9, 52, 40, 15, 30, 95, breite - 9 - 52 - 40 - 15 - 30 - 95 };
        string[] kopf2 = { "Nr.", "Titel (Schlüssel, Version)", "Thema", "Ziel-gruppe", "Prüfstatus", "Zitierte Rechtsgrundlagen", "geprüft ☐ / Datum / Kürzel" };
        var t2 = NeueTabelle(sec, sp2, kopf2);
        int nr = 0;
        foreach (var k in klauseln)
        {
            nr++;
            var z = t2.AddRow();
            Zelle(z.Cells[0], nr.ToString());
            Zelle(z.Cells[1], k.S("Titel") + "\n(" + k.S("KlauselKey") + ", Version " + NStr(k.N("Version")) + ")", true);
            Zelle(z.Cells[2], k.S("Thema"));
            Zelle(z.Cells[3], k.S("Zielgruppe"));
            Zelle(z.Cells[4], Nz(k.S("Pruefstatus"), "(ohne)").Replace("_", "_ "));
            string rg = k.B("Rechtsgrundlagen") ? ZitatListe(k.S("Rechtsgrundlagen")) : "(keine Rechtsgrundlage verknüpft)";
            string st = LegalKb.StatusOfList(k.S("Rechtsgrundlagen"));
            string stText = st switch
            {
                "OK" => "alle manuell geprüft und aktuell",
                "UNVERIFIZIERT" => "nicht (vollständig) verifiziert",
                "VERALTET" => "Prüfung veraltet",
                "FEHLT" => "mindestens eine Fundstelle fehlt in der Rechtsdatenbank",
                _ => "",
            };
            Zelle(z.Cells[5], rg + (stText.Length > 0 ? "\nStatus der Rechtsgrundlagen: " + stText : ""));
            Zelle(z.Cells[6], Abzeichnen);
        }

        var ende = sec.AddParagraph("Geprüft durch (Name, Funktion): ______________________________    Ort, Datum: ____________________    Unterschrift: ______________________________");
        ende.Format.Font.Size = 8;
        ende.Format.SpaceBefore = 16;
        var dis = sec.AddParagraph(LegalCheck.Disclaimer);
        dis.Format.Font.Size = 7;
        dis.Format.Font.Color = Grau;

        var renderer = new PdfDocumentRenderer { Document = doc };
        renderer.RenderDocument();
        renderer.PdfDocument.Save(pfad);
        return pfad;
    }
}
