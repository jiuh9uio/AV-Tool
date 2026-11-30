using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Catalog Engine: Leistungskatalog, Positionen eines Vorgangs, Kombinations- und Ausschlussregeln, Summen,
/// unverbindliche Preisempfehlung (UVP) und individuelle Preise je Position.</summary>
public static class Catalog
{
    public static readonly string[] KatFB = { "Speisen", "Getränkepauschalen", "Tagungspauschalen", "Veranstaltungspauschalen" };
    public static readonly string[] KatRaum = { "Raummieten", "Exklusive Raumnutzung" };
    public static readonly string[] KatPauschale = { "Tagungspauschalen", "Veranstaltungspauschalen" };
    public static readonly string[] Kategorien =
    {
        "Raummieten", "Exklusive Raumnutzung", "Mindestumsätze", "Tagungspauschalen", "Veranstaltungspauschalen", "Speisen",
        "Getränkepauschalen", "Servicepersonal", "Küchenpersonal", "Technik", "Reinigung", "Dekoration", "Aufbau und Abbau",
        "Verlängerungsstunden", "Sonderöffnungszeiten", "Fremdleistungen", "Individuelle Zusatzleistungen",
    };
    /// <summary>Gleichbedeutend mit <see cref="Kategorien"/> (Schreibweise der Vorlage).</summary>
    public static readonly string[] KATEGORIEN = Kategorien;
    public const string GangMenue = "Menü", GangBegruessung = "Begrüßungsgetränk", SfKleinesMenue = "Kleines Menü";
    /// <summary>Buffetstufen in fester Reihenfolge (Wert des Felds Gang).</summary>
    public static readonly string[] GangBuffet = { "Buffet Basis", "Buffet Standard", "Buffet Premium" };
    /// <summary>Zuordnungen des Felds Gang: einzelne Gänge sowie vordefinierte Menüs, Buffetstufen und Begrüßungsgetränke.</summary>
    public static readonly string[] Gaenge =
    {
        "Vorspeise", "Zwischengang", "Hauptgang", "Dessert", "Buffetbaustein", "Kindergericht",
        GangMenue, "Buffet Basis", "Buffet Standard", "Buffet Premium", GangBegruessung,
    };
    /// <summary>Serviceformen (Feld Serviceform des Vorgangs).</summary>
    public static readonly string[] Serviceformen = { "À-la-carte", SfKleinesMenue, "Menü", "Buffet", "Tagung", "Ohne" };
    public static readonly string[] MenuGaenge = { "Vorspeise", "Zwischengang", "Hauptgang", "Dessert" };
    public static readonly string[] Kostformen = { "vegetarisch", "vegan" };

    private static List<string> Ids(object? regel)
        => Str(regel).Replace(",", "|").Split('|').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

    public static Row GetItem(object? itemId)
    {
        var it = Db.Get("tblKatalog", itemId);
        if (it == null) throw new AppError($"Leistung {Str(itemId)} nicht im Katalog");
        return it;
    }

    /// <summary>Speichert eine Katalogleistung; berechnet den Bruttopreis und prüft die Mindestmarge. Rückgabe: Warnhinweis oder "".</summary>
    public static string SaveItem(Row daten)
    {
        var d = new Row(daten);
        if (!d.B("Bezeichnung")) throw new AppError("Bezeichnung fehlt");
        if (!Kategorien.Contains(d.S("Kategorie"))) throw new AppError($"Unbekannte Kategorie: {d.S("Kategorie")}");
        double netto = d.N("NettoVK");
        d["BruttoVK"] = Round2(netto * (1 + d.N("UStSatz") / 100));
        if (!d.B("Einheit")) d["Einheit"] = "Pauschal";
        if (d.N("Mindestmenge") <= 0) d["Mindestmenge"] = 1;
        string warn = "";
        if (netto > 0)
        {
            double marge = (netto - d.N("Selbstkosten")) / netto * 100;
            if (marge < d.N("Mindestmarge") - 0.005)
                warn = $"Marge {FmtPct(marge)} unterschreitet die Mindestmarge von {FmtPct(d.N("Mindestmarge"))}.";
        }
        if (d.N("ID") == 0)
        {
            d["ID"] = Db.NextId("tblKatalog");
            if (d.Get("Aktiv") == null || (d.Get("Aktiv") is string s && s.Length == 0)) d["Aktiv"] = 1;
            if (d.N("UVP") <= 0) d["UVP"] = netto;      // ohne Angabe: UVP = Netto-Verkaufspreis
            Db.Insert("tblKatalog", d);
            Audit.LogEvent("KATALOG_NEU", "Leistung", d.I("ID"), d.S("Bezeichnung"));
        }
        else
        {
            if (Db.Get("tblKatalog", d["ID"]) == null) throw new AppError("Leistung nicht gefunden");
            Db.Update("tblKatalog", d["ID"], d);
            Audit.LogEvent("KATALOG_GEAENDERT", "Leistung", d.I("ID"), d.S("Bezeichnung") + " netto " + FmtEuro(netto));
        }
        return warn;
    }

