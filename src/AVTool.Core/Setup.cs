namespace AVTool.Core;

/// <summary>Einrichtung des Betriebs: Was wird angeboten und abgerechnet? Zurücksetzen der Beispielwerte.
/// Nicht Eingerichtetes erscheint weder in der Bedienung noch im Vertrag.</summary>
public static class Setup
{
    /// <summary>Schalter »Was rechne ich ab?« (Schlüssel, Frage, Erläuterung, zugehörige Katalogbereiche).</summary>
    public static readonly (string Key, string Titel, string Text, string[] Kategorien)[] Angebote =
    {
        ("SPEISEN", "Speisen", "Menüs, Buffets, Pauschalen je Person", new[] { "Speisen", "Tagungspauschalen", "Veranstaltungspauschalen" }),
        ("GETRAENKE", "Getränke", "Getränkepauschalen, Empfang", new[] { "Getränkepauschalen" }),
        ("RAUMMIETE", "Raummiete", "Feste Miete für einen Raum (pauschal)", new[] { "Raummieten", "Exklusive Raumnutzung" }),
        ("MINDESTUMSATZ", "Mindestumsatz", "Mindestverzehr statt oder neben einer Miete", new[] { "Mindestumsätze" }),
        ("EXTRAS", "Technik, Deko, Personal", "Zusatzleistungen gegen Aufpreis", new[] { "Servicepersonal", "Küchenpersonal", "Technik", "Reinigung", "Dekoration", "Aufbau und Abbau", "Individuelle Zusatzleistungen" }),
        ("FREMD", "Fremdleistungen", "Vermittelte Leistungen (DJ, Florist …)", new[] { "Fremdleistungen" }),
        ("HOTEL", "Hotelzimmer", "Zimmerkontingente für Gäste", Array.Empty<string>()),
        ("STUNDEN", "Abrechnung nach Stunden", "Verlängerungsstunden, Leistungen je Stunde", new[] { "Verlängerungsstunden" }),
        ("SONDEROEFFNUNG", "Zuschlag außerhalb der Öffnungszeit", "Aufpreis, wenn Sie eigens öffnen", new[] { "Sonderöffnungszeiten" }),
        ("NOSHOW", "No-Show-Gebühr", "Betrag je nicht erschienener Person", Array.Empty<string>()),
        ("KALKULATION", "Interne Kalkulation", "Eigene Kosten und Deckungsbeitrag mitrechnen", Array.Empty<string>()),
    };

    public static bool Hat(string key) => Db.Cfg("ANGEBOT_" + key).Trim() != "0";
    public static void Setze(string key, bool an) => Db.SetCfg("ANGEBOT_" + key, an ? "1" : "0");
    public static bool Eingerichtet => Db.Cfg("SYS_EINGERICHTET").Trim() != "0";

    /// <summary>Katalogbereiche, die der Betrieb nutzt (in der Reihenfolge des Katalogs).</summary>
    public static List<string> Kategorien()
    {
        var aus = new HashSet<string>();
        foreach (var a in Angebote) if (!Hat(a.Key)) foreach (var k in a.Kategorien) aus.Add(k);
        return Catalog.Kategorien.Where(k => !aus.Contains(k)).ToList();
    }

