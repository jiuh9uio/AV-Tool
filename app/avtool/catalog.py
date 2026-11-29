"""Catalog Engine: Leistungskatalog, Positionen eines Vorgangs, Kombinations- und Ausschlussregeln, Summen."""
from . import audit, db
from .util import AppError, ceil, dauer_std, fmt_euro, fmt_pct, round2, to_num

KAT_FB = ["Speisen", "Getränkepauschalen", "Tagungspauschalen", "Veranstaltungspauschalen"]
KAT_RAUM = ["Raummieten", "Exklusive Raumnutzung"]
KAT_PAUSCHALE = ["Tagungspauschalen", "Veranstaltungspauschalen"]
KATEGORIEN = ["Raummieten", "Exklusive Raumnutzung", "Mindestumsätze", "Tagungspauschalen", "Veranstaltungspauschalen", "Speisen",
              "Getränkepauschalen", "Servicepersonal", "Küchenpersonal", "Technik", "Reinigung", "Dekoration", "Aufbau und Abbau",
              "Verlängerungsstunden", "Sonderöffnungszeiten", "Fremdleistungen", "Individuelle Zusatzleistungen"]


def _n(x):
    from .agreement import n_str
    return n_str(x)


def _ids(regel):
    return [x.strip() for x in str(regel or "").replace(",", "|").split("|") if x.strip()]


def get_item(item_id):
    it = db.get("tblKatalog", item_id)
    if it is None:
        raise AppError("Leistung %s nicht im Katalog" % item_id)
    return it


def save_item(d):
    """Speichert eine Katalogleistung; berechnet den Bruttopreis und prueft die Mindestmarge. Rueckgabe: Warnhinweis oder ''."""
    d = dict(d)
    if not d.get("Bezeichnung"):
        raise AppError("Bezeichnung fehlt")
    if d.get("Kategorie") not in KATEGORIEN:
        raise AppError("Unbekannte Kategorie: %s" % d.get("Kategorie"))
    netto = to_num(d.get("NettoVK"))
    d["BruttoVK"] = round2(netto * (1 + to_num(d.get("UStSatz")) / 100))
    if not d.get("Einheit"):
        d["Einheit"] = "Pauschal"
    if to_num(d.get("Mindestmenge")) <= 0:
        d["Mindestmenge"] = 1
    warn = ""
    if netto > 0:
        marge = (netto - to_num(d.get("Selbstkosten"))) / netto * 100
        if marge < to_num(d.get("Mindestmarge")) - 0.005:
            warn = "Marge %s unterschreitet die Mindestmarge von %s." % (fmt_pct(marge), fmt_pct(to_num(d.get("Mindestmarge"))))
    if to_num(d.get("ID")) == 0:
        d["ID"] = db.next_id("tblKatalog")
        if d.get("Aktiv") in (None, ""):
            d["Aktiv"] = 1
        db.insert("tblKatalog", d)
        audit.log_event("KATALOG_NEU", "Leistung", int(d["ID"]), d["Bezeichnung"])
    else:
        if db.get("tblKatalog", d["ID"]) is None:
            raise AppError("Leistung nicht gefunden")
        db.update("tblKatalog", d["ID"], d)
        audit.log_event("KATALOG_GEAENDERT", "Leistung", int(to_num(d["ID"])), d["Bezeichnung"] + " netto " + fmt_euro(netto))
    return warn


def catalog_rows(kategorie="", suche="", nur_schnellwahl=False):
    """Aktive Katalogleistungen, gefiltert nach Kategorie ('' = alle), Suchtext und Schnellwahl."""
    res = []
    for r in db.all_rows("tblKatalog", order="ID"):
        if r["Aktiv"] != 1:
            continue
        if kategorie and r["Kategorie"] != kategorie:
            continue
        if nur_schnellwahl and r["Schnellwahl"] != 1:
            continue
        if suche and suche.lower() not in (r["Bezeichnung"] + " " + r["Beschreibung"] + " " + r["Kategorie"]).lower():
            continue
        res.append(r)
    return res