    /// <summary>Aktive Katalogleistungen, gefiltert nach Kategorie ("" = alle), Suchtext und Schnellwahl.</summary>
    public static List<Row> CatalogRows(string kategorie = "", string suche = "", bool nurSchnellwahl = false)
    {
        var res = new List<Row>();
        foreach (var r in Db.AllRows("tblKatalog", "ID"))
        {
            if (r.N("Aktiv") != 1) continue;
            if (!string.IsNullOrEmpty(kategorie) && r.S("Kategorie") != kategorie) continue;
            if (nurSchnellwahl && r.N("Schnellwahl") != 1) continue;
            if (!string.IsNullOrEmpty(suche)
                && !(r.S("Bezeichnung") + " " + r.S("Beschreibung") + " " + r.S("Kategorie")).ToLowerInvariant().Contains(suche.ToLowerInvariant()))
                continue;
            res.Add(r);
        }
        return res;
    }

    /// <summary>Aktive Menükomponenten eines Gangs (Vorspeise, Zwischengang, Hauptgang, Dessert, Buffetbaustein, Kindergericht);
    /// "" = alle Leistungen mit Gang-Zuordnung.</summary>
    public static List<Row> MenuKomponenten(string gang = "")
    {
        var res = new List<Row>();
        foreach (var r in CatalogRows())
        {
            string g = r.S("Gang");
            if (g.Length == 0) continue;
            if (!string.IsNullOrEmpty(gang) && !string.Equals(g, gang, StringComparison.OrdinalIgnoreCase)) continue;
            res.Add(r);
        }
        return res;
    }

    public static List<Row> Positions(string vid) => Db.Find("tblPositionen", new Row { ["VorgangID"] = vid }, "ID");

    private static bool HasLeistung(string vid, object? regel)
    {
        var ids = Ids(regel);
        return Positions(vid).Any(p => ids.Contains(Str(p.I("LeistungID"))));
    }

    private static double DefaultMenge(Row it, Row v)
    {
        double m;
        if (it.S("Einheit") == "Person") m = v.N("Personen");
        else if (it.S("Einheit") == "Stunde") m = Ceil(DauerStd(v.S("Beginn"), v.S("Ende")));
        else m = 1;
        if (it.S("Kategorie") == "Verlängerungsstunden" || it.S("Kategorie") == "Sonderöffnungszeiten") m = 1;
        if (m < it.N("Mindestmenge")) m = it.N("Mindestmenge");
        return m > 0 ? m : 1;
    }

