"""Pricing Engine: regelbasierte, deterministische Wirtschaftlichkeitsrechnung.

Alle Parameter stammen aus tblConfig (Gruppe Kalkulation/Richtlinie) und tblRaeume.
Ergebnisse sind ausschliesslich intern und erscheinen nie im Kundenvertrag.
"""
import datetime
import math

from . import audit, db
from .util import AppError, ceil, dauer_std, fmt_euro, fmt_num, fmt_pct, nz, round2, round_up, time_min, to_num


def _n(x):
    from .agreement import n_str
    return n_str(x)


def _saison_faktor(monat):
    f = 1.0
    for p in db.cfg("KALK_SAISON").split(";"):
        q = p.split(":")
        if len(q) == 2 and int(to_num(q[0])) == monat:
            f = to_num(q[1])
    return f


def _gaeste_pro_service(serviceform):
    s = nz(serviceform).lower()[:3]
    if s == "men":
        g = db.cfgn("KALK_GAESTE_PRO_SERVICE_MENUE")
    elif s in ("a-l", "à-l", "ala"):
        g = db.cfgn("KALK_GAESTE_PRO_SERVICE_ALACARTE")
    elif s == "tag":
        g = db.cfgn("KALK_GAESTE_PRO_SERVICE_TAGUNG")
    else:
        g = db.cfgn("KALK_GAESTE_PRO_SERVICE_BUFFET")
    return g if g > 0 else 20


def _alt_umsatz_tag(raum, d):
    wd = d.weekday()
    if wd <= 3:
        return raum["AltUmsatzMoDo"]
    if wd <= 5:
        return raum["AltUmsatzFrSa"]
    return raum["AltUmsatzSo"]


def sonder_stunden(beginn, ende):
    """Stunden der Veranstaltung ausserhalb der regulaeren Oeffnungszeit."""
    a, b = time_min(beginn), time_min(ende)
    o1, o2 = time_min(db.cfg("KALK_OEFFNUNG_VON")), time_min(db.cfg("KALK_OEFFNUNG_BIS"))
    if a < 0 or b < 0 or o1 < 0 or o2 < 0:
        return 0.0
    if b <= a:
        b += 1440
    if o2 <= o1:
        o2 += 1440
    innen = 0
    if b > o1 and a < o2:
        innen = min(b, o2) - max(a, o1)
    return ((b - a) - innen) / 60.0


