using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Unternehmensspezifische Vertragsrichtlinien: Prüfung eines Vorgangs gegen tblConfig (Gruppe Richtlinie),
/// Preisgrenzen (UVP, Selbstkosten) und Beratungsregeln mit Sperrwirkung.</summary>
public static class Policy
{
    private static string N(object? x) => Util.NStr(x);

    /// <summary>Liste von Datensätzen (Regel, Stufe, Text). Stufe BLOCK verhindert die Standardfreigabe, WARN ist ein Hinweis.</summary>
    public static List<Row> Check(string vid)
    {
        var res = new List<Row>();
        void Add(string regel, string stufe, string text) => res.Add(new Row { ["Regel"] = regel, ["Stufe"] = stufe, ["Text"] = text });

        var v = Agreement.GetVorgang(vid);
        var k = Agreement.KundeOf(vid);
        var t = Catalog.Totals(vid);
        var c = Pricing.Calculate(vid);
        string typ = Nz(k.Get("Typ"), "B2C");

        if (Db.CfgN("POL_VERTRAGSPFLICHT_AB_PERSONEN") > 0 && v.N("Personen") >= Db.CfgN("POL_VERTRAGSPFLICHT_AB_PERSONEN") && Contract.SignedContractId(vid) == 0)
            Add("VERTRAGSPFLICHT", "WARN", $"Ab {N(Db.CfgN("POL_VERTRAGSPFLICHT_AB_PERSONEN"))} Personen ist ein unterzeichneter Vertrag verpflichtend.");
        if (Setup.Hat("MINDESTUMSATZ") && v.N("Exklusiv") == 1 && v.N("Mindestumsatz") < Db.CfgN("POL_MINDESTUMSATZ_EXKLUSIV"))
            Add("MINDESTUMSATZ_EXKLUSIV", "BLOCK", $"Exklusive Raumnutzung erfordert einen Mindestumsatz von mindestens {FmtEuro(Db.CfgN("POL_MINDESTUMSATZ_EXKLUSIV"))} netto (vereinbart: {FmtEuro(v.N("Mindestumsatz"))}).");
        double anzP = Db.CfgN("POL_ANZAHLUNG_PFLICHT_AB_PERSONEN"), anzU = Db.CfgN("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ");
        if (((anzP > 0 && v.N("Personen") >= anzP) || (anzU > 0 && t.N("Brutto") >= anzU))
            && v.N("AnzahlungProzent") <= 0)
            Add("ANZAHLUNG_PFLICHT", "BLOCK", $"Für Großveranstaltungen (ab {N(Db.CfgN("POL_ANZAHLUNG_PFLICHT_AB_PERSONEN"))} Personen oder {FmtEuro(Db.CfgN("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ"))} Auftragswert) ist eine Anzahlung verpflichtend.");
        if (Setup.Hat("SONDEROEFFNUNG") && (v.N("Sonderoeffnung") == 1 || c.N("SonderStunden") >= 0.5) && t.N("NettoSonder") <= 0)
            Add("SONDEROEFFNUNG_ZUSCHLAG", "BLOCK", $"Die Veranstaltung liegt {FmtNum(c.N("SonderStunden"), 1)} Std. außerhalb der Öffnungszeit; der Zuschlag für Sonderöffnungszeiten "
                                                    + $"({FmtEuro(Db.CfgN("POL_SONDEROEFFNUNG_ZUSCHLAG_STUNDE"))} je Stunde) fehlt.");
        if (Setup.Hat("KALKULATION") && c.S("Bewertung") != "RENTABEL" && c.S("Bewertung") != "OFFEN")
            Add("MINDEST_DB", "BLOCK", $"Deckungsbeitrag {FmtPct(c.N("DBQuote"))} unterschreitet den Mindestdeckungsbeitrag von {FmtPct(c.N("ZielQuote"))} (Fehlbetrag {FmtEuro(c.N("Fehlbetrag"))}).");
        if (v.N("RabattProzent") >= Db.CfgN("POL_RABATT_GENEHMIGUNG_AB") && v.N("RabattProzent") > 0 && !v.B("RabattGenehmigtVon"))
            Add("RABATT_GENEHMIGUNG", "BLOCK", $"Rabatt von {FmtPct(v.N("RabattProzent"))} erfordert die Genehmigung der Geschäftsführung.");
        if (v.N("RabattProzent") > Db.CfgN("POL_KULANZ_MAX_PROZENT") && Security.UserRole == "MA" && !v.B("RabattGenehmigtVon"))
            Add("KULANZGRENZE", "BLOCK", $"Rabatt überschreitet die Kulanzgrenze für Mitarbeiter ({FmtPct(Db.CfgN("POL_KULANZ_MAX_PROZENT"))}).");
        double ziel = Db.CfgN("POL_ZAHLUNGSZIEL_" + typ);
        if (v.N("ZahlungszielTage") > ziel && ziel > 0)
            Add("ZAHLUNGSZIEL", "WARN", $"Zahlungsziel {N(v.N("ZahlungszielTage"))} Tage überschreitet den Standard für diese Kundengruppe ({N(ziel)} Tage).");
        if (typ == "B2C" && v.N("AnzahlungProzent") > Db.CfgN("POL_ANZAHLUNG_MAX_B2C"))
            Add("ANZAHLUNG_MAX", "WARN", $"Anzahlung über {FmtPct(Db.CfgN("POL_ANZAHLUNG_MAX_B2C"))} bei Verbrauchern ist nach Unternehmensrichtlinie nicht vorgesehen.");
        if (c.B("Warnung")) Add("KAPAZITAET", "WARN", c.S("Warnung"));

        // Individuelle Preise: Abweichung von der unverbindlichen Preisempfehlung und Unterschreitung der Selbstkosten
        double kulanz = Db.CfgN("POL_KULANZ_MAX_PROZENT");
        foreach (var p in Catalog.Positions(vid))
        {
            double preis = p.N("EinzelNetto"), uvp = p.N("UVPNetto"), kosten = p.N("SelbstkostenEinheit");
            if (uvp > 0 && !v.B("RabattGenehmigtVon"))
            {
                double unter = (uvp - preis) / uvp * 100;
                if (unter > kulanz + 0.005)
                    Add("PREIS_UNTER_UVP", "BLOCK", $"»{p.S("Bezeichnung")}«: Preis {FmtEuro(preis)} netto liegt {FmtPct(unter)} unter der unverbindlichen Preisempfehlung "
                                                    + $"({FmtEuro(uvp)}); ohne Genehmigung der Geschäftsführung sind höchstens {FmtPct(kulanz)} zulässig.");
            }
            if (preis < kosten - 0.005)
                Add("PREIS_UNTER_KOSTEN", "BLOCK", $"»{p.S("Bezeichnung")}«: Preis {FmtEuro(preis)} netto liegt unter den Selbstkosten ({FmtEuro(kosten)}).");
        }

        // Beratungsregeln mit Sperrwirkung
        foreach (var r in Rules.Evaluate(vid))
            if (r.S("Art") == "SPERRE")
                Add("BERATUNGSREGEL", "BLOCK", $"Beratungsregel »{r.S("Titel")}«: {r.S("Text")}");
        return res;
    }

    public static bool HasBlocker(string vid) => Check(vid).Any(d => d.S("Stufe") == "BLOCK");

    public static string AsText(string vid)
    {
        string s = string.Concat(Check(vid).Select(d => (d.S("Stufe") == "BLOCK" ? "[SPERRE] " : "[Hinweis] ") + d.S("Text") + "\n"));
        return s.Length > 0 ? s : "Keine Verstöße gegen Unternehmensrichtlinien festgestellt.";
    }

    /// <summary>Genehmigung eines Rabatts bzw. einer Preisabweichung durch die Geschäftsführung.</summary>
    public static void RabattGenehmigen(string vid)
    {
        Security.Require("RABATT_GENEHMIGEN");
        var v = Agreement.GetVorgang(vid);
        v["RabattGenehmigtVon"] = Security.UserName + " am " + FmtDate(DateTime.Today);
        Agreement.SaveVorgang(v);
        Audit.LogEvent("RABATT_GENEHMIGT", "Vorgang", vid, FmtPct(v.N("RabattProzent")));
    }
}