    /// <summary>Fügt eine Katalogleistung hinzu (menge = 0: Standardmenge). Rückgabe: Hinweistext. Ausschlussregeln -> AppError.</summary>
    public static string AddPosition(string vid, int leistungId, double menge = 0)
    {
        var it = GetItem(leistungId);
        var v = Agreement.GetVorgang(vid);
        if (it.B("Ausschlussregeln") && HasLeistung(vid, it.S("Ausschlussregeln")))
            throw new AppError($"»{it.S("Bezeichnung")}« kann nicht mit einer bereits gewählten Leistung kombiniert werden (Ausschlussregel).");
        foreach (var p in Positions(vid))
        {
            var k = Db.Get("tblKatalog", p["LeistungID"]);
            if (k != null && Ids(k.S("Ausschlussregeln")).Contains(Str(leistungId)))
                throw new AppError($"»{it.S("Bezeichnung")}« ist durch »{k.S("Bezeichnung")}« ausgeschlossen.");
        }
        if (it.S("Kategorie") == "Mindestumsätze")
        {
            v["Mindestumsatz"] = it.N("NettoVK");
            Agreement.SaveVorgang(v);
            return $"Mindestumsatz {FmtEuro(it.N("NettoVK"))} netto wurde als Vertragsbedingung übernommen.";
        }
        string hinweis = "";
        if (menge <= 0) menge = DefaultMenge(it, v);
        if (menge < it.N("Mindestmenge"))
        {
            hinweis = $"Mindestmenge {NStr(it.N("Mindestmenge"))} {it.S("Einheit")} - Menge wurde angehoben. ";
            menge = it.N("Mindestmenge");
        }
        foreach (var p in Positions(vid))
        {
            if (p.I("LeistungID") == leistungId)
            {
                if (it.S("Einheit") is "Stück" or "Stunde" or "Flasche")
                {
                    Db.Update("tblPositionen", p["ID"], new Row { ["Menge"] = p.N("Menge") + 1 });
                    return hinweis;
                }
                return $"»{it.S("Bezeichnung")}« ist bereits ausgewählt.";
            }
        }
        if (it.B("Kombinationsregeln") && !HasLeistung(vid, it.S("Kombinationsregeln")))
            hinweis += "Diese Leistung setzt eine weitere Leistung voraus (Kombinationsregel) - bitte ergänzen. ";
        Db.Insert("tblPositionen", new Row
        {
            ["VorgangID"] = vid, ["LeistungID"] = leistungId, ["Kategorie"] = it.S("Kategorie"), ["Bezeichnung"] = it.S("Bezeichnung"),
            ["Menge"] = menge, ["Einheit"] = it.S("Einheit"), ["EinzelNetto"] = it.N("NettoVK"), ["UStSatz"] = it.N("UStSatz"),
            ["SelbstkostenEinheit"] = it.N("Selbstkosten"), ["Hinweis"] = it.S("Beschreibung"),
            ["UVPNetto"] = it.N("UVP") > 0 ? it.N("UVP") : it.N("NettoVK"),
        });
        Audit.LogEvent("POSITION_NEU", "Vorgang", vid, $"{it.S("Bezeichnung")} x {NStr(menge)}");
        return hinweis;
    }

    /// <summary>Individuelle Position (z. B. kalkulierte Raummiete). Ersetzt eine vorhandene individuelle Position derselben Kategorie.</summary>
    public static void SetIndividuellePosition(string vid, string kategorie, string bezeichnung, double netto, double ust, double menge = 1,
        string einheit = "Pauschal", double kosten = 0)
    {
        object? ziel = null;
        foreach (var p in Positions(vid))
            if (p.S("Kategorie") == kategorie && p.N("LeistungID") == 0) ziel = p["ID"];
        if (netto <= 0)
        {
            if (ziel != null) Db.Delete("tblPositionen", ziel);
            return;
        }
        var d = new Row
        {
            ["VorgangID"] = vid, ["LeistungID"] = 0, ["Kategorie"] = kategorie, ["Bezeichnung"] = bezeichnung, ["Menge"] = menge,
            ["Einheit"] = einheit, ["EinzelNetto"] = netto, ["UStSatz"] = ust, ["SelbstkostenEinheit"] = kosten,
        };
        if (ziel != null) Db.Update("tblPositionen", ziel, d);
        else Db.Insert("tblPositionen", d);
        Audit.LogEvent("POSITION_INDIVIDUELL", "Vorgang", vid, bezeichnung + " " + FmtEuro(netto));
    }