def calculate(vid):
    """Vollstaendige Kalkulation eines Vorgangs. Rueckgabe: Kennzahlen als dict."""
    from . import agreement, catalog
    v = agreement.get_vorgang(vid)
    t = catalog.totals(vid)
    k = agreement.kunde_of(vid)
    personen = v["Personen"]
    mp = v["MindestPersonen"] if v["MindestPersonen"] > 0 else personen
    dauer = dauer_std(v["Beginn"], v["Ende"])
    if dauer <= 0:
        dauer = 5
    beleg = dauer_std(nz(v["AufbauAb"], v["Beginn"]), nz(v["AbbauBis"], v["Ende"]))
    if beleg < dauer:
        beleg = dauer + 2
    vorb = db.cfgn("KALK_VORBEREITUNG_STD")
    q = db.cfgn("POL_MIN_DB_PROZENT") / 100
    datum = v["Datum"]

    n_service = n_kueche = 0
    if personen > 0:
        n_service = ceil(personen / _gaeste_pro_service(v["Serviceform"]))
    if t["NettoFB"] > 0 and personen > 0:
        gpk = db.cfgn("KALK_GAESTE_PRO_KOCH")
        n_kueche = ceil(personen / (gpk if gpk > 0 else 40))
    if nz(v["Serviceform"]).lower() == "ohne":
        n_service = 1 if personen > 0 else 0
        n_kueche = 0
    personal = n_service * (dauer + vorb) * db.cfgn("KALK_LOHN_SERVICE") + n_kueche * (dauer * 0.5 + vorb) * db.cfgn("KALK_LOHN_KUECHE")

    reinigung = db.cfgn("KALK_REINIGUNG_PAUSCHAL") + db.cfgn("KALK_REINIGUNG_PRO_PERSON") * personen
    energie = beleg * db.cfgn("KALK_ENERGIE_STUNDE")
    s_std = sonder_stunden(v["Beginn"], v["Ende"])
    sonder = s_std * db.cfgn("KALK_SONDEROEFFNUNG_KOSTEN_STD")

    oeff = dauer_std(db.cfg("KALK_OEFFNUNG_VON"), db.cfg("KALK_OEFFNUNG_BIS"))
    if oeff <= 0:
        oeff = 12
    saison = 1.0
    alt_umsatz = 0.0
    raum = db.get("tblRaeume", v["RaumID"]) if v["RaumID"] else None
    if datum:
        saison = _saison_faktor(datum.month)
        if v["Exklusiv"] == 1:
            for r in db.all_rows("tblRaeume"):
                if r["Aktiv"] == 1:
                    alt_umsatz += _alt_umsatz_tag(r, datum)
        elif raum:
            alt_umsatz = _alt_umsatz_tag(raum, datum)
    anteil = min(1.0, beleg / oeff)
    alt_umsatz = alt_umsatz * saison * anteil
    opp = alt_umsatz * db.cfgn("KALK_ALT_DB_QUOTE") / 100

    p = db.cfgn("KALK_STORNO_RISIKO_B2C" if k.get("Typ") == "B2C" else "KALK_STORNO_RISIKO_B2B") / 100
    tage = (datum - datetime.date.today()).days if datum else 0
    if tage > 180:
        p *= 1.5
    risiko = max(0.0, p * (opp + 0.2 * t["Kosten"]) * (1 - v["AnzahlungProzent"] / 100))

    umsatz = t["Netto"]
    kosten = t["Kosten"]
    db1 = umsatz - kosten
    db2 = db1 - personal - reinigung - energie - sonder
    db3 = db2 - opp - risiko

    warn = ""
    kap = raum["KapazitaetMax"] if raum else 0
    if kap > 0 and personen > kap:
        warn += "Personenzahl (%s) übersteigt die Raumkapazität (%s). " % (_n(personen), _n(kap))
    if kap > 0 and 0 < personen < kap * 0.4 and v["Exklusiv"] == 0:
        warn += "Raum nur zu %s ausgelastet - kleineren Raum prüfen. " % fmt_pct(personen / kap * 100)

    c = {
        "Umsatz": round2(umsatz), "UmsatzFB": t["NettoFB"], "UmsatzRaum": t["NettoRaum"], "Wareneinsatz": round2(kosten),
        "ServiceKraefte": n_service, "KuechenKraefte": n_kueche, "Personalkosten": round2(personal), "Reinigung": round2(reinigung),
        "Energie": round2(energie), "Sonderoeffnung": round2(sonder), "SonderStunden": s_std, "Alternativumsatz": round2(alt_umsatz),
        "Opportunitaet": round2(opp), "Saisonfaktor": saison, "Stornorisiko": round2(risiko), "DB1": round2(db1), "DB2": round2(db2),
        "DB3": round2(db3), "DBQuote": round2(db3 / umsatz * 100) if umsatz > 0 else 0.0, "ZielQuote": q * 100, "Dauer": dauer,
        "Belegung": beleg, "Personen": personen, "MindestPersonen": mp,
        "Fixkosten": round2(personal + reinigung + energie + sonder + opp + risiko),
        "PreisuntergrenzeKurz": round2(kosten + personal + reinigung + energie + sonder),
        "PreisuntergrenzeLang": round2(kosten + personal + reinigung + energie + sonder + opp + risiko),
        "Fehlbetrag": 0.0,
    }
    if q < 1:
        c["Fehlbetrag"] = round2((q * umsatz - db3) / (1 - q)) if (q * umsatz - db3) > 0 else 0.0
    if umsatz <= 0:
        c["Bewertung"] = "OFFEN"
    elif db3 / umsatz >= q - 0.00001:
        c["Bewertung"] = "RENTABEL"
    elif db3 >= 0:
        c["Bewertung"] = "GRENZWERTIG"
    else:
        c["Bewertung"] = "UNRENTABEL"
    c["Warnung"] = warn.strip()
    return c


