using System.Globalization;
using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Agreement Engine: Kunden, Vorgänge (digitale Vorgangsakte), Journal, Zahlungen, Kennzahlen.</summary>
public static class Agreement
{
    public static readonly string[] RelevantFelder =
        ("Veranstaltungsart|Vertragstyp|Datum|Beginn|Ende|Personen|MindestPersonen|RaumID|Exklusiv|Serviceform|AufbauAb|AbbauBis|"
         + "Sonderwuensche|Nebenabsprachen|ZahlungszielTage|AnzahlungProzent|AnzahlungFaellig|Mindestumsatz|Anrechnung|RabattProzent|"
         + "Sonderoeffnung|Fremddienstleister|EigeneSpeisen|Musik|Abschlussort|RechnungName|RechnungStrasse|RechnungPLZ|RechnungOrt|"
         + "PersonenCirca|Vegetarier|Veganer|Allergien|Kinder|KinderAlter|HotelBenoetigt|HotelZimmer|HotelNaechte|NoShowGebuehrPP|BegruessungArt|BegruessungText|MenueText|SpeisenHinweis").Split('|');

    /// <summary>Zahl als Text: ganzzahlig ohne Nachkommastellen, sonst deutsches Dezimalformat.</summary>
    public static string NStr(object? x) => Util.NStr(x);

    public static int NewKunde(Row daten)
    {
        var d = new Row(daten);
        if (!d.B("Typ")) d["Typ"] = "B2C";
        d["ID"] = Db.NextId("tblKunden");
        d["AngelegtAm"] = DateTime.Today;
        d["LetzteAktivitaet"] = DateTime.Today;
        Db.Insert("tblKunden", d);
        Audit.LogEvent("KUNDE_ANGELEGT", "Kunde", d.I("ID"), KundenName(d));
        return d.I("ID");
    }

    public static void SaveKunde(Row daten)
    {
        if (!daten.B("ID") || Db.Get("tblKunden", daten["ID"]) == null) throw new AppError("Kunde nicht gefunden");
        var d = new Row(daten);
        d["LetzteAktivitaet"] = DateTime.Today;
        Db.Update("tblKunden", d["ID"], d);
    }

    public static Row GetKunde(int kid) => Db.Get("tblKunden", kid) ?? new Row();

    public static string KundenName(Row k)
    {
        if (k.B("Firma")) return k.S("Firma");
        return (k.S("Vorname") + " " + k.S("Nachname")).Trim();
    }

    public static string KundenAnschrift(Row k)
    {
        string a = k.S("Strasse").Trim();
        string ort = (k.S("PLZ") + " " + k.S("Ort")).Trim();
        if (ort.Length > 0) a = (a.Length > 0 ? a + ", " : "") + ort;
        return a;
    }

    public static string Anrede(Row k)
    {
        if (!k.B("Nachname")) return "Sehr geehrte Damen und Herren";
        string a = k.S("Anrede").ToLowerInvariant();
        if (a == "frau") return "Sehr geehrte Frau " + k.S("Nachname");
        if (a == "herr") return "Sehr geehrter Herr " + k.S("Nachname");
        return "Sehr geehrte Damen und Herren";
    }

