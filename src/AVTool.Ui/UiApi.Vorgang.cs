using System.Text.Json;
using AVTool.Core;

namespace AVTool.Ui;

/// <summary>Formularbeschreibung für die Oberfläche: Abschnitte mit Feldern. Die Oberfläche zeichnet nur, was hier steht –
/// dadurch gelangen ausgeblendete (z. B. interne) Felder gar nicht erst in den Browser und können auch nicht gespeichert werden.</summary>
internal sealed class FormB
{
    public readonly List<Dictionary<string, object?>> Sections = new();
    public readonly Dictionary<string, string> Types = new(StringComparer.Ordinal);
    private List<Dictionary<string, object?>> _cur = new();

    public Dictionary<string, object?> Section(string titel, string? hinweis = null)
    {
        _cur = new List<Dictionary<string, object?>>();
        var s = new Dictionary<string, object?> { ["titel"] = titel, ["hinweis"] = hinweis ?? "", ["felder"] = _cur };
        Sections.Add(s);
        return s;
    }

    /// <summary>typ: text | area | check | choice | select | stepper | date | time | num. span: Breite in Zwölfteln.</summary>
    public Dictionary<string, object?> Add(string id, string typ, string label, object? wert, int span)
    {
        var f = new Dictionary<string, object?> { ["id"] = id, ["typ"] = typ, ["label"] = label, ["wert"] = wert, ["span"] = span };
        _cur.Add(f);
        Types[id] = typ;
        return f;
    }

    public static List<object> Opt(IEnumerable<string> werte) => werte.Select(w => (object)new { v = w, t = w.Length > 0 ? w : "–" }).ToList();
    public static List<object> Opt(params (string V, string T)[] werte) => werte.Select(w => (object)new { v = w.V, t = w.T }).ToList();

    /// <summary>Entfernt leere Abschnitte (alle Felder ausgeblendet).</summary>
    public List<Dictionary<string, object?>> Result() => Sections.Where(s => ((List<Dictionary<string, object?>>)s["felder"]!).Count > 0).ToList();
}

public static partial class UiApi
{
    private static readonly (string V, string T)[] OrtText = { ("GESCHAEFTSRAUM", "In den Geschäftsräumen"), ("AUSSERHALB", "Außerhalb (z. B. beim Kunden)"), ("FERNABSATZ", "Fernabsatz (Telefon/E-Mail)") };
    private static readonly string[] Gaenge = { "Vorspeise", "Zwischengang", "Hauptgang", "Dessert", "Buffetbaustein", "Kindergericht" };
    private static readonly (string Key, string Titel)[] Ablauf =
    {
        ("kunde", "Kunde"), ("veranstaltung", "Veranstaltung"), ("gaeste", "Gäste"), ("leistungen", "Speisen & Getränke"),
        ("konditionen", "Konditionen"), ("vertrag", "Vertrag"), ("unterschrift", "Unterschrift"),
    };
    private static readonly string[] FormViews = { "kunde", "veranstaltung", "gaeste", "konditionen" };

    private static bool B2C(string vid) => Util.Nz(Agreement.KundeOf(vid).S("Typ"), "B2C") == "B2C";

    // ================================================================ Kopf
    private static object Head(string vid)
    {
        var v = Agreement.GetVorgang(vid);
        var k = Agreement.KundeOf(vid);
        var t = Catalog.Totals(vid);
        var b2c = Util.Nz(k.S("Typ"), "B2C") == "B2C";
        var fehlt = Intern ? Setup.Offen() : new List<string>();
        return new
        {
            vid,
            firma = Db.Cfg("FIRMA_NAME"),
            art = v.S("Veranstaltungsart"),
            datum = Util.FmtDate(v["Datum"]),
            kunde = Agreement.KundenName(k),
            status = v.S("Status"),
            summe = t.N("Brutto") > 0 ? (b2c ? Eur(t.N("Brutto")) : Eur(t.N("Netto")) + " netto") : "",
            kundenmodus = Security.Kundenmodus,
            intern = Intern,
            tabs = new { kalkulation = Intern && Setup.Hat("KALKULATION"), akte = Intern },
            ablauf = Ablauf.Select(x => new { key = x.Key, titel = x.Titel }).ToList(),
            hinweis = fehlt.Count > 0 ? "Noch einrichten: " + string.Join(", ", fehlt) : "",
        };
    }

