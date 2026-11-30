using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Pricing Engine: regelbasierte, deterministische Wirtschaftlichkeitsrechnung.
///
/// Alle Parameter stammen aus tblConfig (Gruppe Kalkulation/Richtlinie) und tblRaeume.
/// Ergebnisse sind ausschließlich intern und erscheinen nie im Kundenvertrag.</summary>
public static class Pricing
{
    private static string N(object? x) => Util.NStr(x);

    private static double SaisonFaktor(int monat)
    {
        double f = 1.0;
        foreach (var p in Db.Cfg("KALK_SAISON").Split(';'))
        {
            var q = p.Split(':');
            if (q.Length == 2 && (int)ToNum(q[0]) == monat) f = ToNum(q[1]);
        }
        return f;
    }

    private static double GaesteProService(string serviceform)
    {
        string s = Nz(serviceform).ToLowerInvariant();
        if (s.Length > 3) s = s.Substring(0, 3);
        double g;
        if (s is "men" or "kle") g = Db.CfgN("KALK_GAESTE_PRO_SERVICE_MENUE");      // »Kleines Menü« wird wie ein Menü serviert
        else if (s is "a-l" or "à-l" or "ala") g = Db.CfgN("KALK_GAESTE_PRO_SERVICE_ALACARTE");
        else if (s == "tag") g = Db.CfgN("KALK_GAESTE_PRO_SERVICE_TAGUNG");
        else g = Db.CfgN("KALK_GAESTE_PRO_SERVICE_BUFFET");
        return g > 0 ? g : 20;
    }

    private static double AltUmsatzTag(Row raum, DateTime d)
    {
        int wd = WochentagNr(d) - 1;
        if (wd <= 3) return raum.N("AltUmsatzMoDo");
        if (wd <= 5) return raum.N("AltUmsatzFrSa");
        return raum.N("AltUmsatzSo");
    }

    /// <summary>Stunden der Veranstaltung außerhalb der regulären Öffnungszeit.</summary>
    public static double SonderStunden(object? beginn, object? ende)
    {
        if (!Setup.Hat("SONDEROEFFNUNG")) return 0.0;
        int a = TimeMin(beginn), b = TimeMin(ende);
        int o1 = TimeMin(Db.Cfg("KALK_OEFFNUNG_VON")), o2 = TimeMin(Db.Cfg("KALK_OEFFNUNG_BIS"));
        if (a < 0 || b < 0 || o1 < 0 || o2 < 0) return 0.0;
        if (b <= a) b += 1440;
        if (o2 <= o1) o2 += 1440;
        int innen = 0;
        if (b > o1 && a < o2) innen = Math.Min(b, o2) - Math.Max(a, o1);
        return ((b - a) - innen) / 60.0;
    }

