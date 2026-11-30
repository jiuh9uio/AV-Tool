using System.Globalization;
using System.Text.RegularExpressions;
using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Contract Engine: erzeugt Verträge deterministisch aus Absprachen, Leistungen und der versionierten Klauselbibliothek.
///
/// Es werden ausschließlich hinterlegte Textbausteine kombiniert und mit Daten des Vorgangs befüllt - keine frei
/// generierten Formulierungen. Unterzeichnete Versionen sind gesperrt (zusätzlich durch Datenbank-Trigger);
/// Änderungen erfolgen als versionierter Nachtrag.</summary>
public static class Contract
{
    public const string Fehlt = "[ANGABE FEHLT: ";

    /// <summary>Gleichbedeutend mit <see cref="Fehlt"/> (Schreibweise der Vorlage).</summary>
    public const string FEHLT = Fehlt;

    private static string N(object? x) => Util.NStr(x);

    private static string Betrag(double netto, double brutto, string typ)
        => typ == "B2C" ? FmtEuro(brutto) + " inkl. USt" : FmtEuro(netto) + " zzgl. gesetzlicher USt";

    private static void Put(Row ctx, string name, object? wert, bool pflicht = false, string ersatz = "")
    {
        string w = Nz(wert);
        if (w.Trim().Length == 0) w = pflicht ? Fehlt + name + "]" : ersatz;
        ctx["P_" + name] = w;
    }