    // ================================================================ Schritte der Absprache (Formulare)
    private static FormB StepForm(string view, Row v, Row k)
    {
        var f = new FormB();
        var gruppen = Agreement.EventGruppen(v.S("Veranstaltungsart")).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var b2b = Util.Nz(k.S("Typ"), "B2C") != "B2C";
        var intern = Intern;
        bool G(string g) => g.Length == 0 || (g == "B2B" ? b2b : g.StartsWith("A:") ? g[2..].Split('|').Any(Setup.Hat) : gruppen.Contains(g));

        Dictionary<string, object?>? Add(string q, string feld, string typ, string label, int span, string gruppe = "", bool nurIntern = false)
        {
            if (!G(gruppe) || (nurIntern && !intern)) return null;
            var r = q == "v" ? v : k;
            object? wert = typ switch
            {
                "check" => r.N(feld) == 1,
                "stepper" => r.I(feld),
                "date" => Iso(r.D(feld)),
                "num" => r.N(feld),
                _ => r.S(feld),
            };
            return f.Add(q + "." + feld, typ, label, wert, span);
        }

        switch (view)
        {
            case "kunde":
            {
                f.Section("Privat oder geschäftlich?", "Bestimmt Preisangabe (brutto/netto), Vertragsklauseln und Verbraucherschutzregeln.");
                var typ = f.Add("k.Typ", "choice", "", Util.Nz(k.S("Typ"), "B2C"), 12);
                typ["opt"] = FormB.Opt(("B2C", "Privat"), ("B2B", "Geschäftlich"), ("OEFF", "Öffentliche Einrichtung"));
                typ["live"] = true;
                f.Section("Auftraggeber");
                Add("k", "Firma", "text", "Firma / Einrichtung", 6, "B2B");
                Add("k", "Vertreter", "text", "Vertreten durch", 4, "B2B");
                Add("k", "UStID", "text", "USt-IdNr.", 2, "B2B");
                Add("k", "Kaufmann", "check", "Kaufmann / juristische Person des öffentlichen Rechts", 12, "B2B");
                var an = Add("k", "Anrede", "choice", "Anrede", 4);
                an!["opt"] = FormB.Opt(("", "keine"), ("Frau", "Frau"), ("Herr", "Herr"));
                Add("k", "Vorname", "text", "Vorname", 4);
                Add("k", "Nachname", "text", "Nachname", 4);
                Add("k", "Strasse", "text", "Straße, Hausnr.", 6);
                Add("k", "PLZ", "text", "PLZ", 2);
                Add("k", "Ort", "text", "Ort", 4);
                Add("k", "Email", "text", "E-Mail", 6);
                Add("k", "Telefon", "text", "Telefon", 6);
                Add("v", "Ansprechpartner", "text", "Ansprechpartner am Veranstaltungstag", 6);
                var rs = f.Section("Abweichende Rechnungsanschrift", "Nur ausfüllen, wenn die Rechnung an eine andere Anschrift geht.");
                if ((v.S("RechnungName") + v.S("RechnungStrasse") + v.S("RechnungOrt")).Length == 0) rs["zu"] = "＋  Abweichende Rechnungsanschrift angeben";
                Add("v", "RechnungName", "text", "Name / Firma", 6);
                Add("v", "RechnungStrasse", "text", "Straße, Hausnr.", 6);
                Add("v", "RechnungPLZ", "text", "PLZ", 2);
                Add("v", "RechnungOrt", "text", "Ort", 4);
                break;
            }
            case "veranstaltung":
            {
                f.Section("Wann und wo?");
                var arten = Db.AllRows("tblEventTypen").Select(r => r.S("Art")).ToList();
                if (v.S("Veranstaltungsart").Length > 0 && !arten.Contains(v.S("Veranstaltungsart"))) arten.Add(v.S("Veranstaltungsart"));
                var art = Add("v", "Veranstaltungsart", "select", "Veranstaltungsart", 4)!;
                art["opt"] = FormB.Opt(arten);
                art["live"] = true;
                Add("v", "Datum", "date", "Datum", 4);
                Add("v", "Beginn", "time", "Beginn", 2);
                Add("v", "Ende", "time", "Ende", 2);
                var raum = f.Add("v.RaumID", "select", "Raum / Bereich", v.I("RaumID") > 0 ? v.I("RaumID").ToString() : "", 4);
                var raeume = Db.AllRows("tblRaeume").Where(r => r.N("Aktiv") == 1 || r.I("ID") == v.I("RaumID")).Select(r => (r.I("ID").ToString(), r.S("Name"))).ToList();
                raeume.Insert(0, ("", "kein Raum gewählt"));
                raum["opt"] = FormB.Opt(raeume.ToArray());
                Add("v", "Exklusiv", "check", "Exklusive Raumnutzung", 4, "A:RAUMMIETE|MINDESTUMSATZ");
                Add("v", "AufbauAb", "time", "Aufbau ab", 2, "AUFBAU");
                Add("v", "AbbauBis", "time", "Abbau bis", 2, "AUFBAU");
                f.Section("Rahmen");
                Add("v", "Sonderoeffnung", "check", "Betrieb außerhalb der Öffnungszeiten", 6, "A:SONDEROEFFNUNG");
                Add("v", "Fremddienstleister", "check", "Externe Dienstleister (DJ, Band, Fotograf …)", 6);
                Add("v", "Musik", "check", "Musik / Tanz", 6, "MUSIK");
                Add("v", "EigeneSpeisen", "check", "Mitgebrachte Speisen/Getränke gewünscht", 6);
                break;
            }
            case "gaeste":
            {
                f.Section("Wie viele Personen?", "Die garantierte Mindestpersonenzahl ist Grundlage der Abrechnung.");
                Add("v", "Personen", "stepper", "Personen", 4)!["step"] = 5;
                Add("v", "MindestPersonen", "stepper", "Garantierte Mindestpersonenzahl", 4)!["step"] = 5;
                Add("v", "PersonenCirca", "check", "Personenzahl ist noch circa", 4);
                f.Section("Kostformen, Allergien, Kinder", "Angaben erscheinen im Vertrag und lösen passende Regeln aus.");
                Add("v", "Vegetarier", "stepper", "Vegetarier", 4);
                Add("v", "Veganer", "stepper", "Veganer", 4);
                Add("v", "Kinder", "stepper", "Kinder", 4);
                Add("v", "KinderAlter", "text", "Alter der Kinder", 4);
                Add("v", "Allergien", "area", "Allergien und Unverträglichkeiten", 8);
                if (Setup.Hat("HOTEL"))
                {
                    f.Section("Übernachtung");
                    Add("v", "HotelBenoetigt", "check", "Hotelzimmer werden benötigt", 4);
                    Add("v", "HotelZimmer", "stepper", "Anzahl Zimmer", 4);
                    Add("v", "HotelNaechte", "stepper", "Nächte", 4);
                }
                break;
            }
            case "konditionen":
            {
                f.Section("Konditionen");
                var z = Add("v", "ZahlungszielTage", "stepper", "Zahlungsziel (Tage)", 4)!; z["max"] = 365;
                var az = Add("v", "AnzahlungProzent", "stepper", "Anzahlung (%)", 4)!; az["step"] = 5; az["max"] = 100;
                Add("v", "AnzahlungFaellig", "date", "Anzahlung fällig am", 4);
                Add("v", "AngebotGueltigBis", "date", "Angebot gültig bis", 4);
                var ort = f.Add("v.Abschlussort", "select", "Ort des Vertragsschlusses", OrtText.Any(o => o.V == v.S("Abschlussort")) ? v.S("Abschlussort") : "GESCHAEFTSRAUM", 8);
                ort["opt"] = FormB.Opt(OrtText);
                var rab = Add("v", "RabattProzent", "stepper", "Rabatt (%) – intern", 4, "", true);
                if (rab != null) rab["max"] = 100;
                var bud = Add("v", "Budget", "num", "Budget des Auftraggebers – intern", 4, "", true);
                if (bud != null) { bud["titel"] = "Budget in Euro"; bud["einheit"] = "€"; }
                f.Section("Wünsche", "Nebenabsprachen gelten nur als individuell ausgehandelt, wenn der Verhandlungsverlauf in der Vorgangsakte dokumentiert ist (Typ »Aushandlung«).");
                Add("v", "Technik", "area", "Technische Ausstattung", 6, "TECHNIK");
                Add("v", "Dekoration", "area", "Dekoration", 6, "DEKO");
                Add("v", "Personalbedarf", "area", "Personalbedarf (Sonderwunsch)", 6, "PERSONAL");
                Add("v", "Sonderwuensche", "area", "Sonderwünsche", 6);
                Add("v", "Nebenabsprachen", "area", "Individuelle Nebenabsprachen", 12);
                break;
            }
        }
        foreach (var s in f.Sections)
            foreach (var feld in (List<Dictionary<string, object?>>)s["felder"]!)
                if (feld["typ"] as string == "stepper") { feld.TryAdd("step", 1); feld.TryAdd("max", 100000); feld["regeln"] = true; }
        return f;
    }