    /// <summary>Vollständige Kalkulation eines Vorgangs. Rückgabe: Kennzahlen.</summary>
    public static Row Calculate(string vid)
    {
        var v = Agreement.GetVorgang(vid);
        var t = Catalog.Totals(vid);
        var k = Agreement.KundeOf(vid);
        double personen = v.N("Personen");
        double mp = v.N("MindestPersonen") > 0 ? v.N("MindestPersonen") : personen;
        double dauer = DauerStd(v.S("Beginn"), v.S("Ende"));
        if (dauer <= 0) dauer = 5;
        double beleg = DauerStd(Nz(v.S("AufbauAb"), v.S("Beginn")), Nz(v.S("AbbauBis"), v.S("Ende")));
        if (beleg < dauer) beleg = dauer + 2;
        double vorb = Db.CfgN("KALK_VORBEREITUNG_STD");
        double q = Db.CfgN("POL_MIN_DB_PROZENT") / 100;
        DateTime? datum = v.D("Datum");

        int nService = 0, nKueche = 0;
        if (personen > 0) nService = Ceil(personen / GaesteProService(v.S("Serviceform")));
        if (t.N("NettoFB") > 0 && personen > 0)
        {
            double gpk = Db.CfgN("KALK_GAESTE_PRO_KOCH");
            nKueche = Ceil(personen / (gpk > 0 ? gpk : 40));
        }
        if (Nz(v.S("Serviceform")).ToLowerInvariant() == "ohne")
        {
            nService = personen > 0 ? 1 : 0;
            nKueche = 0;
        }
        double personal = nService * (dauer + vorb) * Db.CfgN("KALK_LOHN_SERVICE") + nKueche * (dauer * 0.5 + vorb) * Db.CfgN("KALK_LOHN_KUECHE");

        double reinigung = Db.CfgN("KALK_REINIGUNG_PAUSCHAL") + Db.CfgN("KALK_REINIGUNG_PRO_PERSON") * personen;
        double energie = beleg * Db.CfgN("KALK_ENERGIE_STUNDE");
        double sStd = SonderStunden(v.S("Beginn"), v.S("Ende"));
        double sonder = sStd * Db.CfgN("KALK_SONDEROEFFNUNG_KOSTEN_STD");

        double oeff = DauerStd(Db.Cfg("KALK_OEFFNUNG_VON"), Db.Cfg("KALK_OEFFNUNG_BIS"));
        if (oeff <= 0) oeff = 12;
        double saison = 1.0;
        double altUmsatz = 0.0;
        Row? raum = v.B("RaumID") ? Db.Get("tblRaeume", v["RaumID"]) : null;
        if (datum.HasValue)
        {
            saison = SaisonFaktor(datum.Value.Month);
            if (v.N("Exklusiv") == 1)
            {
                foreach (var r in Db.AllRows("tblRaeume"))
                    if (r.N("Aktiv") == 1) altUmsatz += AltUmsatzTag(r, datum.Value);
            }
            else if (raum != null)
            {
                altUmsatz = AltUmsatzTag(raum, datum.Value);
            }
        }
        double anteil = Math.Min(1.0, beleg / oeff);
        altUmsatz = altUmsatz * saison * anteil;
        double opp = altUmsatz * Db.CfgN("KALK_ALT_DB_QUOTE") / 100;

        double p = Db.CfgN(k.S("Typ") == "B2C" ? "KALK_STORNO_RISIKO_B2C" : "KALK_STORNO_RISIKO_B2B") / 100;
        int tage = datum.HasValue ? (datum.Value - DateTime.Today).Days : 0;
        if (tage > 180) p *= 1.5;
        double risiko = Math.Max(0.0, p * (opp + 0.2 * t.N("Kosten")) * (1 - v.N("AnzahlungProzent") / 100));

        double umsatz = t.N("Netto");
        double kosten = t.N("Kosten");
        double db1 = umsatz - kosten;
        double db2 = db1 - personal - reinigung - energie - sonder;
        double db3 = db2 - opp - risiko;

        string warn = "";
        double kap = raum != null ? raum.N("KapazitaetMax") : 0;
        if (kap > 0 && personen > kap)
            warn += $"Personenzahl ({N(personen)}) übersteigt die Raumkapazität ({N(kap)}). ";
        if (kap > 0 && personen > 0 && personen < kap * 0.4 && v.N("Exklusiv") == 0)
            warn += $"Raum nur zu {FmtPct(personen / kap * 100)} ausgelastet - kleineren Raum prüfen. ";

        var c = new Row
        {
            ["Umsatz"] = Round2(umsatz), ["UmsatzFB"] = t.N("NettoFB"), ["UmsatzRaum"] = t.N("NettoRaum"), ["Wareneinsatz"] = Round2(kosten),
            ["ServiceKraefte"] = nService, ["KuechenKraefte"] = nKueche, ["Personalkosten"] = Round2(personal), ["Reinigung"] = Round2(reinigung),
            ["Energie"] = Round2(energie), ["Sonderoeffnung"] = Round2(sonder), ["SonderStunden"] = sStd, ["Alternativumsatz"] = Round2(altUmsatz),
            ["Opportunitaet"] = Round2(opp), ["Saisonfaktor"] = saison, ["Stornorisiko"] = Round2(risiko), ["DB1"] = Round2(db1), ["DB2"] = Round2(db2),
            ["DB3"] = Round2(db3), ["DBQuote"] = umsatz > 0 ? Round2(db3 / umsatz * 100) : 0.0, ["ZielQuote"] = q * 100, ["Dauer"] = dauer,
            ["Belegung"] = beleg, ["Personen"] = personen, ["MindestPersonen"] = mp,
            ["Fixkosten"] = Round2(personal + reinigung + energie + sonder + opp + risiko),
            ["PreisuntergrenzeKurz"] = Round2(kosten + personal + reinigung + energie + sonder),
            ["PreisuntergrenzeLang"] = Round2(kosten + personal + reinigung + energie + sonder + opp + risiko),
            ["Fehlbetrag"] = 0.0,
        };
        if (q < 1) c["Fehlbetrag"] = (q * umsatz - db3) > 0 ? Round2((q * umsatz - db3) / (1 - q)) : 0.0;
        if (umsatz <= 0) c["Bewertung"] = "OFFEN";
        else if (db3 / umsatz >= q - 0.00001) c["Bewertung"] = "RENTABEL";
        else if (db3 >= 0) c["Bewertung"] = "GRENZWERTIG";
        else c["Bewertung"] = "UNRENTABEL";
        c["Warnung"] = warn.Trim();
        return c;
    }