def positions(vid):
    return db.find("tblPositionen", order="ID", VorgangID=vid)


def _has_leistung(vid, regel):
    ids = _ids(regel)
    return any(str(int(p["LeistungID"])) in ids for p in positions(vid))


def _default_menge(it, v):
    if it["Einheit"] == "Person":
        m = to_num(v.get("Personen"))
    elif it["Einheit"] == "Stunde":
        m = ceil(dauer_std(v.get("Beginn"), v.get("Ende")))
    else:
        m = 1
    if it["Kategorie"] in ("Verlängerungsstunden", "Sonderöffnungszeiten"):
        m = 1
    if m < it["Mindestmenge"]:
        m = it["Mindestmenge"]
    return m if m > 0 else 1


def add_position(vid, leistung_id, menge=0):
    """Fuegt eine Katalogleistung hinzu (menge = 0: Standardmenge). Rueckgabe: Hinweistext. Ausschlussregeln -> AppError."""
    from . import agreement
    it = get_item(leistung_id)
    v = agreement.get_vorgang(vid)
    if it["Ausschlussregeln"] and _has_leistung(vid, it["Ausschlussregeln"]):
        raise AppError("»%s« kann nicht mit einer bereits gewählten Leistung kombiniert werden (Ausschlussregel)." % it["Bezeichnung"])
    for p in positions(vid):
        k = db.get("tblKatalog", p["LeistungID"])
        if k and str(int(leistung_id)) in _ids(k["Ausschlussregeln"]):
            raise AppError("»%s« ist durch »%s« ausgeschlossen." % (it["Bezeichnung"], k["Bezeichnung"]))
    if it["Kategorie"] == "Mindestumsätze":
        v["Mindestumsatz"] = it["NettoVK"]
        agreement.save_vorgang(v)
        return "Mindestumsatz %s netto wurde als Vertragsbedingung übernommen." % fmt_euro(it["NettoVK"])
    hinweis = ""
    if menge <= 0:
        menge = _default_menge(it, v)
    if menge < it["Mindestmenge"]:
        hinweis = "Mindestmenge %s %s - Menge wurde angehoben. " % (_n(it["Mindestmenge"]), it["Einheit"])
        menge = it["Mindestmenge"]
    for p in positions(vid):
        if int(p["LeistungID"]) == int(leistung_id):
            if it["Einheit"] in ("Stück", "Stunde", "Flasche"):
                db.update("tblPositionen", p["ID"], {"Menge": p["Menge"] + 1})
                return hinweis
            return "»%s« ist bereits ausgewählt." % it["Bezeichnung"]
    if it["Kombinationsregeln"] and not _has_leistung(vid, it["Kombinationsregeln"]):
        hinweis += "Diese Leistung setzt eine weitere Leistung voraus (Kombinationsregel) - bitte ergänzen. "
    db.insert("tblPositionen", dict(VorgangID=vid, LeistungID=leistung_id, Kategorie=it["Kategorie"], Bezeichnung=it["Bezeichnung"],
                                    Menge=menge, Einheit=it["Einheit"], EinzelNetto=it["NettoVK"], UStSatz=it["UStSatz"],
                                    SelbstkostenEinheit=it["Selbstkosten"], Hinweis=it["Beschreibung"]))
    audit.log_event("POSITION_NEU", "Vorgang", vid, "%s x %s" % (it["Bezeichnung"], _n(menge)))
    return hinweis


def set_individuelle_position(vid, kategorie, bezeichnung, netto, ust, menge=1, einheit="Pauschal", kosten=0):
    """Individuelle Position (z. B. kalkulierte Raummiete). Ersetzt eine vorhandene individuelle Position derselben Kategorie."""
    ziel = None
    for p in positions(vid):
        if p["Kategorie"] == kategorie and p["LeistungID"] == 0:
            ziel = p["ID"]
    if netto <= 0:
        if ziel:
            db.delete("tblPositionen", ziel)
        return
    d = dict(VorgangID=vid, LeistungID=0, Kategorie=kategorie, Bezeichnung=bezeichnung, Menge=menge, Einheit=einheit,
             EinzelNetto=netto, UStSatz=ust, SelbstkostenEinheit=kosten)
    if ziel:
        db.update("tblPositionen", ziel, d)
    else:
        db.insert("tblPositionen", d)
    audit.log_event("POSITION_INDIVIDUELL", "Vorgang", vid, bezeichnung + " " + fmt_euro(netto))


