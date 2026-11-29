using AVTool.Core;
using Xunit;

namespace AVTool.Tests;

/// <summary>Kalkulationsengine und Unternehmensrichtlinien.</summary>
public class KalkulationTests : TestBase
{
    private static string Feier()
    {
        int kid = MakeKunde("B2C");
        string vid = MakeVorgang(kid, "Geburtstagsfeier", 30, 60);
        Catalog.AddPosition(vid, 15);      // Buffet Regional 34 x 30, SK 15
        return vid;
    }

    [Fact]
    public void KalkulationKennzahlen()
    {
        string vid = Feier();
        var c = Pricing.Calculate(vid);
        Assert.Equal(1020, c.N("Umsatz"), 6);
        Assert.Equal(450, c.N("Wareneinsatz"), 6);
        Assert.Equal(570, c.N("DB1"), 6);
        Assert.Equal(2, c.I("ServiceKraefte"));
        Assert.Equal(2 * 8 * 24 + 1 * 5 * 28, c.N("Personalkosten"), 6);
        Assert.Equal(80 + 45, c.N("Reinigung"), 6);
        Assert.True(c.N("Opportunitaet") > 0);
        Assert.Equal("UNRENTABEL", c.S("Bewertung"));
        Assert.True(c.N("Fehlbetrag") > 0);
    }

    [Fact]
    public void SiebenModelleUndUebernahme()
    {
        string vid = Feier();
        var s = Pricing.Suggestions(vid);
        Assert.Equal(7, s.Count);
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7 }, s.Select(x => x.I("Modell")).ToArray());
        var m1 = s[0];
        Assert.True(m1.N("Raummiete") > 0);
        Assert.True(m1.N("DBQuote") >= 25 - 0.5);
        Assert.True(m1.S("Begruendung").Length > 50);
        Assert.Contains("Mindestdeckungsbeitrag", Policy.AsText(vid));
        Pricing.ApplySuggestion(vid, m1);
        Assert.Equal("RENTABEL", Pricing.Calculate(vid).S("Bewertung"));
        Assert.DoesNotContain("Mindestdeckungsbeitrag", Policy.AsText(vid));
        Assert.Equal(1, Agreement.GetVorgang(vid).N("Abrechnungsmodell"));
    }

    [Fact]
    public void Richtlinien()
    {
        string vid = Feier();
        Pricing.ApplySuggestion(vid, Pricing.Suggestions(vid)[0]);
        Assert.Equal(3, Pricing.SonderStunden("20:00", "02:00"), 6);
        var v = Agreement.GetVorgang(vid);
        v["Ende"] = "02:00";
        Agreement.SaveVorgang(v);
        Assert.Contains("Sonderöffnungszeiten", Policy.AsText(vid));
        v["Ende"] = "23:00"; v["Exklusiv"] = 1;
        Agreement.SaveVorgang(v);
        Assert.Contains("Exklusive Raumnutzung", Policy.AsText(vid));
        v["Exklusiv"] = 0; v["RabattProzent"] = 10;
        Agreement.SaveVorgang(v);
        Assert.Contains("Genehmigung", Policy.AsText(vid));
        Assert.Equal(918, Catalog.Totals(vid).N("NettoFB"), 6);
        Policy.RabattGenehmigen(vid);
        Assert.DoesNotContain("erfordert die Genehmigung", Policy.AsText(vid));
    }

    [Fact]
    public void EmpfehlungenUndBericht()
    {
        string vid = Feier();
        var e = Pricing.Empfehlungen(vid);
        Assert.True(e.S("VerlaengerungText").Length > 20);
        Assert.True(e.N("AnzahlungProzent") >= 30);
        Assert.Contains("INTERNE KALKULATION", Pricing.Report(vid));
    }

    [Fact]
    public void Stornostaffel()
    {
        Assert.Equal(10, Agreement.StornoProzent("B2C", 100), 6);
        Assert.Equal(50, Agreement.StornoProzent("B2C", 45), 6);
        Assert.Equal(90, Agreement.StornoProzent("B2C", 1), 6);
        Assert.Contains("89 bis 60 Tage", Agreement.StornoStaffelText("B2C"));
    }
}