    /// <summary>Speichert die Eingaben eines Formularschritts. Rückgabe: Hinweis für den Benutzer ("" = keiner).</summary>
    private static string SaveStep(string vid, string view, A werte)
    {
        if (!FormViews.Contains(view)) return "";
        var v = Agreement.GetVorgang(vid);
        var k = Agreement.KundeOf(vid);
        var form = StepForm(view, v, k);
        var personenAlt = v.N("Personen");
        foreach (var (id, val) in werte.Props())
        {
            if (!form.Types.TryGetValue(id, out var typ)) continue;      // unbekannte bzw. ausgeblendete Felder werden nicht gespeichert
            var r = id[0] == 'v' ? v : k;
            var feld = id[2..];
            switch (typ)
            {
                case "check": r[feld] = A.Bool(val) ? 1 : 0; break;
                case "stepper": r[feld] = Math.Max(0, (int)Math.Round(A.Num(val))); break;
                case "num": r[feld] = A.Num(val); break;
                case "date": r[feld] = Util.ToDate(A.Str(val)); break;
                case "select" when feld == "RaumID": r[feld] = (int)Util.ToNum(A.Str(val)); break;
                case "select" when feld == "Abschlussort": r[feld] = OrtText.Any(o => o.V == A.Str(val)) ? A.Str(val) : "GESCHAEFTSRAUM"; break;
                default: r[feld] = A.Str(val).Replace("\r\n", "\n").Trim(); break;
            }
        }
        if (k.S("Typ") == "OEFF") k["Kaufmann"] = 1;
        Agreement.ApplyEventDefaults(v);
        if (k.I("ID") > 0) Agreement.SaveKunde(k);
        var geaendert = Agreement.SaveVorgang(v);
        if (v.N("Personen") != personenAlt && v.N("Personen") > 0) Catalog.SyncPersonen(vid, v.N("Personen"));
        if (geaendert.Count > 0 && Contract.LatestContractId(vid) > 0 && Intern)
        {
            var impact = Contract.ChangeImpactText(vid);
            if (impact.Length > 0)
                return "Vertragsrelevante Angaben wurden geändert. Folgende Vertragsbestandteile müssen angepasst werden:\n\n" + impact + "\n" +
                       (Contract.SignedContractId(vid) > 0 ? "Der unterzeichnete Vertrag bleibt unverändert; bitte einen Nachtrag erzeugen (Schritt »Vertrag«)." : "Bitte eine neue Vertragsversion erzeugen (Schritt »Vertrag«).");
        }
        return "";
    }