    public static void SetMenge(int posId, double menge)
    {
        var p = Db.Get("tblPositionen", posId);
        if (p == null) return;
        if (menge <= 0)
        {
            RemovePosition(posId);
            return;
        }
        var k = Db.Get("tblKatalog", p["LeistungID"]);
        if (k != null && menge < k.N("Mindestmenge")) menge = k.N("Mindestmenge");
        Db.Update("tblPositionen", posId, new Row { ["Menge"] = menge });
    }

    /// <summary>Setzt einen individuellen Netto-Einzelpreis für eine Position (abweichend von der UVP). Wird protokolliert;
    /// die Zulässigkeit der Abweichung prüft <see cref="Policy.Check"/>.</summary>
    public static void SetPreis(int posId, double netto)
    {
        var p = Db.Get("tblPositionen", posId);
        if (p == null) throw new AppError("Position nicht gefunden");
        if (netto < 0) throw new AppError("Der Preis darf nicht negativ sein.");
        double alt = p.N("EinzelNetto");
        if (Math.Abs(alt - netto) < 0.00001) return;
        Db.Update("tblPositionen", posId, new Row { ["EinzelNetto"] = netto });
        string uvp = p.N("UVPNetto") > 0 ? ", UVP " + FmtEuro(p.N("UVPNetto")) : "";
        Audit.LogEvent("POSITION_PREIS", "Vorgang", p.S("VorgangID"), $"{p.S("Bezeichnung")}: {FmtEuro(alt)} -> {FmtEuro(netto)} netto{uvp}");
    }

    /// <summary>Preisinformation zu einer Position: UVP (netto), EinzelNetto, Abweichung von der UVP in Prozent (negativ = unter UVP),
    /// Marge in Prozent des Einzelpreises, UnterUVP/UnterKosten (0/1) und ein Anzeigetext. Nur für den internen Modus.</summary>
    public static Row PreisInfo(Row pos)
    {
        double preis = pos.N("EinzelNetto"), uvp = pos.N("UVPNetto"), kosten = pos.N("SelbstkostenEinheit");
        double abw = uvp > 0 ? Round2((preis - uvp) / uvp * 100) : 0.0;
        double marge = preis > 0 ? Round2((preis - kosten) / preis * 100) : 0.0;
        string text = uvp > 0
            ? $"UVP {FmtEuro(uvp)} netto, Abweichung {(abw > 0 ? "+" : "")}{FmtPct(abw)}, Marge {FmtPct(marge)}"
            : $"Keine UVP hinterlegt, Marge {FmtPct(marge)}";
        return new Row
        {
            ["UVP"] = uvp, ["EinzelNetto"] = preis, ["Abweichung"] = abw, ["Marge"] = marge,
            ["UnterUVP"] = uvp > 0 && preis < uvp - 0.005 ? 1 : 0, ["UnterKosten"] = preis < kosten - 0.005 ? 1 : 0, ["Text"] = text,
        };
    }

    public static void RemovePosition(int posId)
    {
        var p = Db.Get("tblPositionen", posId);
        if (p == null) return;
        Audit.LogEvent("POSITION_ENTFERNT", "Vorgang", p.S("VorgangID"), p.S("Bezeichnung"));
        Db.Delete("tblPositionen", posId);
    }

    /// <summary>Gleicht personenbezogene Mengen an eine geänderte Personenzahl an.</summary>
    public static void SyncPersonen(string vid, double personen)
    {
        if (personen <= 0) return;
        foreach (var p in Positions(vid))
            if (p.S("Einheit") == "Person") SetMenge(p.I("ID"), personen);
    }