    private static Row Vorschlag(int modell, string titel, double miete, double mindest, double pp, int anrechnung, double dbeitrag, double umsatz,
        string text, bool machbar = true)
        => new Row
        {
            ["Modell"] = modell, ["Titel"] = titel, ["Raummiete"] = Round2(miete), ["Mindestumsatz"] = Round2(mindest), ["PauschalePP"] = Round2(pp),
            ["Anrechnung"] = anrechnung, ["DB"] = Round2(dbeitrag), ["DBQuote"] = umsatz > 0 ? Round2(dbeitrag / umsatz * 100) : 0.0,
            ["Begruendung"] = text, ["Machbar"] = machbar ? 1 : 0,
        };

    /// <summary>Sieben Abrechnungsmodelle mit Vorschlagswerten, erwartetem Deckungsbeitrag und Begründung.</summary>
    public static List<Row> Suggestions(string vid)
    {
        var res = new List<Row>();
        var c = Calculate(vid);
        var v = Agreement.GetVorgang(vid);
        double q = c.N("ZielQuote") / 100;
        double U0 = c.N("Umsatz") - c.N("UmsatzRaum");
        double WE = c.N("Wareneinsatz");
        double F = c.N("Fixkosten");
        double E0 = U0 - WE - F;
        double ufb = c.N("UmsatzFB");
        double mp = c.N("MindestPersonen");
        double polEx = Db.CfgN("POL_MINDESTUMSATZ_EXKLUSIV");
        string grund = $"Basis: Umsatz ohne Raummiete {FmtEuro(U0)}, Wareneinsatz/Selbstkosten {FmtEuro(WE)}, Personal {FmtEuro(c.N("Personalkosten"))}, "
                       + $"Reinigung/Energie/Sonderöffnung {FmtEuro(c.N("Reinigung") + c.N("Energie") + c.N("Sonderoeffnung"))}, "
                       + $"entgangener Deckungsbeitrag aus Alternativgeschäft {FmtEuro(c.N("Opportunitaet"))} (Saisonfaktor {FmtNum(c.N("Saisonfaktor"), 2)}), "
                       + $"Stornorisiko {FmtEuro(c.N("Stornorisiko"))}. Ziel-Deckungsbeitrag {FmtPct(q * 100)}.";

        // 1 Feste Raummiete
        double R1 = q < 1 ? RoundUp((q * U0 - E0) / (1 - q), 10) : 0.0;
        if (R1 < 0) R1 = 0.0;
        string t;
        if (R1 == 0)
            t = "Der Ziel-Deckungsbeitrag wird bereits ohne Raummiete erreicht; eine Raummiete ist wirtschaftlich nicht erforderlich. " + grund;
        else
            t = $"Eine feste Raummiete von {FmtEuro(R1)} netto schließt die Lücke zum Ziel-Deckungsbeitrag unabhängig vom tatsächlichen Verzehr. " + grund;
        res.Add(Vorschlag(1, "Feste Raummiete", R1, 0, 0, 0, E0 + R1, U0 + R1, t));

        // 2 Mindestumsatz ohne Raummiete
        double m0 = U0 > 0 ? (U0 - WE) / U0 : 0.0;
        double MU;
        if (m0 > q + 0.01)
        {
            MU = RoundUp(F / (m0 - q), 50);
            if (v.N("Exklusiv") == 1 && MU < polEx) MU = polEx;
            double dbeitrag = U0 * m0 - F;
            if (MU > U0) dbeitrag += MU - U0;
            t = $"Bei einer Rohmarge der gewählten Leistungen von {FmtPct(m0 * 100)} deckt ein Mindestumsatz von {FmtEuro(MU)} netto die veranstaltungsbezogenen Kosten "
                + "und den Ziel-Deckungsbeitrag. "
                + (MU > U0 ? "Der erwartete Umsatz liegt darunter; die Differenz würde nachberechnet. " : "Der erwartete Umsatz liegt darüber. ")
                + grund;
            res.Add(Vorschlag(2, "Mindestumsatz ohne Raummiete", 0, MU, 0, 0, dbeitrag, Math.Max(MU, U0), t));
        }
        else
        {
            MU = RoundUp(U0 * 1.2, 50);
            res.Add(Vorschlag(2, "Mindestumsatz ohne Raummiete", 0, 0, 0, 0, E0, U0,
                $"Nicht empfehlenswert: Die Rohmarge der gewählten Leistungen ({FmtPct(m0 * 100)}) liegt nicht ausreichend über dem "
                + "Ziel-Deckungsbeitrag; ein Mindestumsatz allein kann die Fixkosten nicht decken. " + grund, false));
        }

        // 3 Raummiete mit Mindestumsatz
        double MU3 = Math.Floor(ufb * 0.9 / 50) * 50;
        if (v.N("Exklusiv") == 1 && MU3 < polEx) MU3 = polEx;
        t = $"Kombination: Der Mindestumsatz von {FmtEuro(MU3)} netto sichert rund 90 % des erwarteten Speisen- und Getränkeumsatzes gegen sinkende "
            + $"Teilnehmerzahlen ab; die Raummiete von {FmtEuro(R1)} netto deckt die verbleibende Lücke. " + grund;
        res.Add(Vorschlag(3, "Raummiete mit Mindestumsatz", R1, MU3, 0, 0, E0 + R1, U0 + R1, t));

        // 4 Personenbezogene Veranstaltungspauschale
        if (mp > 0 && q < 1)
        {
            double pp = RoundUp((WE + F) / (1 - q) / mp, 0.5);
            t = $"Vollkosten ({FmtEuro(WE + F)}) zuzüglich Ziel-Deckungsbeitrag, verteilt auf die garantierte Mindestpersonenzahl von {N(mp)}: {FmtEuro(pp)} netto je Person. "
                + "Abrechnung mindestens der garantierten Personenzahl. " + grund;
            res.Add(Vorschlag(4, "Personenbezogene Veranstaltungspauschale", 0, 0, pp, 0, pp * mp - WE - F, pp * mp, t));
        }
        else
        {
            res.Add(Vorschlag(4, "Personenbezogene Veranstaltungspauschale", 0, 0, 0, 0, E0, U0, "Nicht berechenbar: Personenzahl fehlt.", false));
        }

        // 5 Zeitabhängige Raummiete
        Row? raum = v.B("RaumID") ? Db.Get("tblRaeume", v["RaumID"]) : null;
        double minStd = raum != null ? raum.N("GrundmieteStunde") : 0;
        double beleg = c.N("Belegung");
        double std = beleg > 0 ? RoundUp(R1 / beleg, 5) : 0.0;
        if (std < minStd) std = minStd;
        t = $"Raummiete je angefangene Belegungsstunde (inkl. Auf- und Abbau, {FmtNum(beleg, 1)} Std.): {FmtEuro(std)} netto; mindestens der Grundstundensatz des Raums. "
            + "Verlängerungen erhöhen die Miete automatisch. " + grund;
        res.Add(Vorschlag(5, "Zeitabhängige Raummiete", std * beleg, 0, 0, 0, E0 + std * beleg, U0 + std * beleg, t));

        // 6 Umsatzabhängige Anrechnung der Raummiete
        double fRaum = c.N("Opportunitaet") + c.N("Reinigung") + c.N("Energie");
        double R6 = q < 1 ? RoundUp(fRaum / (1 - q), 10) : 0.0;
        if (R6 < R1) R6 = R1;
        double db6 = ufb < MU ? E0 + R6 : E0;
        t = $"Raummiete {FmtEuro(R6)} netto (raumbezogene Kosten: entgangenes Alternativgeschäft, Reinigung, Energie). Sie entfällt, wenn der Speisen- und "
            + $"Getränkeumsatz den Schwellenwert von {FmtEuro(MU)} netto erreicht. Anreiz für höheren Verzehr bei gleichzeitiger Absicherung. " + grund;
        res.Add(Vorschlag(6, "Umsatzabhängige Anrechnung der Raummiete", R6, MU, 0, 1, db6, U0 + (ufb < MU ? R6 : 0), t));

        // 7 Individuelle Mischkalkulation (aktueller Stand des Vorgangs)
        double ist = c.N("DB3");
        if (v.N("Mindestumsatz") > ufb) ist += v.N("Mindestumsatz") - ufb;
        t = $"Aktuell erfasste Konditionen: Raummiete {FmtEuro(c.N("UmsatzRaum"))} netto, Mindestumsatz {FmtEuro(v.N("Mindestumsatz"))} netto, Rabatt {FmtPct(v.N("RabattProzent"))}. "
            + $"Ergebnis: {c.S("Bewertung")}. Preisuntergrenze kurzfristig {FmtEuro(c.N("PreisuntergrenzeKurz"))}, "
            + $"langfristig {FmtEuro(c.N("PreisuntergrenzeLang"))} netto.";
        res.Add(Vorschlag(7, "Individuelle Mischkalkulation", c.N("UmsatzRaum"), v.N("Mindestumsatz"), 0, v.I("Anrechnung"), ist, c.N("Umsatz"), t));
        return res;
    }