def _vorschlag(modell, titel, miete, mindest, pp, anrechnung, dbeitrag, umsatz, text, machbar=True):
    return {"Modell": modell, "Titel": titel, "Raummiete": round2(miete), "Mindestumsatz": round2(mindest), "PauschalePP": round2(pp),
            "Anrechnung": anrechnung, "DB": round2(dbeitrag), "DBQuote": round2(dbeitrag / umsatz * 100) if umsatz > 0 else 0.0,
            "Begruendung": text, "Machbar": 1 if machbar else 0}


def suggestions(vid):
    """Sieben Abrechnungsmodelle mit Vorschlagswerten, erwartetem Deckungsbeitrag und Begruendung."""
    from . import agreement
    res = []
    c = calculate(vid)
    v = agreement.get_vorgang(vid)
    q = c["ZielQuote"] / 100
    U0 = c["Umsatz"] - c["UmsatzRaum"]
    WE = c["Wareneinsatz"]
    F = c["Fixkosten"]
    E0 = U0 - WE - F
    ufb = c["UmsatzFB"]
    mp = c["MindestPersonen"]
    pol_ex = db.cfgn("POL_MINDESTUMSATZ_EXKLUSIV")
    grund = ("Basis: Umsatz ohne Raummiete %s, Wareneinsatz/Selbstkosten %s, Personal %s, Reinigung/Energie/Sonderöffnung %s, "
             "entgangener Deckungsbeitrag aus Alternativgeschäft %s (Saisonfaktor %s), Stornorisiko %s. Ziel-Deckungsbeitrag %s."
             % (fmt_euro(U0), fmt_euro(WE), fmt_euro(c["Personalkosten"]), fmt_euro(c["Reinigung"] + c["Energie"] + c["Sonderoeffnung"]),
                fmt_euro(c["Opportunitaet"]), fmt_num(c["Saisonfaktor"], 2), fmt_euro(c["Stornorisiko"]), fmt_pct(q * 100)))

    # 1 Feste Raummiete
    R1 = round_up((q * U0 - E0) / (1 - q), 10) if q < 1 else 0.0
    if R1 < 0:
        R1 = 0.0
    if R1 == 0:
        t = "Der Ziel-Deckungsbeitrag wird bereits ohne Raummiete erreicht; eine Raummiete ist wirtschaftlich nicht erforderlich. " + grund
    else:
        t = ("Eine feste Raummiete von %s netto schließt die Lücke zum Ziel-Deckungsbeitrag unabhängig vom tatsächlichen Verzehr. "
             % fmt_euro(R1)) + grund
    res.append(_vorschlag(1, "Feste Raummiete", R1, 0, 0, 0, E0 + R1, U0 + R1, t))

    # 2 Mindestumsatz ohne Raummiete
    m0 = (U0 - WE) / U0 if U0 > 0 else 0.0
    if m0 > q + 0.01:
        MU = round_up(F / (m0 - q), 50)
        if v["Exklusiv"] == 1 and MU < pol_ex:
            MU = pol_ex
        dbeitrag = U0 * m0 - F
        if MU > U0:
            dbeitrag += MU - U0
        t = ("Bei einer Rohmarge der gewählten Leistungen von %s deckt ein Mindestumsatz von %s netto die veranstaltungsbezogenen Kosten "
             "und den Ziel-Deckungsbeitrag. " % (fmt_pct(m0 * 100), fmt_euro(MU))
             + ("Der erwartete Umsatz liegt darunter; die Differenz würde nachberechnet. " if MU > U0 else "Der erwartete Umsatz liegt darüber. ")
             + grund)
        res.append(_vorschlag(2, "Mindestumsatz ohne Raummiete", 0, MU, 0, 0, dbeitrag, max(MU, U0), t))
    else:
        MU = round_up(U0 * 1.2, 50)
        res.append(_vorschlag(2, "Mindestumsatz ohne Raummiete", 0, 0, 0, 0, E0, U0,
                              "Nicht empfehlenswert: Die Rohmarge der gewählten Leistungen (%s) liegt nicht ausreichend über dem "
                              "Ziel-Deckungsbeitrag; ein Mindestumsatz allein kann die Fixkosten nicht decken. " % fmt_pct(m0 * 100) + grund, False))

    # 3 Raummiete mit Mindestumsatz
    MU3 = math.floor(ufb * 0.9 / 50) * 50
    if v["Exklusiv"] == 1 and MU3 < pol_ex:
        MU3 = pol_ex
    t = ("Kombination: Der Mindestumsatz von %s netto sichert rund 90 %% des erwarteten Speisen- und Getränkeumsatzes gegen sinkende "
         "Teilnehmerzahlen ab; die Raummiete von %s netto deckt die verbleibende Lücke. " % (fmt_euro(MU3), fmt_euro(R1))) + grund
    res.append(_vorschlag(3, "Raummiete mit Mindestumsatz", R1, MU3, 0, 0, E0 + R1, U0 + R1, t))

    # 4 Personenbezogene Veranstaltungspauschale
    if mp > 0 and q < 1:
        pp = round_up((WE + F) / (1 - q) / mp, 0.5)
        t = ("Vollkosten (%s) zuzüglich Ziel-Deckungsbeitrag, verteilt auf die garantierte Mindestpersonenzahl von %s: %s netto je Person. "
             "Abrechnung mindestens der garantierten Personenzahl. " % (fmt_euro(WE + F), _n(mp), fmt_euro(pp))) + grund
        res.append(_vorschlag(4, "Personenbezogene Veranstaltungspauschale", 0, 0, pp, 0, pp * mp - WE - F, pp * mp, t))
    else:
        res.append(_vorschlag(4, "Personenbezogene Veranstaltungspauschale", 0, 0, 0, 0, E0, U0, "Nicht berechenbar: Personenzahl fehlt.", False))

    # 5 Zeitabhaengige Raummiete
    raum = db.get("tblRaeume", v["RaumID"]) if v["RaumID"] else None
    min_std = raum["GrundmieteStunde"] if raum else 0
    std = round_up(R1 / c["Belegung"], 5) if c["Belegung"] > 0 else 0.0
    if std < min_std:
        std = min_std
    t = ("Raummiete je angefangene Belegungsstunde (inkl. Auf- und Abbau, %s Std.): %s netto; mindestens der Grundstundensatz des Raums. "
         "Verlängerungen erhöhen die Miete automatisch. " % (fmt_num(c["Belegung"], 1), fmt_euro(std))) + grund
    res.append(_vorschlag(5, "Zeitabhängige Raummiete", std * c["Belegung"], 0, 0, 0, E0 + std * c["Belegung"], U0 + std * c["Belegung"], t))

    # 6 Umsatzabhaengige Anrechnung der Raummiete
    f_raum = c["Opportunitaet"] + c["Reinigung"] + c["Energie"]
    R6 = round_up(f_raum / (1 - q), 10) if q < 1 else 0.0
    if R6 < R1:
        R6 = R1
    dbeitrag = E0 + R6 if ufb < MU else E0
    t = ("Raummiete %s netto (raumbezogene Kosten: entgangenes Alternativgeschäft, Reinigung, Energie). Sie entfällt, wenn der Speisen- und "
         "Getränkeumsatz den Schwellenwert von %s netto erreicht. Anreiz für höheren Verzehr bei gleichzeitiger Absicherung. "
         % (fmt_euro(R6), fmt_euro(MU))) + grund
    res.append(_vorschlag(6, "Umsatzabhängige Anrechnung der Raummiete", R6, MU, 0, 1, dbeitrag, U0 + (R6 if ufb < MU else 0), t))

    # 7 Individuelle Mischkalkulation (aktueller Stand des Vorgangs)
    ist = c["DB3"]
    if v["Mindestumsatz"] > ufb:
        ist += v["Mindestumsatz"] - ufb
    t = ("Aktuell erfasste Konditionen: Raummiete %s netto, Mindestumsatz %s netto, Rabatt %s. Ergebnis: %s. Preisuntergrenze kurzfristig %s, "
         "langfristig %s netto." % (fmt_euro(c["UmsatzRaum"]), fmt_euro(v["Mindestumsatz"]), fmt_pct(v["RabattProzent"]), c["Bewertung"],
                                    fmt_euro(c["PreisuntergrenzeKurz"]), fmt_euro(c["PreisuntergrenzeLang"])))
    res.append(_vorschlag(7, "Individuelle Mischkalkulation", c["UmsatzRaum"], v["Mindestumsatz"], 0, int(v["Anrechnung"]), ist, c["Umsatz"], t))
    return res