    private static string NextVorgangsNr()
    {
        string pre = "V-" + DateTime.Today.Year.ToString(CultureInfo.InvariantCulture) + "-";
        int m = 0;
        foreach (var r in Db.AllRows("tblVorgaenge"))
        {
            string id = r.S("ID");
            if (id.StartsWith(pre, StringComparison.OrdinalIgnoreCase) && int.TryParse(id.Substring(pre.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                m = Math.Max(m, n);
        }
        return pre + (m + 1).ToString(CultureInfo.InvariantCulture).PadLeft(4, '0');
    }

    public static string NewVorgang(int kundeId, string art = "Veranstaltung")
    {
        var k = GetKunde(kundeId);
        string typ = Nz(k.Get("Typ"), "B2C");
        var heute = DateTime.Today;
        var d = new Row
        {
            ["ID"] = NextVorgangsNr(), ["KundeID"] = kundeId, ["Status"] = "Absprache", ["Veranstaltungsart"] = art,
            ["Abschlussort"] = "GESCHAEFTSRAUM", ["Abrechnungsmodell"] = 7, ["ZahlungszielTage"] = Db.CfgN("POL_ZAHLUNGSZIEL_" + typ),
            ["AnzahlungProzent"] = Db.Cfg("POL_ANZAHLUNG_VORBELEGEN") == "1" ? Db.CfgN("POL_ANZAHLUNG_STANDARD_PROZENT") : 0, ["AngebotGueltigBis"] = heute.AddDays((int)Db.CfgN("POL_ANGEBOT_GUELTIG_TAGE")),
            ["AngelegtVon"] = Security.UserName, ["AngelegtAm"] = heute, ["GeaendertAm"] = heute,
        };
        ApplyEventDefaults(d);
        Db.Insert("tblVorgaenge", d);
        Audit.LogEvent("VORGANG_ANGELEGT", "Vorgang", d.S("ID"), art);
        AddJournal(d.S("ID"), "System", "Vorgang angelegt", "Veranstaltungsart: " + art, 0);
        return d.S("ID");
    }

    /// <summary>Setzt Vertragstyp und Serviceform anhand der Veranstaltungsart (dynamische Maske).</summary>
    public static void ApplyEventDefaults(Row d)
    {
        var e = Db.Get("tblEventTypen", d.S("Veranstaltungsart"));
        if (e == null) return;
        d["Vertragstyp"] = e.S("Vertragstyp");
        if (!d.B("Serviceform")) d["Serviceform"] = e.S("Serviceform");
    }

    public static string EventGruppen(string art)
    {
        var e = Db.Get("tblEventTypen", art);
        return e != null ? e.S("Gruppen") : "";
    }

    public static Row GetVorgang(string vid)
    {
        var v = Db.Get("tblVorgaenge", vid);
        if (v == null) throw new AppError($"Vorgang {vid} nicht gefunden");
        return v;
    }

    public static Row KundeOf(string vid)
    {
        var v = Db.Get("tblVorgaenge", vid);
        return v != null ? GetKunde(v.I("KundeID")) : new Row();
    }

    private static string Norm(string feld, object? v)
    {
        char t = Db.FieldType("tblVorgaenge", feld);
        if (t == 'D') return FmtDate(v);
        if (t == 'N')
        {
            double x = ToNum(v);
            return x == 0 ? "" : x.ToString("R", CultureInfo.InvariantCulture);
        }
        string s = Nz(v).Trim();
        return s == "0" ? "" : s;
    }

    /// <summary>Speichert den Vorgang. Liefert die Liste der geänderten vertragsrelevanten Felder (protokolliert in Journal und Audit).</summary>
    public static List<string> SaveVorgang(Row daten)
    {
        var alt = Db.Get("tblVorgaenge", daten.Get("ID"));
        if (alt == null) throw new AppError("Vorgang nicht gefunden");
        var res = new List<string>();
        string txt = "";
        foreach (var kv in daten)
        {
            string? feld = RelevantFelder.FirstOrDefault(f => string.Equals(f, kv.Key, StringComparison.OrdinalIgnoreCase));
            if (feld == null) continue;
            string a = Norm(feld, alt.Get(feld)), b = Norm(feld, kv.Value);
            if (a == b) continue;
            res.Add(feld);
            if (Db.FieldType("tblVorgaenge", feld) == 'N')
            {
                a = a.Length > 0 ? NStr(a) : "";
                b = b.Length > 0 ? NStr(b) : "";
            }
            txt += $"{feld}: »{a}« -> »{b}«\n";
        }
        var d = new Row(daten);
        d["GeaendertAm"] = DateTime.Today;
        Db.Update("tblVorgaenge", d["ID"], d);
        if (res.Count > 0)
        {
            Audit.LogEvent("VORGANG_GEAENDERT", "Vorgang", d.S("ID"), txt);
            if (Contract.LatestContractId(d.S("ID")) > 0)
                AddJournal(d.S("ID"), "Änderung", $"Vertragsrelevante Änderung ({res.Count} Feld/er)", txt, 1);
        }
        return res;
    }

    public static void SetStatus(string vid, string status)
    {
        var v = Db.Get("tblVorgaenge", vid);
        if (v == null || v.S("Status") == status) return;
        Db.Update("tblVorgaenge", vid, new Row { ["Status"] = status });
        Audit.LogEvent("STATUS", "Vorgang", vid, status);
    }

    public static int AddJournal(string vid, string typ, string betreff, string inhalt, int relevant = 0)
    {
        int jid = Db.InsertId("tblJournal", new Row
        {
            ["VorgangID"] = vid, ["Zeit"] = IsoStamp(), ["Typ"] = typ, ["Betreff"] = betreff, ["Inhalt"] = inhalt,
            ["Benutzer"] = Security.UserName, ["Vertragsrelevant"] = relevant,
        });
        if (typ != "System") Audit.LogEvent("JOURNAL", "Vorgang", vid, typ + ": " + betreff);
        return jid;
    }

    // ---------------------------------------------------------------- Stornierung
    public static string StornoStaffel(string? kundentyp) => kundentyp == "B2C" ? Db.Cfg("POL_STORNO_B2C") : Db.Cfg("POL_STORNO_B2B");

    private static List<(int Tage, double Prozent)> Staffel(string? kundentyp)
    {
        var res = new List<(int, double)>();
        foreach (var p in StornoStaffel(kundentyp).Split(';'))
        {
            var q = p.Split(':');
            if (q.Length == 2) res.Add(((int)ToNum(q[0]), ToNum(q[1])));
        }
        return res;
    }

    public static double StornoProzent(string? kundentyp, int tageVorher)
    {
        double pct = 0.0;
        foreach (var (tage, p) in Staffel(kundentyp))
        {
            pct = p;
            if (tageVorher >= tage) return pct;
        }
        return pct;
    }

    public static string StornoStaffelText(string? kundentyp)
    {
        var st = Staffel(kundentyp);
        var zeilen = new List<string>();
        int vor = 0;
        for (int i = 0; i < st.Count; i++)
        {
            var (tage, p) = st[i];
            if (i == 0)
                zeilen.Add($"- bei Zugang der Stornierung bis einschließlich {tage} Tage vor Veranstaltungsbeginn: {FmtPct(p)}");
            else if (tage == 0)
                zeilen.Add($"- bei Zugang ab {vor - 1} Tage vor Veranstaltungsbeginn bis zum Veranstaltungstag: {FmtPct(p)}");
            else
                zeilen.Add($"- bei Zugang {vor - 1} bis {tage} Tage vor Veranstaltungsbeginn: {FmtPct(p)}");
            vor = tage;
        }
        return string.Join("\n", zeilen);
    }

    /// <summary>Erfasst eine Stornierung; liefert den Hinweistext mit der pauschalierten Forderung laut Staffel.</summary>
    public static string Stornieren(string vid, string? grund, object? zugang)
    {
        var v = GetVorgang(vid);
        var k = KundeOf(vid);
        var t = Catalog.Totals(vid);
        DateTime zug = ToDate(zugang) ?? DateTime.Today;
        int tage = 0;
        if (v.D("Datum") is DateTime dt) tage = Math.Max(0, (dt - zug).Days);
        double basis = t.N("Brutto");
        string txt;
        if (Contract.SignedContractId(vid) > 0)
        {
            double pct = StornoProzent(k.S("Typ"), tage);
            txt = $"Stornierung zugegangen am {FmtDate(zug)} ({tage} Tage vor Veranstaltung). Pauschale laut vertraglicher Staffel: {FmtPct(pct)} von {FmtEuro(basis)} = {FmtEuro(Round2(basis * pct / 100))}. "
                  + "Ersparte Aufwendungen/anderweitige Verwendung und Gegenbeweis eines geringeren Schadens beachten.";
        }
        else
        {
            txt = $"Stornierung zugegangen am {FmtDate(zug)}. Es liegt kein unterzeichneter Vertrag vor - Anspruch auf Stornopauschale nicht gesichert.";
        }
        if (!string.IsNullOrEmpty(grund)) txt += "\nGrund: " + grund;
        AddJournal(vid, "Stornierung", "Stornierung erfasst", txt, 1);
        SetStatus(vid, "Storniert");
        return txt;
    }

    // ---------------------------------------------------------------- Zahlungen
    public static int AddZahlung(string vid, string art, double betrag, object? faellig)
    {
        int zid = Db.InsertId("tblZahlungen", new Row { ["VorgangID"] = vid, ["Art"] = art, ["Betrag"] = betrag, ["FaelligAm"] = ToDate(faellig), ["Status"] = "OFFEN" });
        Audit.LogEvent("ZAHLUNG_ANGEFORDERT", "Vorgang", vid, art + " " + FmtEuro(betrag));
        return zid;
    }

    public static void ZahlungErhalten(int zahlungId, object? am)
    {
        var z = Db.Get("tblZahlungen", zahlungId);
        if (z == null) return;
        Db.Update("tblZahlungen", zahlungId, new Row { ["ErhaltenAm"] = ToDate(am), ["Status"] = "ERHALTEN" });
        AddJournal(z.S("VorgangID"), "Zahlung", z.S("Art") + " erhalten", FmtEuro(z.N("Betrag")) + " am " + FmtDate(am), 0);
    }

    // ---------------------------------------------------------------- Kennzahlen (Dashboard)
    private static bool Aktiv(string status) => !InList(status, "Storniert|Durchgeführt");

    /// <summary>Liefert Einträge (VorgangsID, Beschreibung) zu einer Kennzahl.</summary>
    public static List<(string Vid, string Text)> KpiList(string code)
    {
        var res = new List<(string, string)>();
        var heute = DateTime.Today;
        foreach (var v in Db.AllRows("tblVorgaenge"))
        {
            string vid = v.S("ID");
            string st = v.S("Status");
            DateTime? dt = v.D("Datum");
            int tage = dt.HasValue ? (dt.Value - heute).Days : 9999;
            string info = $"{vid}  {FmtDate(dt)}  {v.S("Veranstaltungsart")}  {KundenName(GetKunde(v.I("KundeID")))}  [{st}]";
            bool offen = InList(st, "Angebot|Vertragsentwurf|Freigegeben|Versendet");
            switch (code)
            {
                case "OFFENE_ABSPRACHEN":
                    if (st == "Absprache") res.Add((vid, info));
                    break;
                case "UNBESTAETIGT":
                    if (offen && tage >= 0) res.Add((vid, info));
                    break;
                case "UNTERSCHRIFT_OFFEN":
                    if (InList(st, "Freigegeben|Versendet")) res.Add((vid, info));
                    break;
                case "ANSTEHEND":
                    if (st == "Unterzeichnet" && tage >= 0 && tage <= 30) res.Add((vid, info));
                    break;
                case "ANGEBOT_LAEUFT_AB":
                    if (offen && v.D("AngebotGueltigBis") is DateTime g && (g - heute).Days <= 7) res.Add((vid, info));
                    break;
                case "RECHT_WARNUNG":
                {
                    int cid = Contract.LatestContractId(vid);
                    if (Aktiv(st) && cid > 0)
                    {
                        string w = LegalCheck.WorstLevel(cid);
                        if (w == "ROT" || w == "ORANGE") res.Add((vid, info + "  Prüfergebnis: " + w));
                    }
                    break;
                }
                case "UNRENTABEL":
                    if (Aktiv(st) && Catalog.Positions(vid).Count > 0)
                    {
                        var c = Pricing.Calculate(vid);
                        if (c.S("Bewertung") != "RENTABEL") res.Add((vid, info + $"  DB {FmtPct(c.N("DBQuote"))} ({c.S("Bewertung")})"));
                    }
                    break;
                case "UMSATZ":
                    if (Aktiv(st) && tage >= 0 && tage < 9999) res.Add((vid, info + "  " + FmtEuro(Catalog.Totals(vid).N("Netto")) + " netto"));
                    break;
                case "RISIKO":
                    if (Aktiv(st) && st != "Unterzeichnet" && tage >= 0 && tage <= 30)
                        res.Add((vid, info + $"  Veranstaltung in {tage} Tagen ohne unterzeichneten Vertrag"));
                    break;
            }
        }
        if (code == "ANZAHLUNG_OFFEN" || code == "RISIKO")
        {
            foreach (var z in Db.Find("tblZahlungen", new Row { ["Status"] = "OFFEN" }))
            {
                string info = $"{z.S("VorgangID")}  {z.S("Art")} {FmtEuro(z.N("Betrag"))}  fällig {FmtDate(z.D("FaelligAm"))}";
                if (code == "ANZAHLUNG_OFFEN") res.Add((z.S("VorgangID"), info));
                else if (z.D("FaelligAm") is DateTime f && f < heute) res.Add((z.S("VorgangID"), info + "  ÜBERFÄLLIG"));
            }
        }
        if (code == "RECHT_WARNUNG")
        {
            int n = LegalKb.CountOutdated();
            if (n > 0) res.Add(("", $"{n} Rechtsgrundlage(n) nicht verifiziert oder Prüfung veraltet (Rechtsdatenbank öffnen)"));
        }
        return res;
    }

    public static double ErwarteterUmsatz()
    {
        double s = 0.0;
        var heute = DateTime.Today;
        foreach (var v in Db.AllRows("tblVorgaenge"))
            if (Aktiv(v.S("Status")) && v.D("Datum") is DateTime d && d >= heute)
                s += Catalog.Totals(v.S("ID")).N("Netto");
        return s;
    }

    /// <summary>Löschkonzept: anonymisiert Kunden, deren letzte Aktivität/Veranstaltung länger als die Aufbewahrungsfrist zurückliegt.</summary>
    public static int AnonymisiereAbgelaufene(bool ausfuehren)
    {
        Security.Require("LOESCHEN");
        var heute = DateTime.Today;
        int jahre = (int)Db.CfgN("POL_AUFBEWAHRUNG_JAHRE");
        DateTime grenze = heute.AddYears(-jahre);
        int n = 0;
        foreach (var k in Db.AllRows("tblKunden"))
        {
            if (k.N("Anonymisiert") == 1) continue;
            DateTime juengstes = k.D("LetzteAktivitaet") ?? DateTime.MinValue;
            foreach (var v in Db.Find("tblVorgaenge", new Row { ["KundeID"] = k["ID"] }))
                if (v.D("Datum") is DateTime d && d > juengstes) juengstes = d;
            if (juengstes < grenze)
            {
                n++;
                if (ausfuehren)
                {
                    var d = new Row();
                    foreach (var f in "Firma|Vorname|Vertreter|Strasse|PLZ|Ort|Email|Telefon|UStID".Split('|')) d[f] = "";
                    d["Nachname"] = "[anonymisiert]";
                    d["Anonymisiert"] = 1;
                    Db.Update("tblKunden", k["ID"], d);
                    Audit.LogEvent("KUNDE_ANONYMISIERT", "Kunde", k.I("ID"), "Aufbewahrungsfrist abgelaufen");
                }
            }
        }
        return n;
    }
}