    /// <summary>Summen des Vorgangs (Rabatt bereits berücksichtigt).</summary>
    public static Row Totals(string vid)
    {
        var v = Db.Get("tblVorgaenge", vid) ?? new Row();
        double f = Math.Max(0.0, 1 - v.N("RabattProzent") / 100);
        double sN = 0, sU = 0, sFB = 0, sFBb = 0, sR = 0, sRb = 0, sK = 0, sKFB = 0, sSo = 0, sVe = 0;
        double ppN = 0, ppB = 0;
        int cnt = 0;
        foreach (var p in Positions(vid))
        {
            string kat = p.S("Kategorie");
            double zeile = Round2(p.N("Menge") * p.N("EinzelNetto") * f);
            double ust = Round2(zeile * p.N("UStSatz") / 100);
            sN += zeile;
            sU += ust;
            sK += p.N("Menge") * p.N("SelbstkostenEinheit");
            if (KatFB.Contains(kat))
            {
                sFB += zeile;
                sFBb += zeile + ust;
                sKFB += p.N("Menge") * p.N("SelbstkostenEinheit");
            }
            if (KatRaum.Contains(kat))
            {
                sR += zeile;
                sRb += zeile + ust;
            }
            if (kat == "Sonderöffnungszeiten") sSo += zeile;
            if (kat == "Verlängerungsstunden") sVe += zeile;
            if (KatPauschale.Contains(kat) && p.S("Einheit") == "Person" && ppN == 0)
            {
                ppN = p.N("EinzelNetto") * f;
                ppB = Round2(ppN * (1 + p.N("UStSatz") / 100));
            }
            cnt++;
        }
        return new Row
        {
            ["Netto"] = Round2(sN), ["USt"] = Round2(sU), ["Brutto"] = Round2(sN + sU), ["NettoFB"] = Round2(sFB), ["BruttoFB"] = Round2(sFBb),
            ["NettoRaum"] = Round2(sR), ["BruttoRaum"] = Round2(sRb), ["NettoSonder"] = Round2(sSo), ["NettoVerlaengerung"] = Round2(sVe),
            ["Kosten"] = Round2(sK), ["KostenFB"] = Round2(sKFB), ["PauschalePPNetto"] = Round2(ppN), ["PauschalePPBrutto"] = ppB, ["Anzahl"] = cnt,
        };
    }

    /// <summary>Klausel-Themen, die durch die gewählten Leistungen automatisch in den Vertrag gehören.</summary>
    public static List<string> ForcedThemes(string vid)
    {
        var res = new List<string>();
        foreach (var p in Positions(vid))
        {
            var k = Db.Get("tblKatalog", p["LeistungID"]);
            if (k == null) continue;
            foreach (var t0 in k.S("Klauseln").Split(';'))
            {
                string t = t0.Trim();
                if (t.Length > 0 && !res.Contains(t)) res.Add(t);
            }
        }
        return res;
    }

    // ================================================================ Speisen & Getränke (Schritt »Speisen & Getränke«)
    public static bool IstAlaCarte(string? serviceform)
    {
        string s = Nz(serviceform).ToLowerInvariant().Replace(" ", "-");
        return s.StartsWith("à-l") || s.StartsWith("a-l") || s.StartsWith("ala");
    }

    /// <summary>Gehört die Katalogleistung zu den Speisen-Pauschalen (vordefiniertes Menü oder Buffetstufe)?</summary>
    public static bool IstSpeisenPauschale(Row? katalog) => katalog != null && (katalog.S("Gang") == GangMenue || GangBuffet.Contains(katalog.S("Gang")));

