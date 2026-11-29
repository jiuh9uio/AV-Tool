using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AVTool.Core;

namespace AVTool.App.Views;

/// <summary>Live-Vertragsvorschau: baut aus demselben Dokumentmodell wie der PDF-Export ein formatiertes Dokument.</summary>
public static class DocumentView
{
    private static Paragraph P(string text, double size = 13.5, bool bold = false, TextAlignment align = TextAlignment.Left, double top = 0, double bottom = 6, Brush? color = null) =>
        new(new Run(text)) { FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextAlignment = align, Margin = new Thickness(0, top, 0, bottom), Foreground = color ?? Brushes.Black };

    private static BitmapImage? Img(byte[]? png)
    {
        if (png == null || png.Length == 0) return null;
        var bi = new BitmapImage();
        bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.StreamSource = new MemoryStream(png); bi.EndInit();
        return bi;
    }

    public static FlowDocument Build(DocumentModel m)
    {
        var d = new FlowDocument { FontFamily = new FontFamily("Segoe UI"), PagePadding = new Thickness(46, 34, 46, 34), Background = Brushes.White, ColumnWidth = 9999, LineHeight = 20 };
        d.Blocks.Add(P(m.FirmaName.Length > 0 ? m.FirmaName : "[Firmenname]", 22, true, bottom: 0));
        d.Blocks.Add(new Paragraph(new Run(m.Kontaktzeile)) { FontSize = 11.5, Foreground = Brushes.DimGray, Margin = new Thickness(0, 0, 0, 8), BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 0, 0, 8) });
        if (m.Entwurfsvermerk.Length > 0) d.Blocks.Add(P(m.Entwurfsvermerk, 12, true, TextAlignment.Right, color: new SolidColorBrush(Color.FromRgb(0xA0, 0x20, 0x20))));
        d.Blocks.Add(P(m.Titel, 21, true, TextAlignment.Center, 12, 2));
        foreach (var k in m.Kopfzeilen) d.Blocks.Add(P(k, 12, false, TextAlignment.Center, 0, 4, Brushes.DimGray));
        foreach (var a in m.Abschnitte)
        {
            if (a.Ueberschrift.Length > 0) d.Blocks.Add(P(a.Ueberschrift, 15, true, top: 14, bottom: 4));
            foreach (var abs in a.Absaetze) d.Blocks.Add(P(abs));
        }
        // Unterschriften
        d.Blocks.Add(P(m.Signatur.OrtDatum, top: 22, bottom: 4));
        var t = new Table { CellSpacing = 0 };
        t.Columns.Add(new TableColumn { Width = new GridLength(46, GridUnitType.Star) });
        t.Columns.Add(new TableColumn { Width = new GridLength(8, GridUnitType.Star) });
        t.Columns.Add(new TableColumn { Width = new GridLength(46, GridUnitType.Star) });
        var rg = new TableRowGroup();
        TableCell Sig(byte[]? png)
        {
            var img = Img(png);
            Block b = img != null ? new BlockUIContainer(new Image { Source = img, Height = 70, HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform }) : new Paragraph(new Run(" ")) { LineHeight = 70 };
            return new TableCell(b) { BorderBrush = Brushes.Black, BorderThickness = new Thickness(0, 0, 0, 1) };
        }
        var r1 = new TableRow();
        r1.Cells.Add(Sig(m.Signatur.KundePng)); r1.Cells.Add(new TableCell()); r1.Cells.Add(Sig(m.Signatur.FirmaPng));
        var r2 = new TableRow();
        r2.Cells.Add(new TableCell(P(m.Signatur.KundeZeile, 11.5))); r2.Cells.Add(new TableCell()); r2.Cells.Add(new TableCell(P(m.Signatur.FirmaZeile, 11.5)));
        rg.Rows.Add(r1); rg.Rows.Add(r2);
        t.RowGroups.Add(rg);
        d.Blocks.Add(t);
        if (m.Protokolltext.Length > 0) d.Blocks.Add(P(m.Protokolltext, 10.5, color: Brushes.DimGray, top: 8));
        // Anlage 1
        if (m.Leistungsverzeichnis.Count > 0)
        {
            d.Blocks.Add(P(m.AnlageTitel, 18, true, top: 34, bottom: 2));
            d.Blocks.Add(P(m.AnlageUntertitel, 11.5, color: Brushes.DimGray, bottom: 10));
            var lv = new Table { CellSpacing = 0 };
            foreach (var w in new[] { 46, 9, 11, 17, 17 }) lv.Columns.Add(new TableColumn { Width = new GridLength(w, GridUnitType.Star) });
            var g = new TableRowGroup();
            for (var i = 0; i < m.Leistungsverzeichnis.Count; i++)
            {
                var z = m.Leistungsverzeichnis[i];
                var row = new TableRow();
                var fett = i == 0 || m.IstSummenzeile(i);
                for (var c = 0; c < 5; c++)
                    row.Cells.Add(new TableCell(P(c < z.Length ? z[c] : "", 12.5, fett, c == 0 ? TextAlignment.Left : TextAlignment.Right, 0, 0))
                    { BorderBrush = i == 0 ? Brushes.Black : Brushes.Silver, BorderThickness = new Thickness(0, 0, 0, i == 0 ? 1.5 : 1), Padding = new Thickness(2, 6, 2, 6) });
                g.Rows.Add(row);
            }
            lv.RowGroups.Add(g);
            d.Blocks.Add(lv);
        }
        return d;
    }
}