def empfehlungen(vid):
    """Ergaenzende Empfehlungen: Anzahlung, Personalpauschale, Verlaengerungsgebuehr, Preisuntergrenzen."""
    from . import agreement, catalog
    c = calculate(vid)
    t = catalog.totals(vid)
    k = agreement.kunde_of(vid)
    q = c["ZielQuote"] / 100
    brutto = t["Brutto"]
    anz = db.cfgn("POL_ANZAHLUNG_STANDARD_PROZENT")
    if brutto > 0 and (c["Wareneinsatz"] + c["Opportunitaet"]) / brutto * 100 > anz:
        anz = round_up((c["Wareneinsatz"] + c["Opportunitaet"]) / brutto * 100, 5)
    max_b2c = db.cfgn("POL_ANZAHLUNG_MAX_B2C")
    if k.get("Typ") == "B2C" and anz > max_b2c:
        anz = max_b2c
    if anz > 80:
        anz = 80
    verl = pers = 0.0
    if q < 1 and c["Belegung"] > 0:
        verl = round_up((c["ServiceKraefte"] * db.cfgn("KALK_LOHN_SERVICE") + db.cfgn("KALK_ENERGIE_STUNDE")
                         + db.cfgn("KALK_SONDEROEFFNUNG_KOSTEN_STD") + c["Opportunitaet"] / c["Belegung"]) / (1 - q), 10)
        pers = round_up(db.cfgn("KALK_LOHN_SERVICE") / (1 - q), 1)
    return {
        "AnzahlungProzent": anz,
        "AnzahlungText": "Empfohlene Anzahlung %s (%s): sichert Wareneinsatz und entgangenes Alternativgeschäft ab; bei Verbrauchern auf %s begrenzt."
                         % (fmt_pct(anz), fmt_euro(round2(brutto * anz / 100)), fmt_pct(max_b2c)),
        "Verlaengerungsstunde": verl,
        "VerlaengerungText": "Verlängerungsgebühr je angefangene Stunde mindestens %s netto (Personal %d Kräfte, Energie, Betrieb außerhalb der "
                             "Öffnungszeit, anteiliges Alternativgeschäft, Ziel-Deckungsbeitrag)." % (fmt_euro(verl), c["ServiceKraefte"]),
        "PersonalStunde": pers,
        "PersonalText": "Personalpauschale je zusätzlicher Servicekraft und Stunde mindestens %s netto." % fmt_euro(pers),
        "PreisuntergrenzeKurz": c["PreisuntergrenzeKurz"],
        "PreisuntergrenzeLang": c["PreisuntergrenzeLang"],
        "UntergrenzeText": "Preisuntergrenze kurzfristig (variable Kosten) %s netto; langfristig (inkl. Alternativgeschäft und Risiko) %s netto."
                           % (fmt_euro(c["PreisuntergrenzeKurz"]), fmt_euro(c["PreisuntergrenzeLang"])),
    }