    /// <summary>Vorschlag für eine No-Show-Pauschale je gemeldeter, aber nicht erschienener Person.
    /// Rückgabe: BetragPPNetto, BetragPPBrutto, Text (Begründung).
    /// Rechnung: (NettoFB / Personen) - ersparter Wareneinsatz (KostenFB / Personen x POL_NOSHOW_ERSPARNIS_PROZENT / 100),
    /// höchstens POL_STORNO_MAX_PROZENT_WARN % des Personenpreises, auf 0,50 abgerundet.</summary>
    public static Row NoShowVorschlag(string vid)
    {
        var v = Agreement.GetVorgang(vid);
        var t = Catalog.Totals(vid);
        double personen = v.N("Personen");
        bool personenbezogen = Catalog.Positions(vid).Any(p => Catalog.KatFB.Contains(p.S("Kategorie")) && p.S("Einheit") == "Person");
        if (personen <= 0 || t.N("NettoFB") <= 0 || !personenbezogen)
            return new Row
            {
                ["BetragPPNetto"] = 0.0, ["BetragPPBrutto"] = 0.0,
                ["Text"] = "Kein Vorschlag möglich: Es sind keine personenbezogenen Speisen- oder Getränkeleistungen bzw. keine Personenzahl erfasst.",
            };
        double ersparnisPct = Db.CfgN("POL_NOSHOW_ERSPARNIS_PROZENT");
        double maxPct = Db.CfgN("POL_STORNO_MAX_PROZENT_WARN");
        double preisPP = t.N("NettoFB") / personen;
        double wePP = t.N("KostenFB") / personen;
        double erspart = wePP * ersparnisPct / 100;
        double betrag = preisPP - erspart;
        double grenze = preisPP * maxPct / 100;
        bool gekappt = betrag > grenze;
        if (gekappt) betrag = grenze;
        betrag = Math.Max(0.0, Math.Floor((betrag + 1e-7) / 0.5) * 0.5);
        double brutto = Round2(betrag * t.N("BruttoFB") / t.N("NettoFB"));
        string text = $"Vorschlag No-Show-Pauschale: {FmtEuro(betrag)} netto ({FmtEuro(brutto)} brutto) je nicht erschienener Person. "
                      + $"Herleitung: Speisen- und Getränkeumsatz je Person {FmtEuro(preisPP)} netto abzüglich ersparter Wareneinsatz "
                      + $"{FmtEuro(erspart)} ({FmtPct(ersparnisPct)} von {FmtEuro(wePP)}); "
                      + (gekappt ? $"begrenzt auf {FmtPct(maxPct)} des Personenpreises; " : $"Obergrenze {FmtPct(maxPct)} des Personenpreises eingehalten; ")
                      + "auf 0,50 € abgerundet. Die Pauschale bildet ersparte Aufwendungen ab; dem Auftraggeber bleibt der Nachweis eines geringeren Schadens vorbehalten.";
        return new Row { ["BetragPPNetto"] = betrag, ["BetragPPBrutto"] = brutto, ["Text"] = text };
    }