    private static List<object> Regeln(string vid)
    {
        var res = new List<object>();
        foreach (var r in Rules.Evaluate(vid))
        {
            var art = r.S("Art");
            res.Add(new { art, label = art == "SPERRE" ? "Sperre" : art == "PFLICHT" ? "Pflicht" : "Hinweis", titel = r.S("Titel"), text = r.S("Text") });
        }
        return res;
    }

    // ================================================================ Leistungen
    private static object Tiles(string vid, string tag, string suche)
    {
        suche = suche.Trim();
        if (tag.Length < 2) tag = "S:";
        List<Row> rows;
        if (suche.Length > 0) rows = Catalog.CatalogRows("", suche);
        else if (tag == "S:") rows = Catalog.CatalogRows("", "", true);
        else if (tag == "A:") rows = Catalog.CatalogRows("");
        else rows = Catalog.CatalogRows(tag[2..]);
        // Menüs, Buffets und Begrüßungsgetränke werden oben in eigenen Karten gewählt; nicht freigeschaltete Bereiche bleiben ausgeblendet.
        var erlaubt = Setup.Kategorien();
        rows = rows.Where(r => !SpeisenGang(r.S("Gang")) && erlaubt.Contains(r.S("Kategorie"))).ToList();
        var b2c = B2C(vid);
        var pflegen = Intern && Security.Can("KATALOG_PFLEGEN");
        var tiles = new List<object>();
        foreach (var r in rows)
        {
            var uvp = r.N("UVP") > 0 ? r.N("UVP") : r.N("NettoVK");
            tiles.Add(new
            {
                id = r.I("ID"),
                chip = r.S("Gang").Length > 0 ? r.S("Gang") : r.S("Kategorie"),
                kost = r.S("Kost"),
                name = r.S("Bezeichnung"),
                beschr = r.S("Beschreibung"),
                preis = b2c ? Eur(Util.Round2(uvp * (1 + r.N("UStSatz") / 100))) : Eur(uvp) + " netto",
                einheit = "je " + r.S("Einheit"),
            });
        }
        object? neu = null;
        if (pflegen)
        {
            var kat = tag.StartsWith("K:") ? tag[2..] : "";
            neu = new { kat, gang = "", text = kat.Length > 0 ? kat : "in den Katalog aufnehmen" };
        }
        return new { tag, tiles, pflegen, neu, leer = rows.Count == 0 && !pflegen ? "Keine Leistungen in dieser Auswahl." : "" };
    }

    private static object Auswahl(string vid)
    {
        var v = Agreement.GetVorgang(vid);
        var b2c = B2C(vid);
        var pos = new List<object>();
        foreach (var p in Catalog.Positions(vid))
        {
            var einzel = p.N("EinzelNetto") * (1 - v.N("RabattProzent") / 100) * (b2c ? 1 + p.N("UStSatz") / 100 : 1);
            var info = Catalog.PreisInfo(p);
            var menge = p.N("Menge");
            var z = $"{Util.FmtNum(menge, menge == Math.Floor(menge) ? 0 : 1)} × {Eur(einzel)}";
            var abw = info.N("Abweichung");
            if (Math.Abs(abw) >= 0.5) z += $"   ({(abw > 0 ? "+" : "")}{Util.FmtNum(abw, 0)} % zur Empfehlung)";
            pos.Add(new { id = p.I("ID"), name = p.S("Bezeichnung"), zeile = z, warn = Math.Abs(abw) >= 0.5, summe = Eur(menge * einzel), menge = Util.FmtNum(menge, menge == Math.Floor(menge) ? 0 : 1) });
        }
        var t = Catalog.Totals(vid);
        object? noshow = null;
        var ns = Pricing.NoShowVorschlag(vid);
        var aktuell = v.N("NoShowGebuehrPP");
        if (Setup.Hat("NOSHOW") && (ns.N("BetragPPNetto") > 0 || aktuell > 0))
        {
            var vorschlag = b2c ? ns.N("BetragPPBrutto") : ns.N("BetragPPNetto");
            var vereinbart = aktuell > 0 && Math.Abs(aktuell - ns.N("BetragPPNetto")) < 0.005;
            noshow = new
            {
                btn = !vereinbart,
                text = vereinbart
                    ? $"No-Show-Gebühr vereinbart: {Eur(vorschlag)} je nicht erschienener Person"
                    : $"Vorschlag No-Show-Gebühr: {Eur(vorschlag)} je nicht erschienener Person{(aktuell > 0 ? $" (derzeit {Eur(aktuell)} netto)" : "")}",
            };
        }
        object? intern = null;
        if (Intern && Setup.Hat("KALKULATION") && t.N("Anzahl") > 0)
        {
            var c = Pricing.Calculate(vid);
            var text = $"INTERN · {c.S("Bewertung")} · Deckungsbeitrag {Eur(c.N("DB3"))} = {Util.FmtPct(c.N("DBQuote"))} (Ziel {Util.FmtPct(c.N("ZielQuote"))})";
            if (c.S("Bewertung") != "RENTABEL")
            {
                var s = Pricing.Suggestions(vid);
                text += $"\nEmpfehlung: Raummiete {Eur(s[0].N("Raummiete"))} oder Mindestumsatz {Eur(s[1].N("Mindestumsatz"))} (intern: Kalkulation)";
            }
            if (c.S("Warnung").Length > 0) text += "\n" + c.S("Warnung");
            intern = new { text, stufe = c.S("Bewertung") == "RENTABEL" ? "GRUEN" : c.S("Bewertung") == "GRENZWERTIG" ? "ORANGE" : "ROT" };
        }
        return new
        {
            pos,
            netto = Eur(t.N("Netto")), ust = Eur(t.N("USt")), brutto = Eur(t.N("Brutto")),
            mu = v.N("Mindestumsatz") > 0 ? $"Vereinbarter Mindestumsatz: {Eur(v.N("Mindestumsatz"))} netto" : "",
            noshow, intern,
        };
    }