def apply_suggestion(vid, s):
    """Uebernimmt einen Vorschlag in den Vorgang (Raummiete als individuelle Position, Mindestumsatz, Modell)."""
    from . import agreement, catalog
    v = agreement.get_vorgang(vid)
    if s["Modell"] == 7:
        return
    if s["Machbar"] != 1:
        raise AppError("Dieses Modell ist für den Vorgang nicht empfehlenswert und kann nicht übernommen werden.")
    for p in catalog.positions(vid):
        if p["Kategorie"] == "Raummieten":
            catalog.remove_position(p["ID"])
    ust = db.cfgn("KALK_UST_STANDARD")
    if s["Raummiete"] > 0:
        catalog.set_individuelle_position(vid, "Raummieten", "Raummiete", s["Raummiete"], ust)
    if s["PauschalePP"] > 0:
        catalog.set_individuelle_position(vid, "Veranstaltungspauschalen", "Veranstaltungspauschale je Person", s["PauschalePP"], ust,
                                          v["MindestPersonen"] if v["MindestPersonen"] > 0 else v["Personen"], "Person")
    v["Mindestumsatz"] = s["Mindestumsatz"]
    v["Anrechnung"] = s["Anrechnung"]
    v["Abrechnungsmodell"] = s["Modell"]
    agreement.save_vorgang(v)
    audit.log_event("KALKULATION_UEBERNOMMEN", "Vorgang", vid, "Modell %d: %s" % (s["Modell"], s["Titel"]))


