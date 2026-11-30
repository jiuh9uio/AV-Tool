using AVTool.Core;

namespace AVTool.Ui;

public static partial class UiApi
{
    private static readonly string[] SetupTitel = { "Ihr Betrieb", "Was rechnen Sie ab?", "Räume", "Zahlung", "Absage", "Fertig" };
    private static readonly (string Key, string Titel, int Span)[] BetriebFelder =
    {
        ("FIRMA_NAME", "Name des Betriebs (mit Rechtsform)", 6), ("FIRMA_ANSCHRIFT", "Straße, PLZ, Ort", 6), ("FIRMA_VERTRETER", "Vertreten durch", 4),
        ("FIRMA_TELEFON", "Telefon", 4), ("FIRMA_EMAIL", "E-Mail", 4), ("FIRMA_UST_ID", "USt-IdNr. oder Steuernummer", 4),
        ("FIRMA_REGISTER", "Registergericht und -nummer (falls vorhanden)", 8), ("FIRMA_BANK", "Bankverbindung (IBAN)", 6), ("GERICHTSSTAND_ORT", "Ort des Gerichtsstands (für Geschäftskunden)", 6),
    };

    private static FormB ZahlungForm()
    {
        var f = new FormB();
        Dictionary<string, object?> St(string key, string label, int max, int step = 1)
        {
            var x = f.Add(key, "stepper", label, (int)Db.CfgN(key), 4);
            x["max"] = max; x["step"] = step;
            return x;
        }
        f.Section("Bis wann muss die Rechnung bezahlt sein?", "Tage nach Rechnungsdatum.");
        St("POL_ZAHLUNGSZIEL_B2C", "Privatkunden (Tage)", 90);
        St("POL_ZAHLUNGSZIEL_B2B", "Geschäftskunden (Tage)", 90);
        St("POL_ZAHLUNGSZIEL_OEFF", "Öffentliche Einrichtungen (Tage)", 90);
        f.Section("Verlangen Sie eine Anzahlung?", "Der Wert wird bei neuen Vorgängen vorgeschlagen und kann je Vorgang geändert werden.");
        f.Add("POL_ANZAHLUNG_VORBELEGEN", "choice", "Anzahlung", Db.Cfg("POL_ANZAHLUNG_VORBELEGEN") == "1" ? "1" : "0", 6)["opt"] = FormB.Opt(("0", "Nein"), ("1", "Ja, üblicherweise"));
        St("POL_ANZAHLUNG_STANDARD_PROZENT", "Wie viel Prozent?", 100, 5);
        f.Section("Verbindliche Personenzahl", "Bis wann muss der Gast die endgültige Zahl melden, und wie viel weniger Gäste sind ohne Berechnung in Ordnung?");
        St("POL_MELDEFRIST_TAGE", "Endgültige Personenzahl bis … Tage vorher", 60)["span"] = 6;
        St("POL_TOLERANZ_PROZENT", "Kostenfreie Abweichung nach unten (%)", 50)["span"] = 6;
        f.Section("Nur falls zutreffend", "Leer bzw. 0 lassen, wenn Sie das nicht anbieten – dann erscheint dazu nichts im Vertrag.");
        f.Add("POL_KINDER_REGEL", "text", "Kinderpreise (Text für den Vertrag, z. B. »Kinder bis 5 Jahre frei«)", Db.Cfg("POL_KINDER_REGEL"), 12);
        var kork = f.Add("POL_KORKGELD", "num", "Korkgeld je mitgebrachter Flasche", Db.CfgN("POL_KORKGELD"), 4);
        kork["titel"] = "Korkgeld je Flasche in Euro (inkl. MwSt.)"; kork["einheit"] = "€";
        if (Setup.Hat("HOTEL")) St("POL_HOTEL_ABRUFFRIST_TAGE", "Hotelzimmer abrufen bis … Tage vor Anreise", 120)["span"] = 6;
        return f;
    }