    private static bool SpeisenGang(string gang) => gang == Catalog.GangMenue || gang == Catalog.GangBegruessung || Catalog.GangBuffet.Contains(gang);

    private static string PreisPP(Row r, bool b2c)
    {
        var uvp = r.N("UVP") > 0 ? r.N("UVP") : r.N("NettoVK");
        return b2c ? Eur(Util.Round2(uvp * (1 + r.N("UStSatz") / 100))) : Eur(uvp) + " netto";
    }

    /// <summary>Karte »Begrüßungsgetränk«: Nein | je Artikel eine Schaltfläche | Eigene Absprache. null = Getränke nicht freigeschaltet.</summary>
    private static object? BegruessungData(string vid)
    {
        if (!Setup.Hat("GETRAENKE")) return null;
        var v = Agreement.GetVorgang(vid);
        var b2c = B2C(vid);
        var pos = Catalog.Positions(vid);
        var artikel = Catalog.CatalogRows().Where(r => r.S("Gang") == Catalog.GangBegruessung).ToList();
        var gewaehlt = pos.Select(p => p.I("LeistungID")).FirstOrDefault(id => id > 0 && Db.Get("tblKatalog", id)?.S("Gang") == Catalog.GangBegruessung);
        var eigen = pos.FirstOrDefault(p => p.N("LeistungID") == 0 && p.S("Kategorie") == "Getränkepauschalen");
        var art = v.S("BegruessungArt");
        if (art == "ARTIKEL" && gewaehlt == 0) art = "";
        return new
        {
            art, leistungId = art == "ARTIKEL" ? gewaehlt : 0,
            artikel = artikel.Select(r => new { id = r.I("ID"), name = r.S("Bezeichnung"), preis = PreisPP(r, b2c) + " je Person" }).ToList(),
            text = art == "EIGEN" ? v.S("BegruessungText") : "",
            preis = eigen != null ? Util.Round2(eigen.N("EinzelNetto") * (b2c ? 1 + eigen.N("UStSatz") / 100 : 1)) : 0.0,
            preisLabel = b2c ? "Preis je Person inkl. USt (optional)" : "Preis je Person netto (optional)",
            anlegen = Intern && Security.Can("KATALOG_PFLEGEN"),
        };
    }