    private static string Zeilen(string text) =>
        string.Join("; ", Nz(text).Replace("\r", "").Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0));

    /// <summary>Beschreibung der Speisenabsprache für den Vertrag (Platzhalter SERVICEFORM): Serviceform, beim kleinen Menü die
    /// eingetragenen Speisen, bei à la carte die Anmerkung.</summary>
    public static string SpeisenText(Row v)
    {
        string sf = v.S("Serviceform");
        if (sf == SfKleinesMenue) { string m = Zeilen(v.S("MenueText")); return m.Length > 0 ? sf + ": " + m : sf; }
        if (IstAlaCarte(sf))
        {
            string h = Zeilen(v.S("SpeisenHinweis"));
            return h.Length > 0 ? sf + " - " + h : sf;
        }
        return sf;
    }

    /// <summary>Absprache zum Begrüßungsgetränk für den Vertrag ("" = nichts vereinbart bzw. nicht besprochen).</summary>
    public static string BegruessungText(Row v) => v.S("BegruessungArt") switch
    {
        "ARTIKEL" or "EIGEN" => v.S("BegruessungText").Trim().Length > 0 ? "Begrüßungsgetränk: " + Zeilen(v.S("BegruessungText")) : "",
        "NEIN" => "Begrüßungsgetränk: keines",
        _ => "",
    };

    private static double PersonenMenge(Row v) => v.N("Personen") > 0 ? v.N("Personen") : 1;

    private static void SetHinweis(string vid, string kategorie, string hinweis)
    {
        foreach (var p in Positions(vid))
            if (p.S("Kategorie") == kategorie && p.N("LeistungID") == 0) Db.Update("tblPositionen", p["ID"], new Row { ["Hinweis"] = hinweis });
    }

    /// <summary>Legt die Speisen des Vorgangs in einem Schritt fest. modus = Serviceform: "À-la-carte" (keine Artikelauswahl, text = Anmerkung),
    /// "Kleines Menü" (text = Speisen, je Zeile ein Gang; preisNetto je Person optional), "Menü" / "Buffet" (leistungId = vordefiniertes Menü
    /// bzw. Buffetstufe mit Pauschalpreis), "Tagung" (leistungId = Tagungspauschale), "Ohne". Die bisherige Speisenposition wird ersetzt.
    /// Rückgabe: Hinweistext.</summary>
    public static string SetSpeisen(string vid, string modus, int leistungId = 0, string? text = "", double preisNetto = 0)
    {
        var v = Agreement.GetVorgang(vid);
        if (IstAlaCarte(modus)) modus = "À-la-carte";
        if (!Serviceformen.Contains(modus)) throw new AppError("Unbekannte Auswahl für die Speisen: " + modus);
        string alt = v.S("Serviceform");
        text = Nz(text).Replace("\r\n", "\n").Trim();
        Row? it = null;
        if (leistungId > 0)
        {
            it = GetItem(leistungId);
            bool passt = modus switch
            {
                "Menü" => it.S("Gang") == GangMenue,
                "Buffet" => GangBuffet.Contains(it.S("Gang")),
                "Tagung" => it.S("Kategorie") == "Tagungspauschalen",
                _ => false,
            };
            if (!passt) throw new AppError($"»{it.S("Bezeichnung")}« passt nicht zur Auswahl »{modus}«.");
        }
        // bisherige Speisenposition(en) entfernen: Menü-/Buffetpauschalen, individuelles (kleines) Menü, bei Tagung die Tagungspauschale
        bool tagung = modus == "Tagung" || alt == "Tagung";
        foreach (var p in Positions(vid))
        {
            var k = p.N("LeistungID") > 0 ? Db.Get("tblKatalog", p["LeistungID"]) : null;
            bool weg = IstSpeisenPauschale(k) || (p.N("LeistungID") == 0 && p.S("Kategorie") == "Speisen") || (tagung && p.S("Kategorie") == "Tagungspauschalen");
            if (weg && (it == null || p.I("LeistungID") != leistungId)) RemovePosition(p.I("ID"));
        }
        v["Serviceform"] = modus;
        if (modus == SfKleinesMenue) v["MenueText"] = text;
        if (modus == "À-la-carte") v["SpeisenHinweis"] = text;
        Agreement.SaveVorgang(v);
        string hinweis = "";
        if (it != null) hinweis = AddPosition(vid, leistungId);
        else if (modus == SfKleinesMenue && preisNetto > 0)
        {
            SetIndividuellePosition(vid, "Speisen", SfKleinesMenue, preisNetto, Db.CfgN("KALK_UST_SPEISEN"), PersonenMenge(v), "Person");
            SetHinweis(vid, "Speisen", Zeilen(text));
        }
        return hinweis;
    }

    /// <summary>Legt das Begrüßungsgetränk fest. art: "NEIN", "ARTIKEL" (leistungId = Katalogartikel mit Gang »Begrüßungsgetränk«),
    /// "EIGEN" (text = eigene Absprache, preisNetto je Person optional) oder "" (noch nicht besprochen). Ersetzt die bisherige Position.</summary>
    public static string SetBegruessung(string vid, string art, int leistungId = 0, string? text = "", double preisNetto = 0)
    {
        var v = Agreement.GetVorgang(vid);
        art = Nz(art).ToUpperInvariant();
        if (art is not ("" or "NEIN" or "ARTIKEL" or "EIGEN")) throw new AppError("Unbekannte Auswahl für das Begrüßungsgetränk.");
        text = Nz(text).Replace("\r\n", "\n").Trim();
        Row? it = null;
        if (art == "ARTIKEL")
        {
            it = GetItem(leistungId);
            if (it.S("Gang") != GangBegruessung) throw new AppError($"»{it.S("Bezeichnung")}« ist kein Begrüßungsgetränk.");
        }
        foreach (var p in Positions(vid))
        {
            var k = p.N("LeistungID") > 0 ? Db.Get("tblKatalog", p["LeistungID"]) : null;
            bool weg = (k != null && k.S("Gang") == GangBegruessung) || (p.N("LeistungID") == 0 && p.S("Kategorie") == "Getränkepauschalen");
            if (weg && (it == null || p.I("LeistungID") != leistungId)) RemovePosition(p.I("ID"));
        }
        v["BegruessungArt"] = art;
        v["BegruessungText"] = art == "ARTIKEL" ? it!.S("Bezeichnung") : art == "EIGEN" ? text : "";
        Agreement.SaveVorgang(v);
        if (it != null) return AddPosition(vid, leistungId);
        if (art == "EIGEN" && preisNetto > 0)
        {
            SetIndividuellePosition(vid, "Getränkepauschalen", GangBegruessung, preisNetto, Db.CfgN("KALK_UST_STANDARD"), PersonenMenge(v), "Person");
            SetHinweis(vid, "Getränkepauschalen", Zeilen(text));
        }
        return "";
    }

    public static bool HasKategorie(string vid, string kategorie) => Positions(vid).Any(p => p.S("Kategorie") == kategorie);

    /// <summary>Anzahl der gewählten Positionen, deren Katalogleistung einem Menügang (Vorspeise, Zwischengang, Hauptgang, Dessert) zugeordnet ist.</summary>
    public static int AnzahlGaenge(string vid)
    {
        int n = 0;
        foreach (var p in Positions(vid))
        {
            var k = Db.Get("tblKatalog", p["LeistungID"]);
            if (k != null && MenuGaenge.Contains(k.S("Gang"))) n++;
        }
        return n;
    }

    /// <summary>Ist eine Position mit der angegebenen Kost gewählt? "vegetarisch" wird auch durch vegane Leistungen erfüllt.</summary>
    public static bool HasKost(string vid, string kost)
    {
        // Pauschalmenüs, Buffets und das kleine Menü tragen keine Kostform: dort zählt, was in der Beschreibung bzw. bei den Speisen steht.
        string wort = kost.ToLowerInvariant() == "vegan" ? "vegan" : "veget";
        var vg = Db.Get("tblVorgaenge", vid);
        if (vg != null && vg.S("Serviceform") == SfKleinesMenue
            && (vg.S("MenueText").ToLowerInvariant().Contains(wort) || (wort == "veget" && vg.S("MenueText").ToLowerInvariant().Contains("vegan")))) return true;
        foreach (var p in Positions(vid))
        {
            var k = Db.Get("tblKatalog", p["LeistungID"]);
            if (IstSpeisenPauschale(k))
            {
                string b = (p.S("Bezeichnung") + " " + p.S("Hinweis")).ToLowerInvariant();
                if (b.Contains(wort) || (wort == "veget" && b.Contains("vegan"))) return true;
            }
            if (k == null) continue;
            string ko = k.S("Kost").ToLowerInvariant();
            if (ko == kost.ToLowerInvariant() || (kost.ToLowerInvariant() == "vegetarisch" && ko == "vegan")) return true;
        }
        return false;
    }
}