    /// <summary>Kontext eines Vorgangs: Variablen für Klausel- und Regelbedingungen (ohne Präfix) und Platzhalterwerte (Präfix P_).</summary>
    public static Row BuildContext(string vid)
    {
        var ctx = new Row();
        var v = Agreement.GetVorgang(vid);
        var k = Agreement.KundeOf(vid);
        var t = Catalog.Totals(vid);
        string typ = Nz(k.Get("Typ"), "B2C");
        double ust = Db.CfgN("KALK_UST_STANDARD");
        double raumN = t.N("NettoRaum"), raumB = t.N("BruttoRaum");
        double mu = v.N("Mindestumsatz");
        DateTime? datum = v.D("Datum");
        int tage = datum.HasValue ? (datum.Value - DateTime.Today).Days : 0;

        // ---- Variablen für Bedingungen
        ctx["KUNDENTYP"] = typ;
        ctx["KAUFMANN"] = (typ == "OEFF" || (typ == "B2B" && k.N("Kaufmann") == 1)) ? 1 : 0;
        ctx["ART"] = v.S("Veranstaltungsart");
        ctx["EXKLUSIV"] = v.I("Exklusiv");
        ctx["PERSONEN"] = v.N("Personen");
        ctx["MINDESTPERSONEN"] = v.N("MindestPersonen");
        ctx["MINDESTUMSATZ"] = mu;
        ctx["RAUMMIETE"] = raumN;
        ctx["PAUSCHALE_PP"] = t.N("PauschalePPNetto");
        ctx["ANZAHLUNG"] = v.N("AnzahlungProzent");
        ctx["SONDEROEFFNUNG"] = (v.N("Sonderoeffnung") == 1 || t.N("NettoSonder") > 0) ? 1 : 0;
        ctx["FREMDDIENSTLEISTER"] = (v.N("Fremddienstleister") == 1 || Catalog.HasKategorie(vid, "Fremdleistungen")) ? 1 : 0;
        ctx["EIGENE_SPEISEN"] = v.I("EigeneSpeisen");
        ctx["MUSIK"] = v.I("Musik");
        ctx["ABSCHLUSSORT"] = Nz(v.S("Abschlussort"), "GESCHAEFTSRAUM");
        ctx["ANRECHNUNG"] = v.I("Anrechnung");
        ctx["NEBENABSPRACHEN"] = v.S("Nebenabsprachen").Trim().Length > 0 ? 1 : 0;
        ctx["MODELL"] = v.I("Abrechnungsmodell");
        ctx["TAGE_BIS_EVENT"] = tage;
        ctx["BRUTTO"] = t.N("Brutto");
        ctx["NETTO"] = t.N("Netto");
        // Standardfragen der Absprache
        string allergien = v.S("Allergien").Trim();
        double veg = v.N("Vegetarier"), vegan = v.N("Veganer"), kinder = v.N("Kinder"), noshow = v.N("NoShowGebuehrPP");
        // Für Regel- und Klauselbedingungen zählt das kleine Menü als Menü.
        ctx["SERVICEFORM"] = v.S("Serviceform") == Catalog.SfKleinesMenue ? "Menü" : v.S("Serviceform");
        ctx["VEGETARIER"] = veg;
        ctx["VEGANER"] = vegan;
        ctx["KINDER"] = kinder;
        ctx["ALLERGIEN"] = allergien.Length > 0 ? 1 : 0;
        ctx["ERNAEHRUNG"] = (veg > 0 || vegan > 0 || allergien.Length > 0) ? 1 : 0;
        ctx["HOTEL"] = v.N("HotelBenoetigt") == 1 ? 1 : 0;
        ctx["HOTELZIMMER"] = v.N("HotelZimmer");
        ctx["NOSHOW"] = noshow;
        ctx["WOCHENTAG"] = datum.HasValue ? WochentagNr(datum.Value) : 0;
        ctx["MONAT"] = datum.HasValue ? datum.Value.Month : 0;
        ctx["DAUER"] = DauerStd(v.S("Beginn"), v.S("Ende"));
        ctx["ANZAHL_GAENGE"] = Catalog.AnzahlGaenge(vid);
        ctx["PERSONEN_CIRCA"] = v.N("PersonenCirca") == 1 ? 1 : 0;

        // ---- Platzhalter
        Put(ctx, "FIRMA_NAME", Db.Cfg("FIRMA_NAME"), true);
        Put(ctx, "FIRMA_ANSCHRIFT", Db.Cfg("FIRMA_ANSCHRIFT"), true);
        Put(ctx, "FIRMA_VERTRETER", Db.Cfg("FIRMA_VERTRETER"), true);
        Put(ctx, "FIRMA_EMAIL", Db.Cfg("FIRMA_EMAIL"), true);
        Put(ctx, "GERICHTSSTAND_ORT", Db.Cfg("GERICHTSSTAND_ORT"), true);
        Put(ctx, "KUNDE_NAME", Agreement.KundenName(k), true);
        Put(ctx, "KUNDE_ANSCHRIFT", Agreement.KundenAnschrift(k), true);
        Put(ctx, "KUNDE_VERTRETER", k.S("Vertreter"), typ != "B2C");
        string rechn = v.S("RechnungName").Trim();
        if (rechn.Length > 0)
            rechn = rechn + ", " + v.S("RechnungStrasse") + ", " + (v.S("RechnungPLZ") + " " + v.S("RechnungOrt")).Trim();
        else
            rechn = Agreement.KundenName(k) + ", " + Agreement.KundenAnschrift(k);
        Put(ctx, "RECHNUNGSANSCHRIFT", rechn, true);
        Put(ctx, "ANSPRECHPARTNER", Nz(v.S("Ansprechpartner"), (k.S("Vorname") + " " + k.S("Nachname")).Trim()), true);
        Put(ctx, "VORGANGSNR", vid, true);
        Put(ctx, "VERTRAGSTYP", v.S("Vertragstyp"), false, "Veranstaltungsvertrag");
        Put(ctx, "VERANSTALTUNGSART", v.S("Veranstaltungsart"), true);
        string s = FmtDate(datum);
        if (s.Length > 0) s = Wochentag(datum!.Value) + ", " + s;
        Put(ctx, "DATUM", s, true);
        Put(ctx, "BEGINN", v.S("Beginn"), true);
        Put(ctx, "ENDE", v.S("Ende"), true);
        Put(ctx, "AUFBAU_AB", Nz(v.S("AufbauAb"), v.S("Beginn")), true);
        Put(ctx, "ABBAU_BIS", Nz(v.S("AbbauBis"), v.S("Ende")), true);
        Row? raum = v.B("RaumID") ? Db.Get("tblRaeume", v["RaumID"]) : null;
        Put(ctx, "RAUM", raum != null ? raum.S("Name") : "", true);
        Put(ctx, "PERSONEN", v.N("Personen") > 0 ? N(v.N("Personen")) : "", true);
        Put(ctx, "MINDESTPERSONEN", v.N("MindestPersonen") > 0 ? N(v.N("MindestPersonen")) : "", true);
        Put(ctx, "MELDEFRIST_TAGE", Db.Cfg("POL_MELDEFRIST_TAGE"), true);
        Put(ctx, "TOLERANZ_PROZENT", Db.Cfg("POL_TOLERANZ_PROZENT"), true);
        Put(ctx, "SERVICEFORM", Catalog.SpeisenText(v), false, "nach Absprache");
        Put(ctx, "RAUMMIETE", raumN > 0 ? Betrag(raumN, raumB, typ) : "", true);
        Put(ctx, "MINDESTUMSATZ", mu > 0 ? Betrag(mu, Round2(mu * (1 + ust / 100)), typ) : "", true);
        Put(ctx, "PAUSCHALE_PP", t.N("PauschalePPNetto") > 0 ? Betrag(t.N("PauschalePPNetto"), t.N("PauschalePPBrutto"), typ) : "", true);
        if (typ == "B2C")
            Put(ctx, "GESAMTPREIS", t.N("Brutto") > 0 ? FmtEuro(t.N("Brutto")) + " inkl. USt" : "", true);
        else
            Put(ctx, "GESAMTPREIS", t.N("Netto") > 0 ? $"{FmtEuro(t.N("Netto"))} zzgl. gesetzlicher USt ({FmtEuro(t.N("Brutto"))} brutto)" : "", true);
        double anzB = Round2(t.N("Brutto") * v.N("AnzahlungProzent") / 100);
        ctx["ANZAHLUNG_BETRAG_NUM"] = anzB;
        Put(ctx, "ANZAHLUNG_PROZENT", v.N("AnzahlungProzent") > 0 ? FmtNum(v.N("AnzahlungProzent"), 0) : "", true);
        Put(ctx, "ANZAHLUNG_BETRAG", anzB > 0 ? FmtEuro(anzB) + " (einschließlich Umsatzsteuer)" : "", true);
        Put(ctx, "ANZAHLUNG_FAELLIG", FmtDate(v.D("AnzahlungFaellig")), true);
        Put(ctx, "ZAHLUNGSZIEL_TAGE", v.N("ZahlungszielTage") > 0 ? N(v.N("ZahlungszielTage")) : "", true);
        Put(ctx, "STORNO_STAFFEL", Agreement.StornoStaffelText(typ), true);
        double verl = 0.0;
        foreach (var r in Catalog.CatalogRows("Verlängerungsstunden"))
            if (verl == 0) verl = r.N("NettoVK");
        Put(ctx, "VERLAENGERUNG_PREIS", verl > 0 ? Betrag(verl, Round2(verl * (1 + ust / 100)), typ) : "", true);
        Put(ctx, "VERLAENGERUNG_BIS", Db.Cfg("POL_VERLAENGERUNG_BIS"), true);
        if (t.N("NettoSonder") > 0)
        {
            Put(ctx, "SONDEROEFFNUNG_ZUSCHLAG", Betrag(t.N("NettoSonder"), Round2(t.N("NettoSonder") * (1 + ust / 100)), typ));
        }
        else
        {
            double ss = Db.CfgN("POL_SONDEROEFFNUNG_ZUSCHLAG_STUNDE");
            Put(ctx, "SONDEROEFFNUNG_ZUSCHLAG",
                ss > 0 ? Betrag(ss, Round2(ss * (1 + ust / 100)), typ) + " je angefangene Stunde außerhalb der regulären Öffnungszeit" : "", true);
        }
        double kork = Db.CfgN("POL_KORKGELD");
        Put(ctx, "KORKGELD", kork > 0 ? Betrag(Round2(kork / (1 + ust / 100)), kork, typ) + " je Flasche (0,75 l)" : "", true);
        Put(ctx, "NEBENABSPRACHEN", v.S("Nebenabsprachen").Trim(), true);
        s = v.S("Sonderwuensche").Trim();
        foreach (var (feld, titel) in new[] { ("Dekoration", "Dekoration"), ("Technik", "Technik"), ("Personalbedarf", "Personal") })
        {
            string w = v.S(feld).Trim();
            if (w.Length > 0) s += (s.Length > 0 ? "; " : "") + titel + ": " + w;
        }
        string begr = Catalog.BegruessungText(v);
        if (begr.Length > 0) s += (s.Length > 0 ? "; " : "") + begr;
        Put(ctx, "SONDERWUENSCHE", s, false, "keine");
        Put(ctx, "ANGEBOT_GUELTIG_BIS", FmtDate(v.D("AngebotGueltigBis")), true);

        // ---- Platzhalter zu den Standardfragen
        var kost = new List<string>();
        if (veg > 0) kost.Add(N(veg) + " vegetarische");
        if (vegan > 0) kost.Add(N(vegan) + " vegane");
        string ern = kost.Count > 0 ? string.Join(", ", kost) + " Person(en)" : "";
        if (allergien.Length > 0) ern += (ern.Length > 0 ? "; " : "") + "Allergien/Unverträglichkeiten: " + allergien.TrimEnd('.');
        Put(ctx, "ERNAEHRUNG", ern, true);
        string kt = "";
        if (kinder > 0)
        {
            kt = N(kinder) + (Math.Abs(kinder - 1) < 1e-9 ? " Kind" : " Kinder");
            string alter = v.S("KinderAlter").Trim().TrimEnd('.');
            if (alter.Length > 0) kt += " (Alter: " + alter + ")";
        }
        Put(ctx, "KINDER", kt, true);
        Put(ctx, "KINDER_REGEL", Db.Cfg("POL_KINDER_REGEL").Trim().TrimEnd('.'), true);
        string ht = "";
        double zimmer = v.N("HotelZimmer"), naechte = v.N("HotelNaechte");
        if (zimmer > 0)
        {
            ht = N(zimmer) + " Zimmer";
            if (naechte > 0) ht += " für " + N(naechte) + (Math.Abs(naechte - 1) < 1e-9 ? " Nacht" : " Nächte");
        }
        Put(ctx, "HOTEL", ht, true);
        Put(ctx, "HOTEL_ABRUFFRIST_TAGE", Nz(Db.Cfg("POL_HOTEL_ABRUFFRIST_TAGE").Trim(), "28"), true);
        double faktor = t.N("NettoFB") > 0 ? t.N("BruttoFB") / t.N("NettoFB") : 1 + ust / 100;
        Put(ctx, "NOSHOW_GEBUEHR", noshow > 0 ? Betrag(noshow, Round2(noshow * faktor), typ) + " je Person" : "", true);
        return ctx;
    }