    /// <summary>Karte »Speisen«: À la carte | Kleines Menü | Menü (Pauschale) | Buffet | Keine Speisen (+ Tagungsverpflegung, wenn die
    /// Veranstaltungsart sie vorsieht). null = Speisen nicht freigeschaltet.</summary>
    private static object? SpeisenData(string vid)
    {
        if (!Setup.Hat("SPEISEN")) return null;
        var v = Agreement.GetVorgang(vid);
        var b2c = B2C(vid);
        var pflegen = Intern && Security.Can("KATALOG_PFLEGEN");
        var pos = Catalog.Positions(vid);
        var ids = pos.Select(p => p.I("LeistungID")).Where(id => id > 0).ToHashSet();
        var sf = v.S("Serviceform");
        var modus = Catalog.IstAlaCarte(sf) ? "À-la-carte" : Catalog.Serviceformen.Contains(sf) ? sf : "";
        var typ = Db.Get("tblEventTypen", v.S("Veranstaltungsart"));
        var tagung = modus == "Tagung" || (typ != null && typ.S("Serviceform") == "Tagung");
        var modi = new List<object> { new { v = "À-la-carte", t = "À la carte" }, new { v = Catalog.SfKleinesMenue, t = "Kleines Menü" }, new { v = "Menü", t = "Menü (Pauschale)" }, new { v = "Buffet", t = "Buffet" } };
        if (tagung) modi.Add(new { v = "Tagung", t = "Tagungsverpflegung" });
        modi.Add(new { v = "Ohne", t = "Keine Speisen" });
        object Kachel(Row r) => new { id = r.I("ID"), name = r.S("Bezeichnung"), beschr = r.S("Beschreibung"), preis = PreisPP(r, b2c), an = ids.Contains(r.I("ID")) };
        var alle = Catalog.CatalogRows();
        var stufen = new List<object>();
        foreach (var g in Catalog.GangBuffet)
        {
            var r = alle.LastOrDefault(x => x.S("Gang") == g && ids.Contains(x.I("ID"))) ?? alle.LastOrDefault(x => x.S("Gang") == g);
            var label = g["Buffet ".Length..];
            if (r != null) stufen.Add(new { stufe = g, label, id = r.I("ID"), name = r.S("Bezeichnung"), beschr = r.S("Beschreibung"), preis = PreisPP(r, b2c), an = ids.Contains(r.I("ID")) });
            else if (pflegen) stufen.Add(new { stufe = g, label, id = 0, name = "", beschr = "noch nicht eingerichtet – antippen zum Anlegen", preis = "", an = false });
        }
        var klein = pos.FirstOrDefault(p => p.N("LeistungID") == 0 && p.S("Kategorie") == "Speisen");
        return new
        {
            modus, modi, pflegen,
            menues = alle.Where(r => r.S("Gang") == Catalog.GangMenue).Select(Kachel).ToList(),
            buffets = stufen,
            tagung = tagung ? alle.Where(r => r.S("Kategorie") == "Tagungspauschalen").Select(Kachel).ToList() : new List<object>(),
            menueText = v.S("MenueText"),
            hinweisText = v.S("SpeisenHinweis"),
            preis = klein != null ? Util.Round2(klein.N("EinzelNetto") * (b2c ? 1 + klein.N("UStSatz") / 100 : 1)) : 0.0,
            preisLabel = b2c ? "Preis je Person inkl. USt (optional)" : "Preis je Person netto (optional)",
            alacarte = "Die Gäste bestellen von der Speisekarte; abgerechnet wird nach Verzehr. Es werden keine Speisen vorab ausgewählt.",
        };
    }

    private static object LeistungenData(string vid, string tag, string suche)
    {
        var kat = new List<object> { new { text = "Schnellwahl", tag = "S:", kopf = false }, new { text = "Alle", tag = "A:", kopf = false } };
        var aktive = Catalog.CatalogRows().Where(r => !SpeisenGang(r.S("Gang"))).Select(r => r.S("Kategorie")).ToHashSet();
        foreach (var k in Setup.Kategorien())
            if (aktive.Contains(k)) kat.Add(new { text = k, tag = "K:" + k, kopf = false });
        return new
        {
            begruessung = BegruessungData(vid), speisen = SpeisenData(vid),
            kategorien = kat, katalog = Tiles(vid, tag, suche), auswahl = Auswahl(vid), hinweis = "Leistung antippen, um sie zur Auswahl hinzuzufügen.",
        };
    }

    // ================================================================ Kalkulation (nur intern)
    private static object KalkData(string vid)
    {
        Security.Require("INTERN_SEHEN");
        var sug = Pricing.Suggestions(vid);
        var liste = new List<object>();
        for (var i = 0; i < sug.Count; i++)
        {
            var s = sug[i];
            var werte = new List<string>();
            if (s.N("Raummiete") > 0) werte.Add("Miete " + Util.FmtNum(s.N("Raummiete"), 0) + " €");
            if (s.N("Mindestumsatz") > 0) werte.Add("Mindestumsatz " + Util.FmtNum(s.N("Mindestumsatz"), 0) + " €");
            var w = string.Join(" / ", werte);
            if (s.N("PauschalePP") > 0) w = Util.FmtNum(s.N("PauschalePP"), 2) + " € p. P.";
            if (s.N("Machbar") != 1) w = "nicht empfohlen";
            liste.Add(new { i, modell = s.I("Modell"), titel = s.S("Titel"), werte = w, db = "DB " + Util.FmtPct(s.N("DBQuote")), begruendung = s.S("Begruendung"), machbar = s.N("Machbar") == 1 });
        }
        var e = Pricing.Empfehlungen(vid);
        return new
        {
            report = Pricing.Report(vid),
            policy = Policy.AsText(vid) + "\n" + Rules.AsText(vid),
            modelle = liste,
            empfehlungen = string.Join("\n", new[] { e.S("AnzahlungText"), e.S("VerlaengerungText"), e.S("PersonalText"), e.S("NoShowText"), e.S("UntergrenzeText") }.Where(x => x.Length > 0)),
            rabattGenehmigen = Security.Can("RABATT_GENEHMIGEN"),
        };
    }

    // ================================================================ Vorgangsakte (nur intern)
    private static readonly string[] NotizTypen = { "Telefonat", "E-Mail", "Gesprächsnotiz", "Aushandlung", "Bestätigung" };