    private static object SetupStep(int i)
    {
        object data;
        switch (i)
        {
            case 0:
            {
                var f = new FormB();
                f.Section("Ihr Betrieb", "Diese Angaben stehen im Kopf und Fuß jedes Vertrags.");
                foreach (var (k, t, span) in BetriebFelder) f.Add(k, "text", t, Db.Cfg(k), span);
                data = new { abschnitte = f.Result() };
                break;
            }
            case 1:
                data = new
                {
                    titel = "Was rechnen Sie ab?",
                    hinweis = "Antippen, was auf Ihren Betrieb zutrifft (grün = ja). Alles andere wird im Programm und im Vertrag ausgeblendet. Sie können das jederzeit ändern.",
                    angebote = Setup.Angebote.Select(a => new { key = a.Key, titel = a.Titel, text = a.Text, an = Setup.Hat(a.Key) }).ToList(),
                };
                break;
            case 2:
                data = new
                {
                    titel = "Ihre Räume",
                    hinweis = "Name und höchste Personenzahl – mehr braucht es nicht. Ohne Räume einfach leer lassen.",
                    raeume = Db.AllRows("tblRaeume").Where(r => r.N("Aktiv") == 1).Select(r => new { id = r.I("ID"), name = r.S("Name"), kap = r.I("KapazitaetMax") }).ToList(),
                };
                break;
            case 3:
                data = new { abschnitte = ZahlungForm().Result() };
                break;
            case 4:
            {
                var st = Setup.Storno();
                data = new
                {
                    titel = "Berechnen Sie etwas, wenn der Gast absagt?",
                    hinweis = "Ohne Pauschalen steht dazu nichts im Vertrag; es gilt dann die gesetzliche Regelung.",
                    ja = st.Count > 0,
                    zeilen = Enumerable.Range(0, 5).Select(n => new { tage = n < st.Count ? st[n].Tage : 0, pct = n < st.Count ? (int)st[n].Prozent : 0 }).ToList(),
                    erklaerung = "Zeilen mit 0 % werden nicht verwendet. »0 Tage vorher« bedeutet: bis zum Veranstaltungstag. Je näher der Termin, desto höher der Prozentsatz.",
                    rechtshinweis = "Hinweis: Pauschalen bei Absage sind rechtlich anspruchsvoll. Das Programm prüft sie nur nach hinterlegten Regeln; die Vertragstexte sind ungeprüfte Entwürfe und ersetzen keine Rechtsberatung. Bitte lassen Sie Ihre Staffel anwaltlich prüfen.",
                };
                break;
            }
            default:
            {
                i = 5;
                var offen = Setup.Offen();
                var an = Setup.Angebote.Where(a => Setup.Hat(a.Key)).Select(a => a.Titel).ToList();
                var r = Db.AllRows("tblRaeume").Where(x => x.N("Aktiv") == 1).Select(x => x.S("Name")).ToList();
                data = new
                {
                    titel = "Zusammenfassung",
                    zeilen = new[]
                    {
                        new { k = "Sie rechnen ab", v = an.Count > 0 ? string.Join(", ", an) : "noch nichts ausgewählt" },
                        new { k = "Räume", v = r.Count > 0 ? string.Join(", ", r) : "keine" },
                        new { k = "Absage", v = Setup.Storno().Count > 0 ? string.Join(" · ", Setup.Storno().Select(s => $"bis {s.Tage} Tage vorher {s.Prozent:0} %")) : "keine Pauschalen" },
                        new { k = "Artikel", v = Db.AllRows("tblKatalog").Count(x => x.N("Aktiv") == 1).ToString() },
                    },
                    offen = offen.Count > 0 ? "Noch offen: " + string.Join(", ", offen) + "." : "",
                    hinweis = "Als Nächstes legen Sie unter »Artikel & Preise« Ihre Speisen, Getränke und Leistungen an. Die Einrichtung können Sie jederzeit unter Einstellungen wieder öffnen.",
                };
                break;
            }
        }
        return new
        {
            schritt = i, titel = SetupTitel, data,
            weiter = i == SetupTitel.Length - 1 ? "Einrichtung abschließen" : "Weiter:  " + SetupTitel[i + 1],
        };
    }