    /// <summary>Übernimmt den No-Show-Vorschlag in den Vorgang (NoShowGebuehrPP, netto je Person). Rückgabe: übernommener Betrag.</summary>
    public static double ApplyNoShow(string vid)
    {
        var s = NoShowVorschlag(vid);
        var v = Agreement.GetVorgang(vid);
        v["NoShowGebuehrPP"] = s.N("BetragPPNetto");
        Agreement.SaveVorgang(v);
        Audit.LogEvent("NOSHOW_UEBERNOMMEN", "Vorgang", vid, FmtEuro(s.N("BetragPPNetto")) + " netto je Person");
        return s.N("BetragPPNetto");
    }

    /// <summary>Ergänzende Empfehlungen: Anzahlung, Personalpauschale, Verlängerungsgebühr, Preisuntergrenzen, No-Show-Pauschale.</summary>
    public static Row Empfehlungen(string vid)
    {
        var c = Calculate(vid);
        var t = Catalog.Totals(vid);
        var k = Agreement.KundeOf(vid);
        double q = c.N("ZielQuote") / 100;
        double brutto = t.N("Brutto");
        double anz = Db.CfgN("POL_ANZAHLUNG_STANDARD_PROZENT");
        if (brutto > 0 && (c.N("Wareneinsatz") + c.N("Opportunitaet")) / brutto * 100 > anz)
            anz = RoundUp((c.N("Wareneinsatz") + c.N("Opportunitaet")) / brutto * 100, 5);
        double maxB2c = Db.CfgN("POL_ANZAHLUNG_MAX_B2C");
        if (k.S("Typ") == "B2C" && anz > maxB2c) anz = maxB2c;
        if (anz > 80) anz = 80;
        double verl = 0.0, pers = 0.0;
        if (q < 1 && c.N("Belegung") > 0)
        {
            verl = RoundUp((c.N("ServiceKraefte") * Db.CfgN("KALK_LOHN_SERVICE") + Db.CfgN("KALK_ENERGIE_STUNDE")
                            + Db.CfgN("KALK_SONDEROEFFNUNG_KOSTEN_STD") + c.N("Opportunitaet") / c.N("Belegung")) / (1 - q), 10);
            pers = RoundUp(Db.CfgN("KALK_LOHN_SERVICE") / (1 - q), 1);
        }
        var ns = NoShowVorschlag(vid);
        return new Row
        {
            ["AnzahlungProzent"] = anz,
            ["AnzahlungText"] = $"Empfohlene Anzahlung {FmtPct(anz)} ({FmtEuro(Round2(brutto * anz / 100))}): sichert Wareneinsatz und entgangenes Alternativgeschäft ab; bei Verbrauchern auf {FmtPct(maxB2c)} begrenzt.",
            ["Verlaengerungsstunde"] = verl,
            ["VerlaengerungText"] = $"Verlängerungsgebühr je angefangene Stunde mindestens {FmtEuro(verl)} netto (Personal {c.I("ServiceKraefte")} Kräfte, Energie, Betrieb außerhalb der "
                                    + "Öffnungszeit, anteiliges Alternativgeschäft, Ziel-Deckungsbeitrag).",
            ["PersonalStunde"] = pers,
            ["PersonalText"] = $"Personalpauschale je zusätzlicher Servicekraft und Stunde mindestens {FmtEuro(pers)} netto.",
            ["PreisuntergrenzeKurz"] = c.N("PreisuntergrenzeKurz"),
            ["PreisuntergrenzeLang"] = c.N("PreisuntergrenzeLang"),
            ["UntergrenzeText"] = $"Preisuntergrenze kurzfristig (variable Kosten) {FmtEuro(c.N("PreisuntergrenzeKurz"))} netto; langfristig (inkl. Alternativgeschäft und Risiko) {FmtEuro(c.N("PreisuntergrenzeLang"))} netto.",
            ["NoShowPP"] = ns.N("BetragPPNetto"),
            ["NoShowText"] = ns.S("Text"),
        };
    }