    /// <summary>Neutrale Werte: nichts ist voreingestellt, was der Betrieb nicht selbst festgelegt hat.</summary>
    private static readonly (string Key, string Wert)[] Neutral =
    {
        ("POL_VERTRAGSPFLICHT_AB_PERSONEN", "0"), ("POL_MINDESTUMSATZ_EXKLUSIV", "0"), ("POL_ANZAHLUNG_PFLICHT_AB_PERSONEN", "0"),
        ("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ", "0"), ("POL_ANZAHLUNG_STANDARD_PROZENT", "0"), ("POL_SONDEROEFFNUNG_ZUSCHLAG_STUNDE", "0"),
        ("POL_MIN_DB_PROZENT", "0"), ("POL_KULANZ_MAX_PROZENT", "100"), ("POL_RABATT_GENEHMIGUNG_AB", "100"),
        ("POL_STORNO_B2C", ""), ("POL_STORNO_B2B", ""), ("POL_MELDEFRIST_TAGE", ""), ("POL_TOLERANZ_PROZENT", ""),
        ("POL_ZAHLUNGSZIEL_B2C", "0"), ("POL_ZAHLUNGSZIEL_B2B", "0"), ("POL_ZAHLUNGSZIEL_OEFF", "0"), ("POL_KORKGELD", "0"),
        ("POL_VERLAENGERUNG_BIS", ""), ("POL_NOSHOW_ERSPARNIS_PROZENT", "0"), ("POL_KINDER_REGEL", ""), ("POL_HOTEL_ABRUFFRIST_TAGE", ""),
        ("KALK_LOHN_SERVICE", "0"), ("KALK_LOHN_KUECHE", "0"), ("KALK_VORBEREITUNG_STD", "0"), ("KALK_REINIGUNG_PAUSCHAL", "0"),
        ("KALK_REINIGUNG_PRO_PERSON", "0"), ("KALK_ENERGIE_STUNDE", "0"), ("KALK_ALT_DB_QUOTE", "0"),
        ("KALK_SAISON", "1:1;2:1;3:1;4:1;5:1;6:1;7:1;8:1;9:1;10:1;11:1;12:1"), ("KALK_STORNO_RISIKO_B2C", "0"), ("KALK_STORNO_RISIKO_B2B", "0"),
        ("KALK_SONDEROEFFNUNG_KOSTEN_STD", "0"),
    };

    /// <summary>Entfernt alle Beispielwerte: Artikel, Räume, Beratungsregeln und voreingestellte Richtlinien-/Kalkulationswerte.
    /// Artikel und Räume, die in vorhandenen Vorgängen verwendet werden, werden nur abgeschaltet (nicht gelöscht).
    /// Vorgänge, Verträge, Klauseln und Rechtsdatenbank bleiben unverändert. Rückgabe: Kurzbericht.</summary>
    public static string BeispieleEntfernen(bool erstinstallation = false)
    {
        if (!erstinstallation) Security.Require("RICHTLINIEN");
        var benutzt = new HashSet<int>(Db.AllRows("tblPositionen").Select(p => p.I("LeistungID")));
        int geloescht = 0, aus = 0;
        foreach (var r in Db.AllRows("tblKatalog"))
        {
            if (benutzt.Contains(r.I("ID"))) { if (r.N("Aktiv") == 1) { Db.Update("tblKatalog", r["ID"], new Row { ["Aktiv"] = 0 }); aus++; } }
            else { Db.Delete("tblKatalog", r["ID"]); geloescht++; }
        }
        var raumBenutzt = new HashSet<int>(Db.AllRows("tblVorgaenge").Select(v => v.I("RaumID")));
        int raeume = 0;
        foreach (var r in Db.AllRows("tblRaeume"))
        {
            if (raumBenutzt.Contains(r.I("ID"))) Db.Update("tblRaeume", r["ID"], new Row { ["Aktiv"] = 0 });
            else Db.Delete("tblRaeume", r["ID"]);
            raeume++;
        }
        int regeln = 0;
        foreach (var r in Db.AllRows("tblRegeln")) { Db.Delete("tblRegeln", r["ID"]); regeln++; }
        foreach (var (k, w) in Neutral) Db.SetCfg(k, w);
        foreach (var a in Angebote) Setze(a.Key, false);
        Db.SetCfg("SYS_EINGERICHTET", "0");
        Audit.LogEvent("BEISPIELWERTE_ENTFERNT", "System", "", $"Artikel gelöscht {geloescht}, abgeschaltet {aus}; Räume {raeume}; Regeln {regeln}");
        return $"{geloescht} Beispielartikel gelöscht" + (aus > 0 ? $", {aus} in Vorgängen verwendete Artikel abgeschaltet" : "") + $", {raeume} Räume und {regeln} Beratungsregeln entfernt, Richtlinien und Kalkulationswerte geleert.";
    }