    private static void SetupSave(int i, A d)
    {
        void S(string k, object w) { if (Db.Cfg(k) != Util.Str(w)) Db.SetCfg(k, w); }
        switch (i)
        {
            case 0:
                foreach (var (k, _, _) in BetriebFelder)
                    if (d.Has(k) && d.S(k).Trim() != Db.Cfg(k)) Db.SetCfg(k, d.S(k).Trim());
                break;
            case 1:
                foreach (var a in Setup.Angebote)
                    if (d.Has(a.Key) && Setup.Hat(a.Key) != d.B(a.Key)) Setup.Setze(a.Key, d.B(a.Key));
                break;
            case 2:
                foreach (var z in d.Arr("zeilen"))
                {
                    var id = z.I("id");
                    var n = z.S("name").Trim();
                    var kap = Math.Max(0, z.I("kap"));
                    if (id == 0) { if (n.Length > 0 && !z.B("weg")) Db.Insert("tblRaeume", new Row { ["ID"] = Db.NextId("tblRaeume"), ["Name"] = n, ["KapazitaetMax"] = kap, ["Aktiv"] = 1 }); }
                    else if (Db.Get("tblRaeume", id) == null) continue;
                    else if (z.B("weg") || n.Length == 0) Db.Update("tblRaeume", id, new Row { ["Aktiv"] = 0 });
                    else Db.Update("tblRaeume", id, new Row { ["Name"] = n, ["KapazitaetMax"] = kap });
                }
                break;
            case 3:
            {
                if (!d.Has("POL_ZAHLUNGSZIEL_B2C")) break;
                int anz = d.I("POL_ANZAHLUNG_STANDARD_PROZENT"), mf = d.I("POL_MELDEFRIST_TAGE"), tol = d.I("POL_TOLERANZ_PROZENT");
                S("POL_ZAHLUNGSZIEL_B2C", d.I("POL_ZAHLUNGSZIEL_B2C")); S("POL_ZAHLUNGSZIEL_B2B", d.I("POL_ZAHLUNGSZIEL_B2B")); S("POL_ZAHLUNGSZIEL_OEFF", d.I("POL_ZAHLUNGSZIEL_OEFF"));
                S("POL_ANZAHLUNG_VORBELEGEN", d.S("POL_ANZAHLUNG_VORBELEGEN") == "1" && anz > 0 ? "1" : "0"); S("POL_ANZAHLUNG_STANDARD_PROZENT", anz);
                S("POL_MELDEFRIST_TAGE", mf > 0 ? mf.ToString() : ""); S("POL_TOLERANZ_PROZENT", mf > 0 ? tol.ToString() : "");
                S("POL_KINDER_REGEL", d.S("POL_KINDER_REGEL").Trim()); S("POL_KORKGELD", d.N("POL_KORKGELD"));
                if (Setup.Hat("HOTEL") && d.Has("POL_HOTEL_ABRUFFRIST_TAGE")) { var ab = d.I("POL_HOTEL_ABRUFFRIST_TAGE"); S("POL_HOTEL_ABRUFFRIST_TAGE", ab > 0 ? ab.ToString() : ""); }
                break;
            }
            case 4:
                if (!d.Has("zeilen")) break;
                Setup.SetzeStorno(d.B("ja") ? d.Arr("zeilen").Select(z => (z.I("tage"), (double)z.I("pct"))).ToList() : Array.Empty<(int, double)>());
                break;
        }
    }

    private static void RegSetup()
    {
        // Ein Aufruf je Schritt: (optional) aktuellen Schritt speichern, dann den gewünschten Schritt liefern bzw. abschließen.
        M["setup.open"] = a =>
        {
            Security.Require("RICHTLINIEN");
            if (a.Has("save")) SetupSave(a.Obj("save").I("schritt"), a.Obj("save").Obj("daten"));
            if (a.B("abschliessen")) { Setup.Abschliessen(); return new { fertig = true, session = (object?)Session(), step = (object?)null }; }
            if (a.B("schliessen")) return new { fertig = true, session = (object?)Session(), step = (object?)null };
            return new { fertig = false, session = (object?)null, step = (object?)SetupStep(Math.Clamp(a.I("schritt"), 0, 5)) };
        };

        M["setup.reset"] = a =>
        {
            Security.Require("RICHTLINIEN");
            var meldung = "";
            switch (a.S("wahl"))
            {
                case "BEISPIELE":
                    Backup.BackupNow();
                    meldung = Setup.BeispieleEntfernen();
                    break;
                case "NEU":
                    var alt = Host.StartFresh();
                    _kundenVid = "";
                    meldung = "Neue, leere Datenbank angelegt. Sie sind als Administrator angemeldet (PIN 0000 – bitte ändern).\n\nBisherige Datenbank: " + alt;
                    break;
            }
            return new { meldung, session = Session() };
        };
    }
}