    private static string CtxStr(object? v)
    {
        if (v is double d)
            return Math.Abs(d - Math.Round(d)) < 1e-9 ? ((long)Math.Round(d)).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture);
        return Str(v);
    }

    /// <summary>Wertet eine Bedingung aus: 'VAR op WERT' mit ; als UND, bei = Alternativen mit |.</summary>
    public static bool EvalCond(string? cond, Row ctx)
    {
        if (Nz(cond).Trim().Length == 0) return true;
        foreach (var p0 in cond!.Split(';'))
        {
            string p = p0.Trim();
            if (p.Length == 0) continue;
            var m = Regex.Match(p, @"^(.*?)(>=|<=|<>|>|<|=)(.*)$");
            if (!m.Success) return false;
            string lhs = m.Groups[1].Value.Trim(), op = m.Groups[2].Value, rhs = m.Groups[3].Value.Trim();
            object? ist = ctx.TryGetValue(lhs, out var w) ? w : "";
            bool ok = op switch
            {
                "=" => InList(CtxStr(ist), rhs),
                "<>" => !InList(CtxStr(ist), rhs),
                ">" => ToNum(ist) > ToNum(rhs),
                "<" => ToNum(ist) < ToNum(rhs),
                ">=" => ToNum(ist) >= ToNum(rhs),
                _ => ToNum(ist) <= ToNum(rhs),
            };
            if (!ok) return false;
        }
        return true;
    }

    public static string FillText(string text, Row ctx)
        => Regex.Replace(text, @"\{\{(.*?)\}\}", m =>
        {
            string key = "P_" + m.Groups[1].Value;
            return ctx.TryGetValue(key, out var w) ? Str(w) : m.Value;
        });

    private static bool ZielgruppeOk(string zg, string typ)
    {
        zg = Nz(zg).ToUpperInvariant();
        if (zg is "" or "ALLE") return true;
        if (zg == "B2C") return typ == "B2C";
        if (zg == "B2B") return typ != "B2C";
        return zg == typ;
    }

    /// <summary>Regelungen, die der Betrieb nicht eingerichtet hat (keine Stornostaffel, keine Verlängerungsstunden, kein Korkgeld),
    /// werden weggelassen statt mit fehlenden Angaben in den Vertrag zu geraten. Es gilt dann die gesetzliche Regelung.</summary>
    private static bool NichtEingerichtet(string key, Row ctx)
    {
        bool fehlt(string platzhalter) => ctx.S("P_" + platzhalter).StartsWith(Fehlt);
        return key switch
        {
            "STORNO_B2C" or "STORNO_B2B" => fehlt("STORNO_STAFFEL"),
            "VERLAENGERUNG" => !Setup.Hat("STUNDEN") || fehlt("VERLAENGERUNG_PREIS"),
            "MITGEBRACHTES" => fehlt("KORKGELD") && ctx.N("EIGENE_SPEISEN") != 1,
            _ => false,
        };
    }

    /// <summary>Klauseln der Bibliothek, die für den Kontext anzuwenden sind (sortiert).</summary>
    public static List<Row> SelectClauses(Row ctx)
    {
        var res = new List<Row>();
        foreach (var r in Db.AllRows("tblKlauseln", "ID"))
        {
            if (r.N("Aktiv") != 1 || !ZielgruppeOk(r.S("Zielgruppe"), ctx.S("KUNDENTYP"))) continue;
            if (!EvalCond(r.S("Bedingung"), ctx)) continue;
            if (r.B("Ausschluss") && EvalCond(r.S("Ausschluss"), ctx)) continue;
            if (NichtEingerichtet(r.S("KlauselKey"), ctx)) continue;
            res.Add(r);
        }
        return res.OrderBy(r => r.N("Sort")).ToList();
    }

    private static string Leistungsverzeichnis(string vid, string typ)
    {
        var v = Agreement.GetVorgang(vid);
        double f = 1 - v.N("RabattProzent") / 100;
        bool b2c = typ == "B2C";
        var z = new List<string>
        {
            string.Join("\t", "Leistung", "Menge", "Einheit", b2c ? "Einzelpreis inkl. USt" : "Einzelpreis netto", b2c ? "Gesamt inkl. USt" : "Gesamt netto"),
        };
        foreach (var p in Catalog.Positions(vid))
        {
            double u = p.N("UStSatz");
            double einzel = p.N("EinzelNetto") * f;
            double zeile = Round2(p.N("Menge") * einzel);
            if (b2c)
            {
                einzel = einzel * (1 + u / 100);
                zeile = zeile + Round2(zeile * u / 100);
            }
            string bez = p.S("Bezeichnung") + (p.B("Hinweis") ? " - " + p.S("Hinweis") : "");
            double menge = p.N("Menge");
            z.Add(string.Join("\t", bez, FmtNum(menge, menge == Math.Truncate(menge) ? 0 : 1), p.S("Einheit"), FmtEuro(einzel), FmtEuro(zeile)));
        }
        var t = Catalog.Totals(vid);
        if (v.N("RabattProzent") > 0)
            z.Add("In den Preisen berücksichtigter Nachlass: " + FmtPct(v.N("RabattProzent")) + "\t\t\t\t");
        z.Add("Summe netto\t\t\t\t" + FmtEuro(t.N("Netto")));
        z.Add("Umsatzsteuer\t\t\t\t" + FmtEuro(t.N("USt")));
        z.Add("Voraussichtliche Gesamtvergütung (brutto)\t\t\t\t" + FmtEuro(t.N("Brutto")));
        return string.Join("\n", z);
    }

    /// <summary>Erzeugt den vollständigen Vertragsinhalt (ohne zu speichern): ein Datensatz je Klausel.</summary>
    public static List<Row> GenerateVirtual(string vid)
    {
        var res = new List<Row>();
        var ctx = BuildContext(vid);
        int nr = 0;
        foreach (var r in SelectClauses(ctx))
        {
            nr++;
            string text = r.S("Text");
            if (ctx.S("KUNDENTYP") == "B2C" && ctx.S("P_KUNDE_VERTRETER").Length == 0)
                text = text.Replace(", vertreten durch {{KUNDE_VERTRETER}}", "");
            res.Add(new Row
            {
                ["Nr"] = nr, ["KlauselKey"] = r.S("KlauselKey"), ["KlauselVersion"] = r.I("Version"), ["Thema"] = r.S("Thema"), ["Titel"] = r.S("Titel"),
                ["Text"] = FillText(text, ctx), ["Individuell"] = r.S("Thema") == "Individuelle Nebenabsprachen" ? 1 : 0,
                ["Rechtsgrundlagen"] = r.S("Rechtsgrundlagen"),
            });
        }
        res.Add(new Row
        {
            ["Nr"] = 900, ["KlauselKey"] = "ANLAGE_1", ["KlauselVersion"] = 0, ["Thema"] = "Anlage", ["Titel"] = "Anlage 1 - Leistungsverzeichnis",
            ["Text"] = Leistungsverzeichnis(vid, ctx.S("KUNDENTYP")), ["Individuell"] = 0, ["Rechtsgrundlagen"] = "",
        });
        return res;
    }

    private static string ClauseAsText(Row d)
    {
        if (d.S("KlauselKey") == "ANLAGE_1") return d.S("Titel") + "\n" + d.S("Text").Replace("\t", "   ");
        return $"§ {d.I("Nr")} {d.S("Titel")}\n{d.S("Text")}";
    }

    public static string VirtualText(string vid)
    {
        var v = Agreement.GetVorgang(vid);
        string s = Nz(v.S("Vertragstyp"), "Veranstaltungsvertrag").ToUpperInvariant() + "\nVorgangsnummer " + vid + "\n";
        foreach (var d in GenerateVirtual(vid)) s += "\n" + ClauseAsText(d) + "\n";
        return s;
    }

    // ---------------------------------------------------------------- Versionen
    public static int LatestContractId(string vid)
        => (int)ToNum(Db.Scalar("SELECT ID FROM tblVertraege WHERE VorgangID = ? ORDER BY Version DESC LIMIT 1", vid));

    /// <summary>Jüngste unterzeichnete (gesperrte) Version; 0 wenn keine.</summary>
    public static int SignedContractId(string vid)
        => (int)ToNum(Db.Scalar("SELECT ID FROM tblVertraege WHERE VorgangID = ? AND Gesperrt = 1 ORDER BY Version DESC LIMIT 1", vid));

    public static Row GetContract(int cid)
    {
        var c = Db.Get("tblVertraege", cid);
        if (c == null) throw new AppError($"Vertragsversion {cid} nicht gefunden");
        return c;
    }

    public static bool IsLocked(int cid) => GetContract(cid).N("Gesperrt") == 1;

    public static void AssertEditable(int cid)
    {
        if (IsLocked(cid))
            throw new AppError("Diese Vertragsversion ist unterzeichnet und gesperrt. Änderungen sind nur über einen Nachtrag möglich.");
    }

    /// <summary>Gespeicherte Klauseln einer Version, sortiert nach Nr.</summary>
    public static List<Row> StoredClauses(int cid) => Db.Find("tblVertragsklauseln", new Row { ["VertragID"] = cid }, "Nr, ID");

    private static Row? FindByKey(List<Row> col, string key) => col.FirstOrDefault(d => d.S("KlauselKey") == key);

    /// <summary>Unterschiede zwischen zwei Klauselmengen: Datensätze (Art, KlauselKey, Titel, Alt, Neu).</summary>
    public static List<Row> DiffClauses(List<Row> alt, List<Row> neu)
    {
        var res = new List<Row>();
        foreach (var d in neu)
        {
            var o = FindByKey(alt, d.S("KlauselKey"));
            if (o == null)
                res.Add(new Row { ["Art"] = "NEU", ["KlauselKey"] = d.S("KlauselKey"), ["Titel"] = d.S("Titel"), ["Alt"] = "", ["Neu"] = d.S("Text") });
            else if (o.S("Text") != d.S("Text"))
                res.Add(new Row { ["Art"] = "GEAENDERT", ["KlauselKey"] = d.S("KlauselKey"), ["Titel"] = d.S("Titel"), ["Alt"] = o.S("Text"), ["Neu"] = d.S("Text") });
        }
        foreach (var d in alt)
            if (FindByKey(neu, d.S("KlauselKey")) == null)
                res.Add(new Row { ["Art"] = "ENTFALLEN", ["KlauselKey"] = d.S("KlauselKey"), ["Titel"] = d.S("Titel"), ["Alt"] = d.S("Text"), ["Neu"] = "" });
        return res;
    }

    public static List<Row> DiffVersions(int cidAlt, int cidNeu) => DiffClauses(StoredClauses(cidAlt), StoredClauses(cidNeu));

    public static string DiffAsText(List<Row> diff)
    {
        if (diff.Count == 0) return "Keine inhaltlichen Unterschiede.";
        string s = "";
        foreach (var d in diff)
        {
            if (d.S("Art") == "NEU")
                s += "NEU AUFGENOMMEN: " + d.S("Titel") + "\n" + d.S("Neu").Replace("\t", "   ") + "\n\n";
            else if (d.S("Art") == "ENTFALLEN")
                s += "ENTFALLEN: " + d.S("Titel") + "\n\n";
            else
                s += "GEÄNDERT: " + d.S("Titel") + "\n--- bisher:\n" + d.S("Alt").Replace("\t", "   ") + "\n+++ neu:\n"
                     + d.S("Neu").Replace("\t", "   ") + "\n\n";
        }
        return s;
    }

    /// <summary>Welche Vertragsbestandteile müssen nach Änderungen der Absprache angepasst werden?</summary>
    public static List<Row> ChangeImpact(string vid)
    {
        int cid = LatestContractId(vid);
        if (cid == 0) return new List<Row>();
        return DiffClauses(StoredClauses(cid), GenerateVirtual(vid));
    }

    public static string ChangeImpactText(string vid)
        => string.Concat(ChangeImpact(vid).Select(d => $"- {d.S("Titel")} ({d.S("Art").ToLowerInvariant()})\n"));

    /// <summary>Volltext einer gespeicherten Version (bei Nachträgen: nur die Änderungen gegenüber der Basis).</summary>
    public static string ContractText(int cid)
    {
        var c = GetContract(cid);
        var v = Agreement.GetVorgang(c.S("VorgangID"));
        string s;
        if (c.S("Art") == "Nachtrag")
        {
            var basis = GetContract(c.I("BasisVertragID"));
            string am = basis.S("AbgeschlossenAm");
            if (am.Length > 10) am = am.Substring(0, 10);
            s = $"NACHTRAG (VERSION {c.I("Version")}) ZUM {Nz(v.S("Vertragstyp"), "Vertrag").ToUpperInvariant()}\nVorgangsnummer {c.S("VorgangID")}\n\n"
                + "Die Parteien ändern den unter der vorgenannten Vorgangsnummer geschlossenen "
                + $"Vertrag in der Fassung der Version {basis.I("Version")} (unterzeichnet am {am}) wie folgt:\n";
            int n = 0;
            foreach (var d in DiffVersions(c.I("BasisVertragID"), cid))
            {
                n++;
                if (d.S("Art") == "NEU")
                    s += $"\n{n}. Die Regelung »{d.S("Titel")}« wird neu aufgenommen:\n{d.S("Neu").Replace("\t", "   ")}\n";
                else if (d.S("Art") == "ENTFALLEN")
                    s += $"\n{n}. Die Regelung »{d.S("Titel")}« entfällt.\n";
                else
                    s += $"\n{n}. Die Regelung »{d.S("Titel")}« wird wie folgt neu gefasst:\n{d.S("Neu").Replace("\t", "   ")}\n";
            }
            s += $"\n{n + 1}. Im Übrigen bleibt der Vertrag unverändert bestehen. Dieser Nachtrag wird mit Unterzeichnung durch beide Parteien wirksam.\n";
            return s;
        }
        s = Nz(v.S("Vertragstyp"), "Veranstaltungsvertrag").ToUpperInvariant() + $"\nVorgangsnummer {c.S("VorgangID")} - Version {c.I("Version")}\n";
        foreach (var d in StoredClauses(cid)) s += "\n" + ClauseAsText(d) + "\n";
        return s;
    }

    /// <summary>Erstellt eine neue Vertragsversion (Entwurf) bzw. - nach Unterzeichnung - einen Nachtrag. Liefert die ID.
    /// Ist der Inhalt gegenüber der jüngsten Version unverändert, wird diese zurückgegeben.</summary>
    public static int CreateDraft(string vid)
    {
        Security.Require("VERTRAG_ERSTELLEN");
        var neu = GenerateVirtual(vid);
        int latest = LatestContractId(vid);
        int signed = SignedContractId(vid);
        int version = 0;
        if (latest > 0)
        {
            if (DiffClauses(StoredClauses(latest), neu).Count == 0)
            {
                if (signed == latest)
                    throw new AppError("Keine vertragsrelevante Änderung gegenüber dem unterzeichneten Vertrag - ein Nachtrag ist nicht erforderlich.");
                return latest;
            }
            version = GetContract(latest).I("Version");
        }
        var k = Agreement.KundeOf(vid);
        string art = signed > 0 ? "Nachtrag" : "Vertrag";
        int cid = Db.InsertId("tblVertraege", new Row
        {
            ["VorgangID"] = vid, ["Version"] = version + 1, ["Art"] = art, ["Status"] = "Entwurf", ["ErstelltAm"] = DateTime.Today,
            ["ErstelltVon"] = Security.UserName, ["Gesperrt"] = 0, ["Bestaetigt"] = 0, ["BasisVertragID"] = signed,
            ["Kundentyp"] = Nz(k.Get("Typ"), "B2C"), ["Signaturart"] = Db.Cfg("SIGNATUR_STUFE"),
        });
        foreach (var d in neu)
            Db.Insert("tblVertragsklauseln", new Row
            {
                ["VertragID"] = cid, ["Nr"] = d["Nr"], ["KlauselKey"] = d["KlauselKey"], ["KlauselVersion"] = d["KlauselVersion"],
                ["Thema"] = d["Thema"], ["Titel"] = d["Titel"], ["Text"] = d["Text"], ["Individuell"] = d["Individuell"],
                ["Rechtsgrundlagen"] = d["Rechtsgrundlagen"],
            });
        string h = Sha256Text(ContractText(cid));
        Db.Update("tblVertraege", cid, new Row { ["TextHash"] = h });
        if (signed == 0) Agreement.SetStatus(vid, "Vertragsentwurf");
        string titel = signed > 0 ? "Nachtrag" : "Vertragsentwurf";
        Agreement.AddJournal(vid, titel, $"{titel} Version {version + 1} erstellt", "Text-Prüfwert (SHA-256): " + h, 0);
        Audit.LogEvent("VERTRAG_VERSION", "Vertrag", cid, $"{vid} v{version + 1} {art}");
        return cid;
    }

    /// <summary>Freigabe nach Prüfung. Voraussetzungen abhängig vom Prüfergebnis und den Richtlinien.</summary>
    public static void Approve(int cid, string hinweis = "")
    {
        hinweis ??= "";
        AssertEditable(cid);
        string vid = GetContract(cid).S("VorgangID");
        if (!LegalCheck.HasRun(cid))
            throw new AppError("Die Vertragsprüfung wurde für diese Version noch nicht durchgeführt.");
        string worst = LegalCheck.WorstLevel(cid);
        if (worst == "ROT")
        {
            Security.Require("FREIGABE_ROT");
            if (hinweis.Trim().Length < 10)
                throw new AppError("Freigabe trotz roter Prüfergebnisse erfordert eine dokumentierte Begründung (z. B. anwaltliche Freigabe).");
        }
        else if (worst == "ORANGE")
        {
            Security.Require("FREIGABE_RISIKO");
        }
        else
        {
            Security.Require("FREIGABE_STANDARD");
        }
        if (Policy.HasBlocker(vid))
        {
            Security.Require("FREIGABE_RISIKO");
            if (hinweis.Trim().Length < 10)
                throw new AppError("Es bestehen Verstöße gegen Unternehmensrichtlinien. Freigabe nur durch die Geschäftsführung mit dokumentierter "
                                   + "Begründung.\n" + Policy.AsText(vid));
        }
        Db.Update("tblVertraege", cid, new Row
        {
            ["Status"] = "Freigegeben", ["FreigabeVon"] = Security.UserName, ["FreigabeAm"] = DateTime.Today,
            ["FreigabeHinweis"] = $"Prüfergebnis {worst}. {hinweis}",
        });
        if (SignedContractId(vid) == 0) Agreement.SetStatus(vid, "Freigegeben");
        Audit.LogEvent("VERTRAG_FREIGABE", "Vertrag", cid, $"Prüfergebnis {worst}; {hinweis}");
    }

    public static void SetBestaetigt(int cid, bool wert)
    {
        AssertEditable(cid);
        Db.Update("tblVertraege", cid, new Row { ["Bestaetigt"] = wert ? 1 : 0 });
        if (wert)
            Audit.LogEvent("VERTRAGSINHALT_BESTAETIGT", "Vertrag", cid, "Ausdrückliche Bestätigung des Vertragsinhalts durch den Auftraggeber");
    }

    /// <summary>Schließt die Version nach Unterzeichnung ab: Sperre, Hash, Status, Anzahlungsanforderung.</summary>
    public static void MarkSigned(int cid, string pdfPfad, string pdfHash)
    {
        AssertEditable(cid);
        var c = GetContract(cid);
        string vid = c.S("VorgangID");
        if (!InList(c.S("Status"), "Freigegeben|Versendet"))
            throw new AppError("Nur freigegebene Vertragsversionen können unterzeichnet werden.");
        if (c.N("Bestaetigt") != 1)
            throw new AppError("Die ausdrückliche Bestätigung des Vertragsinhalts fehlt.");
        if (!c.B("SigKundeAm") || !c.B("SigFirmaAm"))
            throw new AppError("Es fehlen Unterschriften (Auftraggeber und Unternehmensvertreter erforderlich).");
        // ein einziges UPDATE: danach verhindert der Datenbank-Trigger jede weitere Änderung
        Db.Update("tblVertraege", cid, new Row
        {
            ["PdfPfad"] = pdfPfad ?? "", ["PdfHash"] = pdfHash ?? "", ["AbgeschlossenAm"] = IsoStamp(), ["Status"] = "Unterzeichnet", ["Gesperrt"] = 1,
        });
        Agreement.SetStatus(vid, "Unterzeichnet");
        Agreement.AddJournal(vid, "Unterschrift", $"{c.S("Art")} Version {c.I("Version")} unterzeichnet",
            $"Auftraggeber: {c.S("SigKundeName")} am {c.S("SigKundeAm")}\nUnternehmen: {c.S("SigFirmaName")} am {c.S("SigFirmaAm")}\n"
            + "Signaturart: einfache elektronische Signatur (Touchscreen)\n"
            + $"PDF-Prüfwert (SHA-256): {pdfHash}", 0);
        Audit.LogEvent("VERTRAG_UNTERZEICHNET", "Vertrag", cid, $"TextHash {c.S("TextHash")}; PdfHash {pdfHash}");
        if (c.S("Art") == "Vertrag")
        {
            var ctx = BuildContext(vid);
            if (ctx.N("ANZAHLUNG_BETRAG_NUM") > 0)
                Agreement.AddZahlung(vid, "Anzahlung", ctx.N("ANZAHLUNG_BETRAG_NUM"), Agreement.GetVorgang(vid).D("AnzahlungFaellig"));
        }
    }

    /// <summary>Prüft die Unversehrtheit einer Version (Text und PDF) gegen die gespeicherten Referenzwerte.</summary>
    public static string VerifyIntegrity(int cid)
    {
        var c = GetContract(cid);
        string s = Sha256Text(ContractText(cid)) == c.S("TextHash")
            ? "Vertragstext: unverändert (Prüfwert stimmt überein)."
            : "ACHTUNG: Der gespeicherte Vertragstext weicht vom Referenzprüfwert ab!";
        if (c.B("PdfPfad"))
        {
            if (!File.Exists(c.S("PdfPfad")))
                s += "\nPDF-Datei nicht gefunden: " + c.S("PdfPfad");
            else if (Sha256File(c.S("PdfPfad")) == c.S("PdfHash"))
                s += "\nPDF-Datei: unverändert (SHA-256 stimmt überein).";
            else
                s += "\nACHTUNG: Die PDF-Datei wurde nach Vertragsabschluss verändert (SHA-256 weicht ab)!";
        }
        return s;
    }

    /// <summary>Neue Version einer Bibliotheksklausel (bisherige Version wird deaktiviert, nicht überschrieben).</summary>
    public static int NewClauseVersion(Row daten)
    {
        Security.Require("KLAUSELN_PFLEGEN");
        var d = new Row(daten);
        if (!d.B("KlauselKey") || !d.B("Text")) throw new AppError("KlauselKey und Text sind erforderlich.");
        int version = 0;
        foreach (var r in Db.AllRows("tblKlauseln"))
        {
            if (r.S("KlauselKey").ToLowerInvariant() == d.S("KlauselKey").ToLowerInvariant())
            {
                version = Math.Max(version, r.I("Version"));
                Db.Update("tblKlauseln", r["ID"], new Row { ["Aktiv"] = 0 });
            }
        }
        d["ID"] = Db.NextId("tblKlauseln");
        d["Version"] = version + 1;
        d["Aktiv"] = 1;
        d["GueltigAb"] = DateTime.Today;
        d["GeaendertVon"] = Security.UserName;
        d["Pruefstatus"] = "ENTWURF_UNGEPRUEFT";
        Db.Insert("tblKlauseln", d);
        Audit.LogEvent("KLAUSEL_VERSION", "Klausel", d.S("KlauselKey"), $"Version {version + 1}");
        return d.I("ID");
    }
}