def report(vid):
    """Textdarstellung der internen Kalkulation (nur interner Modus)."""
    c = calculate(vid)
    z = ["INTERNE KALKULATION - nicht für den Kunden bestimmt", "",
         "Nettoumsatz gesamt:           " + fmt_euro(c["Umsatz"]),
         "  davon Speisen/Getränke:     " + fmt_euro(c["UmsatzFB"]),
         "  davon Raum:                 " + fmt_euro(c["UmsatzRaum"]),
         "Wareneinsatz/Selbstkosten:   -" + fmt_euro(c["Wareneinsatz"]),
         "Deckungsbeitrag I:            " + fmt_euro(c["DB1"]),
         "Personal (%d Service, %d Küche): -%s" % (c["ServiceKraefte"], c["KuechenKraefte"], fmt_euro(c["Personalkosten"])),
         "Reinigung:                   -" + fmt_euro(c["Reinigung"]),
         "Energie/Betrieb (%s Std.): -%s" % (fmt_num(c["Belegung"], 1), fmt_euro(c["Energie"])),
         "Sonderöffnung (%s Std.): -%s" % (fmt_num(c["SonderStunden"], 1), fmt_euro(c["Sonderoeffnung"])),
         "Deckungsbeitrag II:           " + fmt_euro(c["DB2"]),
         "Entgangener Alternativumsatz: %s (Saisonfaktor %s)" % (fmt_euro(c["Alternativumsatz"]), fmt_num(c["Saisonfaktor"], 2)),
         "  entgangener DB daraus:     -" + fmt_euro(c["Opportunitaet"]),
         "Stornorisiko (Erwartungswert): -" + fmt_euro(c["Stornorisiko"]),
         "Ergebnis (DB III):            %s = %s vom Umsatz" % (fmt_euro(c["DB3"]), fmt_pct(c["DBQuote"])),
         "Ziel-Deckungsbeitrag:         " + fmt_pct(c["ZielQuote"]),
         "Fehlbetrag zum Ziel:          " + fmt_euro(c["Fehlbetrag"]),
         "Bewertung:                    " + c["Bewertung"]]
    if c["Warnung"]:
        z.append("Hinweis: " + c["Warnung"])
    return "\n".join(z) + "\n"