    /// <summary>Übernimmt einen Vorschlag in den Vorgang (Raummiete als individuelle Position, Mindestumsatz, Modell).</summary>
    public static void ApplySuggestion(string vid, Row s)
    {
        var v = Agreement.GetVorgang(vid);
        if (s.I("Modell") == 7) return;
        if (s.I("Machbar") != 1)
            throw new AppError("Dieses Modell ist für den Vorgang nicht empfehlenswert und kann nicht übernommen werden.");
        foreach (var p in Catalog.Positions(vid))
            if (p.S("Kategorie") == "Raummieten") Catalog.RemovePosition(p.I("ID"));
        double ust = Db.CfgN("KALK_UST_STANDARD");
        if (s.N("Raummiete") > 0)
            Catalog.SetIndividuellePosition(vid, "Raummieten", "Raummiete", s.N("Raummiete"), ust);
        if (s.N("PauschalePP") > 0)
            Catalog.SetIndividuellePosition(vid, "Veranstaltungspauschalen", "Veranstaltungspauschale je Person", s.N("PauschalePP"), ust,
                v.N("MindestPersonen") > 0 ? v.N("MindestPersonen") : v.N("Personen"), "Person");
        v["Mindestumsatz"] = s.N("Mindestumsatz");
        v["Anrechnung"] = s.N("Anrechnung");
        v["Abrechnungsmodell"] = s.N("Modell");
        Agreement.SaveVorgang(v);
        Audit.LogEvent("KALKULATION_UEBERNOMMEN", "Vorgang", vid, $"Modell {s.I("Modell")}: {s.S("Titel")}");
    }