    private static object AkteData(string vid)
    {
        Security.Require("INTERN_SEHEN");
        return new
        {
            journal = Enumerable.Reverse(Db.Find("tblJournal", new Row { ["VorgangID"] = vid })).Select(x => new
            {
                id = x.I("ID"), zeit = x.S("Zeit"), typ = x.S("Typ"), relevant = x.N("Vertragsrelevant") == 1, betreff = x.S("Betreff"),
                detail = $"{x.S("Typ")} · {x.S("Benutzer")} · {x.S("Zeit")}\n{x.S("Betreff")}\n\n{x.S("Inhalt")}",
            }).ToList(),
            dokumente = Paths.ListFiles(vid).Select(p => new { pfad = p, name = Path.GetFileName(p) }).ToList(),
            zahlungen = Db.Find("tblZahlungen", new Row { ["VorgangID"] = vid }).Select(x => new
            {
                id = x.I("ID"), offen = x.D("ErhaltenAm") == null,
                text = $"{x.S("Art")}  {Eur(x.N("Betrag"))}  fällig {Util.FmtDate(x["FaelligAm"])}  {x.S("Status")} {Util.FmtDate(x["ErhaltenAm"])}".Trim(),
            }).ToList(),
            typen = NotizTypen,
        };
    }

    // ================================================================ Ansicht eines Schritts
    private static object ViewData(string vid, string view, A a)
    {
        switch (view)
        {
            case "leistungen": return LeistungenData(vid, a.S("tag", "S:"), a.S("suche"));
            case "kalkulation": return KalkData(vid);
            case "akte": return AkteData(vid);
            case "vertrag": return VertragData(vid, a.Has("cid") ? a.I("cid") : -1);
            case "unterschrift": return AbschlussData(vid);
            default:
                var f = StepForm(view, Agreement.GetVorgang(vid), Agreement.KundeOf(vid));
                return new { abschnitte = f.Result(), regeln = Regeln(vid) };
        }
    }