def set_menge(pos_id, menge):
    p = db.get("tblPositionen", pos_id)
    if not p:
        return
    if menge <= 0:
        remove_position(pos_id)
        return
    k = db.get("tblKatalog", p["LeistungID"])
    if k and menge < k["Mindestmenge"]:
        menge = k["Mindestmenge"]
    db.update("tblPositionen", pos_id, {"Menge": menge})


def remove_position(pos_id):
    p = db.get("tblPositionen", pos_id)
    if not p:
        return
    audit.log_event("POSITION_ENTFERNT", "Vorgang", p["VorgangID"], p["Bezeichnung"])
    db.delete("tblPositionen", pos_id)


def sync_personen(vid, personen):
    """Gleicht personenbezogene Mengen an eine geaenderte Personenzahl an."""
    if personen <= 0:
        return
    for p in positions(vid):
        if p["Einheit"] == "Person":
            set_menge(p["ID"], personen)


def totals(vid):
    """Summen des Vorgangs (Rabatt bereits beruecksichtigt)."""
    v = db.get("tblVorgaenge", vid) or {}
    f = max(0.0, 1 - to_num(v.get("RabattProzent")) / 100)
    s = dict(N=0.0, U=0.0, FB=0.0, FBb=0.0, R=0.0, Rb=0.0, K=0.0, KFB=0.0, So=0.0, Ve=0.0)
    pp_n = pp_b = 0.0
    cnt = 0
    for p in positions(vid):
        kat = p["Kategorie"]
        zeile = round2(p["Menge"] * p["EinzelNetto"] * f)
        ust = round2(zeile * p["UStSatz"] / 100)
        s["N"] += zeile
        s["U"] += ust
        s["K"] += p["Menge"] * p["SelbstkostenEinheit"]
        if kat in KAT_FB:
            s["FB"] += zeile
            s["FBb"] += zeile + ust
            s["KFB"] += p["Menge"] * p["SelbstkostenEinheit"]
        if kat in KAT_RAUM:
            s["R"] += zeile
            s["Rb"] += zeile + ust
        if kat == "Sonderöffnungszeiten":
            s["So"] += zeile
        if kat == "Verlängerungsstunden":
            s["Ve"] += zeile
        if kat in KAT_PAUSCHALE and p["Einheit"] == "Person" and pp_n == 0:
            pp_n = p["EinzelNetto"] * f
            pp_b = round2(pp_n * (1 + p["UStSatz"] / 100))
        cnt += 1
    return {"Netto": round2(s["N"]), "USt": round2(s["U"]), "Brutto": round2(s["N"] + s["U"]), "NettoFB": round2(s["FB"]),
            "BruttoFB": round2(s["FBb"]), "NettoRaum": round2(s["R"]), "BruttoRaum": round2(s["Rb"]), "NettoSonder": round2(s["So"]),
            "NettoVerlaengerung": round2(s["Ve"]), "Kosten": round2(s["K"]), "KostenFB": round2(s["KFB"]),
            "PauschalePPNetto": round2(pp_n), "PauschalePPBrutto": pp_b, "Anzahl": cnt}


def forced_themes(vid):
    """Klausel-Themen, die durch die gewaehlten Leistungen automatisch in den Vertrag gehoeren."""
    res = []
    for p in positions(vid):
        k = db.get("tblKatalog", p["LeistungID"])
        if k:
            for t in k["Klauseln"].split(";"):
                t = t.strip()
                if t and t not in res:
                    res.append(t)
    return res


def has_kategorie(vid, kategorie):
    return any(p["Kategorie"] == kategorie for p in positions(vid))