    /// <summary>Textdarstellung der internen Kalkulation (nur interner Modus).</summary>
    public static string Report(string vid)
    {
        var c = Calculate(vid);
        var z = new List<string>
        {
            "INTERNE KALKULATION - nicht für den Kunden bestimmt", "",
            "Nettoumsatz gesamt:           " + FmtEuro(c.N("Umsatz")),
            "  davon Speisen/Getränke:     " + FmtEuro(c.N("UmsatzFB")),
            "  davon Raum:                 " + FmtEuro(c.N("UmsatzRaum")),
            "Wareneinsatz/Selbstkosten:   -" + FmtEuro(c.N("Wareneinsatz")),
            "Deckungsbeitrag I:            " + FmtEuro(c.N("DB1")),
            $"Personal ({c.I("ServiceKraefte")} Service, {c.I("KuechenKraefte")} Küche): -{FmtEuro(c.N("Personalkosten"))}",
            "Reinigung:                   -" + FmtEuro(c.N("Reinigung")),
            $"Energie/Betrieb ({FmtNum(c.N("Belegung"), 1)} Std.): -{FmtEuro(c.N("Energie"))}",
            $"Sonderöffnung ({FmtNum(c.N("SonderStunden"), 1)} Std.): -{FmtEuro(c.N("Sonderoeffnung"))}",
            "Deckungsbeitrag II:           " + FmtEuro(c.N("DB2")),
            $"Entgangener Alternativumsatz: {FmtEuro(c.N("Alternativumsatz"))} (Saisonfaktor {FmtNum(c.N("Saisonfaktor"), 2)})",
            "  entgangener DB daraus:     -" + FmtEuro(c.N("Opportunitaet")),
            "Stornorisiko (Erwartungswert): -" + FmtEuro(c.N("Stornorisiko")),
            $"Ergebnis (DB III):            {FmtEuro(c.N("DB3"))} = {FmtPct(c.N("DBQuote"))} vom Umsatz",
            "Ziel-Deckungsbeitrag:         " + FmtPct(c.N("ZielQuote")),
            "Fehlbetrag zum Ziel:          " + FmtEuro(c.N("Fehlbetrag")),
            "Bewertung:                    " + c.S("Bewertung"),
        };
        if (c.B("Warnung")) z.Add("Hinweis: " + c.S("Warnung"));
        return string.Join("\n", z) + "\n";
    }
}