    /// <summary>Entfernt die mit dem Programm ausgelieferten Beispielartikel: Katalogzeilen, die noch dieselbe ID und Bezeichnung wie in
    /// der Erstbefüllung haben. In Vorgängen verwendete Artikel werden nur abgeschaltet (Aktiv = 0); selbst angelegte oder umbenannte
    /// Artikel bleiben. Mehrfach aufrufbar; ohne Rechteprüfung (läuft beim Programmstart). Rückgabe: Anzahl gelöscht / abgeschaltet.</summary>
    public static (int Geloescht, int Abgeschaltet) BeispielartikelEntfernen()
    {
        var benutzt = new HashSet<int>(Db.AllRows("tblPositionen").Select(p => p.I("LeistungID")));
        int geloescht = 0, aus = 0;
        foreach (var s in Seed.Catalog)
        {
            var r = Db.Get("tblKatalog", s.Id);
            if (r == null || r.S("Bezeichnung") != s.Bezeichnung) continue;
            if (benutzt.Contains(s.Id)) { if (r.N("Aktiv") == 1) { Db.Update("tblKatalog", s.Id, new Row { ["Aktiv"] = 0 }); aus++; } }
            else { Db.Delete("tblKatalog", s.Id); geloescht++; }
        }
        if (geloescht + aus > 0) Audit.LogEvent("BEISPIELARTIKEL_ENTFERNT", "System", "", $"gelöscht {geloescht}, abgeschaltet {aus}");
        return (geloescht, aus);
    }

    public static void Abschliessen()
    {
        Db.SetCfg("SYS_EINGERICHTET", "1");
        Audit.LogEvent("EINRICHTUNG_ABGESCHLOSSEN", "System", "", string.Join(", ", Angebote.Where(a => Hat(a.Key)).Select(a => a.Titel)));
    }

    // ---------------------------------------------------------------- Stornostaffel (eine Staffel für alle Kundengruppen)
    public static List<(int Tage, double Prozent)> Storno()
    {
        var res = new List<(int, double)>();
        foreach (var p in Db.Cfg("POL_STORNO_B2C").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var q = p.Split(':');
            if (q.Length == 2) res.Add(((int)Util.ToNum(q[0]), Util.ToNum(q[1])));
        }
        return res;
    }

    /// <summary>Speichert die Stornostaffel (absteigend nach Tagen); leere Liste = keine Stornopauschalen.</summary>
    public static void SetzeStorno(IEnumerable<(int Tage, double Prozent)> stufen)
    {
        var l = stufen.Where(s => s.Prozent > 0).GroupBy(s => s.Tage).Select(g => g.First()).OrderByDescending(s => s.Tage).ToList();
        for (int i = 1; i < l.Count; i++)
            if (l[i].Prozent < l[i - 1].Prozent) throw new AppError("Stornostaffel: Je näher der Termin, desto höher muss der Prozentsatz sein.");
        if (l.Any(s => s.Prozent > 100)) throw new AppError("Stornostaffel: höchstens 100 %.");
        string w = string.Join(";", l.Select(s => $"{s.Tage}:{Util.Str(s.Prozent)}"));
        Db.SetCfg("POL_STORNO_B2C", w);
        Db.SetCfg("POL_STORNO_B2B", w);
    }

    /// <summary>Was vor dem ersten Vertrag noch fehlt (leere Liste = alles Nötige ist eingerichtet).</summary>
    public static List<string> Offen()
    {
        var res = new List<string>();
        if (Db.Cfg("FIRMA_NAME").Trim().Length == 0) res.Add("Firmenname");
        if (Db.Cfg("FIRMA_ANSCHRIFT").Trim().Length == 0) res.Add("Anschrift des Betriebs");
        if (!Db.AllRows("tblKatalog").Any(r => r.N("Aktiv") == 1)) res.Add("mindestens ein Artikel");
        if (Db.Cfg("POL_MELDEFRIST_TAGE").Trim().Length == 0) res.Add("Meldefrist für die verbindliche Personenzahl");
        if (Db.CfgN("POL_ZAHLUNGSZIEL_B2C") <= 0) res.Add("Zahlungsziel");
        return res;
    }
}