    private static void RegVorgang()
    {
        // Ein Aufruf je Navigation: (optional) Schritt speichern, dann die gewünschte Ansicht samt Kopf liefern.
        M["vorgang.open"] = a =>
        {
            var vid = a.S("vid");
            Agreement.GetVorgang(vid);
            var meldung = "";
            if (a.Has("save")) meldung = SaveStep(vid, a.Obj("save").S("view"), a.Obj("save").Obj("werte"));
            var view = a.S("view", "kunde");
            if (view is "kalkulation" or "akte" && !Intern) view = "leistungen";
            if (view == "kalkulation" && !Setup.Hat("KALKULATION")) view = "leistungen";
            if (!Ablauf.Any(x => x.Key == view) && view is not ("kalkulation" or "akte")) view = "kunde";
            return new { head = Head(vid), view, data = ViewData(vid, view, a), meldung };
        };
        // Nur speichern (z. B. vor »Speichern und schließen« oder beim Wechsel in den Kundenmodus).
        M["vorgang.save"] = a =>
        {
            var vid = a.S("vid");
            var meldung = SaveStep(vid, a.S("view"), a.Obj("werte"));
            return new { head = Head(vid), meldung, regeln = a.B("regeln") ? Regeln(vid) : null };
        };

        M["vorgang.tiles"] = a => Tiles(a.S("vid"), a.S("tag", "S:"), a.S("suche"));
        M["vorgang.posAdd"] = a =>
        {
            var vid = a.S("vid");
            var h = Catalog.AddPosition(vid, a.I("id"));
            return new { hinweis = h.Length > 0 ? h : "Hinzugefügt.", auswahl = Auswahl(vid), head = Head(vid) };
        };
        // Speisen bzw. Begrüßungsgetränk in einem Aufruf festlegen; die bisherige Position der jeweiligen Art wird ersetzt.
        // preis = angezeigter Preis je Person (Privatkunden brutto, Geschäftskunden netto).
        M["vorgang.speisen"] = a =>
        {
            var vid = a.S("vid");
            var netto = a.N("preis") > 0 ? Math.Round(a.N("preis") / (B2C(vid) ? 1 + Db.CfgN("KALK_UST_SPEISEN") / 100 : 1), 4) : 0;
            var h = Catalog.SetSpeisen(vid, a.S("modus"), a.I("leistungId"), a.S("text"), netto);
            return new { hinweis = h, head = Head(vid), data = LeistungenData(vid, a.S("tag", "S:"), a.S("suche")) };
        };
        M["vorgang.begruessung"] = a =>
        {
            var vid = a.S("vid");
            var netto = a.N("preis") > 0 ? Math.Round(a.N("preis") / (B2C(vid) ? 1 + Db.CfgN("KALK_UST_STANDARD") / 100 : 1), 4) : 0;
            var h = Catalog.SetBegruessung(vid, a.S("art"), a.I("leistungId"), a.S("text"), netto);
            return new { hinweis = h, head = Head(vid), data = LeistungenData(vid, a.S("tag", "S:"), a.S("suche")) };
        };
        M["vorgang.posMenge"] = a =>
        {
            var vid = a.S("vid");
            var p = PosOf(vid, a.I("posId"));
            Catalog.SetMenge(p.I("ID"), a.Has("menge") ? a.N("menge") : p.N("Menge") + a.N("delta"));
            return new { auswahl = Auswahl(vid), head = Head(vid) };
        };
        M["vorgang.posRemove"] = a =>
        {
            var vid = a.S("vid");
            Catalog.RemovePosition(PosOf(vid, a.I("posId")).I("ID"));
            return new { auswahl = Auswahl(vid), head = Head(vid) };
        };
        M["vorgang.posPreisInfo"] = a =>
        {
            var vid = a.S("vid");
            var pos = PosOf(vid, a.I("posId"));
            var b2c = B2C(vid);
            var info = Catalog.PreisInfo(pos);
            var f = b2c ? 1 + pos.N("UStSatz") / 100 : 1;
            return new
            {
                name = pos.S("Bezeichnung"),
                uvpText = $"Unverbindliche Preisempfehlung: {Eur(info.N("UVP") * f)} {(b2c ? "inkl. USt" : "netto")} je {pos.S("Einheit")}",
                intern = Intern ? $"Intern: Selbstkosten {Eur(pos.N("SelbstkostenEinheit"))} netto, aktuelle Marge {Util.FmtPct(info.N("Marge"))}" : "",
                label = b2c ? "Vereinbarter Preis inkl. USt" : "Vereinbarter Preis netto",
                wert = Util.Round2(pos.N("EinzelNetto") * f),
                uvp = Util.Round2(info.N("UVP") * f),
            };
        };
        M["vorgang.posPreis"] = a =>
        {
            var vid = a.S("vid");
            var pos = PosOf(vid, a.I("posId"));
            var f = B2C(vid) ? 1 + pos.N("UStSatz") / 100 : 1;
            Catalog.SetPreis(pos.I("ID"), Util.Round2(a.N("wert") / f));
            return new { auswahl = Auswahl(vid), head = Head(vid) };
        };
        M["vorgang.noshow"] = a =>
        {
            var vid = a.S("vid");
            Pricing.ApplyNoShow(vid);
            return new { hinweis = "No-Show-Gebühr übernommen – sie erscheint als eigene Regelung im Vertrag.", auswahl = Auswahl(vid), head = Head(vid) };
        };

        // ---- Kalkulation (intern; im Kundenmodus durch den Präfix gesperrt)
        M["kalk.apply"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var sug = Pricing.Suggestions(vid);
            var i = a.I("i", -1);
            if (i < 0 || i >= sug.Count) throw new AppError("Bitte zuerst ein Abrechnungsmodell auswählen.");
            if (!a.B("bestaetigt")) return new { frage = $"Modell »{sug[i].S("Titel")}« in den Vorgang übernehmen? Vorhandene Raummieten werden ersetzt.", head = (object?)null, data = (object?)null };
            Pricing.ApplySuggestion(vid, sug[i]);
            return new { frage = "", head = (object?)Head(vid), data = (object?)KalkData(vid) };
        };
        M["kalk.rabatt"] = a =>
        {
            var vid = a.S("vid");
            Policy.RabattGenehmigen(vid);
            return new { head = Head(vid), data = KalkData(vid) };
        };

        // ---- Akte (intern)
        M["akte.note"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var typ = a.S("typ");
            if (!NotizTypen.Contains(typ)) throw new AppError("Unbekannter Notiztyp.");
            if (a.S("betreff").Trim().Length == 0) throw new AppError("Bitte einen Betreff angeben.");
            Agreement.AddJournal(vid, typ, a.S("betreff").Trim(), a.S("inhalt").Replace("\r\n", "\n"), a.B("relevant") ? 1 : 0);
            return AkteData(vid);
        };
        M["akte.storno"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var text = Agreement.Stornieren(vid, a.S("grund"), DateTime.Today);
            DocumentPdf.ExportAkte(vid);
            return new { meldung = text, head = Head(vid), data = AkteData(vid) };
        };
        M["akte.export"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            Open(DocumentPdf.ExportAkte(vid));
            return AkteData(vid);
        };
        M["akte.open"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var pfad = a.S("pfad");
            if (!Paths.ListFiles(vid).Contains(pfad)) throw new AppError("Datei nicht gefunden: " + pfad);
            Open(pfad);
            return true;
        };
        M["akte.drucken"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var pfad = a.S("pfad");
            if (!Paths.ListFiles(vid).Contains(pfad) || !File.Exists(pfad)) throw new AppError("Datei nicht gefunden: " + pfad);
            Host.PrintFile(pfad);
            return true;
        };
        M["akte.zahlung"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var z = Db.Get("tblZahlungen", a.I("id"));
            if (z == null || z.S("VorgangID") != vid) throw new AppError("Bitte zuerst eine Zahlung auswählen.");
            Agreement.ZahlungErhalten(z.I("ID"), DateTime.Today);
            return new { head = Head(vid), data = AkteData(vid) };
        };
    }

    private static Row PosOf(string vid, int posId)
    {
        var p = posId > 0 ? Db.Get("tblPositionen", posId) : null;
        if (p == null || p.S("VorgangID") != vid) throw new AppError("Bitte zuerst eine Position in der Auswahl antippen.");
        return p;
    }
}
