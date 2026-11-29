"""Contract Engine: erzeugt Vertraege deterministisch aus Absprachen, Leistungen und der versionierten Klauselbibliothek.

Es werden ausschliesslich hinterlegte Textbausteine kombiniert und mit Daten des Vorgangs befuellt - keine frei
generierten Formulierungen. Unterzeichnete Versionen sind gesperrt (zusaetzlich durch Datenbank-Trigger);
Aenderungen erfolgen als versionierter Nachtrag.
"""
import datetime
import os
import re

from . import audit, db, security
from .util import AppError, fmt_date, fmt_euro, fmt_num, fmt_pct, in_list, iso_stamp, nz, round2, sha256_file, sha256_text, to_num, wochentag

FEHLT = "[ANGABE FEHLT: "


def _n(x):
    from .agreement import n_str
    return n_str(x)


def _betrag(netto, brutto, typ):
    if typ == "B2C":
        return fmt_euro(brutto) + " inkl. USt"
    return fmt_euro(netto) + " zzgl. gesetzlicher USt"


def _put(ctx, name, wert, pflicht=False, ersatz=""):
    wert = nz(wert)
    if not wert.strip():
        wert = FEHLT + name + "]" if pflicht else ersatz
    ctx["P_" + name] = wert


def build_context(vid):
    """Kontext eines Vorgangs: Variablen fuer Klauselbedingungen (ohne Praefix) und Platzhalterwerte (Praefix P_)."""
    from . import agreement, catalog
    ctx = {}
    v = agreement.get_vorgang(vid)
    k = agreement.kunde_of(vid)
    t = catalog.totals(vid)
    typ = k.get("Typ") or "B2C"
    ust = db.cfgn("KALK_UST_STANDARD")
    raum_n, raum_b = t["NettoRaum"], t["BruttoRaum"]
    mu = v["Mindestumsatz"]
    tage = (v["Datum"] - datetime.date.today()).days if v["Datum"] else 0

    # ---- Variablen fuer Bedingungen
    ctx["KUNDENTYP"] = typ
    ctx["KAUFMANN"] = 1 if (typ == "OEFF" or (typ == "B2B" and to_num(k.get("Kaufmann")) == 1)) else 0
    ctx["ART"] = v["Veranstaltungsart"]
    ctx["EXKLUSIV"] = int(v["Exklusiv"])
    ctx["PERSONEN"] = v["Personen"]
    ctx["MINDESTPERSONEN"] = v["MindestPersonen"]
    ctx["MINDESTUMSATZ"] = mu
    ctx["RAUMMIETE"] = raum_n
    ctx["PAUSCHALE_PP"] = t["PauschalePPNetto"]
    ctx["ANZAHLUNG"] = v["AnzahlungProzent"]
    ctx["SONDEROEFFNUNG"] = 1 if (v["Sonderoeffnung"] == 1 or t["NettoSonder"] > 0) else 0
    ctx["FREMDDIENSTLEISTER"] = 1 if (v["Fremddienstleister"] == 1 or catalog.has_kategorie(vid, "Fremdleistungen")) else 0
    ctx["EIGENE_SPEISEN"] = int(v["EigeneSpeisen"])
    ctx["MUSIK"] = int(v["Musik"])
    ctx["ABSCHLUSSORT"] = nz(v["Abschlussort"], "GESCHAEFTSRAUM")
    ctx["ANRECHNUNG"] = int(v["Anrechnung"])
    ctx["NEBENABSPRACHEN"] = 1 if nz(v["Nebenabsprachen"]).strip() else 0
    ctx["MODELL"] = int(v["Abrechnungsmodell"])
    ctx["TAGE_BIS_EVENT"] = tage
    ctx["BRUTTO"] = t["Brutto"]
    ctx["NETTO"] = t["Netto"]

    # ---- Platzhalter
    _put(ctx, "FIRMA_NAME", db.cfg("FIRMA_NAME"), True)
    _put(ctx, "FIRMA_ANSCHRIFT", db.cfg("FIRMA_ANSCHRIFT"), True)
    _put(ctx, "FIRMA_VERTRETER", db.cfg("FIRMA_VERTRETER"), True)
    _put(ctx, "FIRMA_EMAIL", db.cfg("FIRMA_EMAIL"), True)
    _put(ctx, "GERICHTSSTAND_ORT", db.cfg("GERICHTSSTAND_ORT"), True)
    _put(ctx, "KUNDE_NAME", agreement.kunden_name(k), True)
    _put(ctx, "KUNDE_ANSCHRIFT", agreement.kunden_anschrift(k), True)
    _put(ctx, "KUNDE_VERTRETER", k.get("Vertreter"), typ != "B2C")
    rechn = nz(v["RechnungName"]).strip()
    if rechn:
        rechn = rechn + ", " + v["RechnungStrasse"] + ", " + (v["RechnungPLZ"] + " " + v["RechnungOrt"]).strip()
    else:
        rechn = agreement.kunden_name(k) + ", " + agreement.kunden_anschrift(k)
    _put(ctx, "RECHNUNGSANSCHRIFT", rechn, True)
    _put(ctx, "ANSPRECHPARTNER", nz(v["Ansprechpartner"], (nz(k.get("Vorname")) + " " + nz(k.get("Nachname"))).strip()), True)
    _put(ctx, "VORGANGSNR", vid, True)
    _put(ctx, "VERTRAGSTYP", v["Vertragstyp"], False, "Veranstaltungsvertrag")
    _put(ctx, "VERANSTALTUNGSART", v["Veranstaltungsart"], True)
    s = fmt_date(v["Datum"])
    if s:
        s = wochentag(v["Datum"]) + ", " + s
    _put(ctx, "DATUM", s, True)
    _put(ctx, "BEGINN", v["Beginn"], True)
    _put(ctx, "ENDE", v["Ende"], True)
    _put(ctx, "AUFBAU_AB", nz(v["AufbauAb"], v["Beginn"]), True)
    _put(ctx, "ABBAU_BIS", nz(v["AbbauBis"], v["Ende"]), True)
    raum = db.get("tblRaeume", v["RaumID"]) if v["RaumID"] else None
    _put(ctx, "RAUM", raum["Name"] if raum else "", True)
    _put(ctx, "PERSONEN", _n(v["Personen"]) if v["Personen"] > 0 else "", True)
    _put(ctx, "MINDESTPERSONEN", _n(v["MindestPersonen"]) if v["MindestPersonen"] > 0 else "", True)
    _put(ctx, "MELDEFRIST_TAGE", db.cfg("POL_MELDEFRIST_TAGE"), True)
    _put(ctx, "TOLERANZ_PROZENT", db.cfg("POL_TOLERANZ_PROZENT"), True)
    _put(ctx, "SERVICEFORM", v["Serviceform"], False, "nach Absprache")
    _put(ctx, "RAUMMIETE", _betrag(raum_n, raum_b, typ) if raum_n > 0 else "", True)
    _put(ctx, "MINDESTUMSATZ", _betrag(mu, round2(mu * (1 + ust / 100)), typ) if mu > 0 else "", True)
    _put(ctx, "PAUSCHALE_PP", _betrag(t["PauschalePPNetto"], t["PauschalePPBrutto"], typ) if t["PauschalePPNetto"] > 0 else "", True)
    if typ == "B2C":
        _put(ctx, "GESAMTPREIS", fmt_euro(t["Brutto"]) + " inkl. USt" if t["Brutto"] > 0 else "", True)
    else:
        _put(ctx, "GESAMTPREIS", "%s zzgl. gesetzlicher USt (%s brutto)" % (fmt_euro(t["Netto"]), fmt_euro(t["Brutto"])) if t["Netto"] > 0 else "", True)
    anz_b = round2(t["Brutto"] * v["AnzahlungProzent"] / 100)
    ctx["ANZAHLUNG_BETRAG_NUM"] = anz_b
    _put(ctx, "ANZAHLUNG_PROZENT", fmt_num(v["AnzahlungProzent"], 0) if v["AnzahlungProzent"] > 0 else "", True)
    _put(ctx, "ANZAHLUNG_BETRAG", fmt_euro(anz_b) + " (einschließlich Umsatzsteuer)" if anz_b > 0 else "", True)
    _put(ctx, "ANZAHLUNG_FAELLIG", fmt_date(v["AnzahlungFaellig"]), True)
    _put(ctx, "ZAHLUNGSZIEL_TAGE", _n(v["ZahlungszielTage"]) if v["ZahlungszielTage"] > 0 else "", True)
    _put(ctx, "STORNO_STAFFEL", agreement.storno_staffel_text(typ), True)
    verl = 0.0
    for r in catalog.catalog_rows("Verlängerungsstunden"):
        if verl == 0:
            verl = r["NettoVK"]
    _put(ctx, "VERLAENGERUNG_PREIS", _betrag(verl, round2(verl * (1 + ust / 100)), typ) if verl > 0 else "", True)
    _put(ctx, "VERLAENGERUNG_BIS", db.cfg("POL_VERLAENGERUNG_BIS"), True)
    if t["NettoSonder"] > 0:
        _put(ctx, "SONDEROEFFNUNG_ZUSCHLAG", _betrag(t["NettoSonder"], round2(t["NettoSonder"] * (1 + ust / 100)), typ))
    else:
        ss = db.cfgn("POL_SONDEROEFFNUNG_ZUSCHLAG_STUNDE")
        _put(ctx, "SONDEROEFFNUNG_ZUSCHLAG",
             _betrag(ss, round2(ss * (1 + ust / 100)), typ) + " je angefangene Stunde außerhalb der regulären Öffnungszeit" if ss > 0 else "", True)
    kork = db.cfgn("POL_KORKGELD")
    _put(ctx, "KORKGELD", _betrag(round2(kork / (1 + ust / 100)), kork, typ) + " je Flasche (0,75 l)" if kork > 0 else "", True)
    _put(ctx, "NEBENABSPRACHEN", nz(v["Nebenabsprachen"]).strip(), True)
    s = nz(v["Sonderwuensche"]).strip()
    for feld, titel in (("Dekoration", "Dekoration"), ("Technik", "Technik"), ("Personalbedarf", "Personal")):
        w = nz(v[feld]).strip()
        if w:
            s += ("; " if s else "") + titel + ": " + w
    _put(ctx, "SONDERWUENSCHE", s, False, "keine")
    _put(ctx, "ANGEBOT_GUELTIG_BIS", fmt_date(v["AngebotGueltigBis"]), True)
    return ctx


def _ctx_str(v):
    if isinstance(v, float) and abs(v - round(v)) < 1e-9:
        return str(int(round(v)))
    return str(v)


def eval_cond(cond, ctx):
    """Wertet eine Bedingung aus: 'VAR op WERT' mit ; als UND, bei = Alternativen mit |."""
    if not nz(cond).strip():
        return True
    for p in cond.split(";"):
        p = p.strip()
        if not p:
            continue
        m = re.match(r"^(.*?)(>=|<=|<>|>|<|=)(.*)$", p)
        if not m:
            return False
        lhs, op, rhs = m.group(1).strip(), m.group(2), m.group(3).strip()
        ist = ctx.get(lhs, "")
        if op == "=":
            ok = in_list(_ctx_str(ist), rhs)
        elif op == "<>":
            ok = not in_list(_ctx_str(ist), rhs)
        elif op == ">":
            ok = to_num(ist) > to_num(rhs)
        elif op == "<":
            ok = to_num(ist) < to_num(rhs)
        elif op == ">=":
            ok = to_num(ist) >= to_num(rhs)
        else:
            ok = to_num(ist) <= to_num(rhs)
        if not ok:
            return False
    return True


def fill_text(text, ctx):
    def rep(m):
        key = "P_" + m.group(1)
        return str(ctx[key]) if key in ctx else m.group(0)
    return re.sub(r"\{\{(.*?)\}\}", rep, text)


def _zielgruppe_ok(zg, typ):
    zg = nz(zg).upper()
    if zg in ("", "ALLE"):
        return True
    if zg == "B2C":
        return typ == "B2C"
    if zg == "B2B":
        return typ != "B2C"
    return zg == typ


def select_clauses(ctx):
    """Klauseln der Bibliothek, die fuer den Kontext anzuwenden sind (sortiert)."""
    res = []
    for r in db.all_rows("tblKlauseln", order="ID"):
        if r["Aktiv"] != 1 or not _zielgruppe_ok(r["Zielgruppe"], ctx["KUNDENTYP"]):
            continue
        if not eval_cond(r["Bedingung"], ctx):
            continue
        if r["Ausschluss"] and eval_cond(r["Ausschluss"], ctx):
            continue
        res.append(r)
    res.sort(key=lambda r: r["Sort"])
    return res


def _leistungsverzeichnis(vid, typ):
    from . import agreement, catalog
    v = agreement.get_vorgang(vid)
    f = 1 - v["RabattProzent"] / 100
    b2c = typ == "B2C"
    z = ["\t".join(["Leistung", "Menge", "Einheit", "Einzelpreis inkl. USt" if b2c else "Einzelpreis netto", "Gesamt inkl. USt" if b2c else "Gesamt netto"])]
    for p in catalog.positions(vid):
        u = p["UStSatz"]
        einzel = p["EinzelNetto"] * f
        zeile = round2(p["Menge"] * einzel)
        if b2c:
            einzel = einzel * (1 + u / 100)
            zeile = zeile + round2(zeile * u / 100)
        bez = p["Bezeichnung"] + (" - " + p["Hinweis"] if p["Hinweis"] else "")
        z.append("\t".join([bez, fmt_num(p["Menge"], 0 if p["Menge"] == int(p["Menge"]) else 1), p["Einheit"], fmt_euro(einzel), fmt_euro(zeile)]))
    t = catalog.totals(vid)
    if v["RabattProzent"] > 0:
        z.append("In den Preisen berücksichtigter Nachlass: " + fmt_pct(v["RabattProzent"]) + "\t\t\t\t")
    z.append("Summe netto\t\t\t\t" + fmt_euro(t["Netto"]))
    z.append("Umsatzsteuer\t\t\t\t" + fmt_euro(t["USt"]))
    z.append("Voraussichtliche Gesamtvergütung (brutto)\t\t\t\t" + fmt_euro(t["Brutto"]))
    return "\n".join(z)


def generate_virtual(vid):
    """Erzeugt den vollstaendigen Vertragsinhalt (ohne zu speichern): Liste von dicts je Klausel."""
    res = []
    ctx = build_context(vid)
    for nr, r in enumerate(select_clauses(ctx), start=1):
        text = r["Text"]
        if ctx["KUNDENTYP"] == "B2C" and not ctx["P_KUNDE_VERTRETER"]:
            text = text.replace(", vertreten durch {{KUNDE_VERTRETER}}", "")
        res.append({"Nr": nr, "KlauselKey": r["KlauselKey"], "KlauselVersion": int(r["Version"]), "Thema": r["Thema"], "Titel": r["Titel"],
                    "Text": fill_text(text, ctx), "Individuell": 1 if r["Thema"] == "Individuelle Nebenabsprachen" else 0,
                    "Rechtsgrundlagen": r["Rechtsgrundlagen"]})
    res.append({"Nr": 900, "KlauselKey": "ANLAGE_1", "KlauselVersion": 0, "Thema": "Anlage", "Titel": "Anlage 1 - Leistungsverzeichnis",
                "Text": _leistungsverzeichnis(vid, ctx["KUNDENTYP"]), "Individuell": 0, "Rechtsgrundlagen": ""})
    return res


def _clause_as_text(d):
    if d["KlauselKey"] == "ANLAGE_1":
        return d["Titel"] + "\n" + d["Text"].replace("\t", "   ")
    return "§ %d %s\n%s" % (int(d["Nr"]), d["Titel"], d["Text"])


def virtual_text(vid):
    from . import agreement
    v = agreement.get_vorgang(vid)
    s = nz(v["Vertragstyp"], "Veranstaltungsvertrag").upper() + "\nVorgangsnummer " + vid + "\n"
    for d in generate_virtual(vid):
        s += "\n" + _clause_as_text(d) + "\n"
    return s


# ---------------------------------------------------------------- Versionen
def latest_contract_id(vid):
    r = db.con().execute("SELECT ID FROM tblVertraege WHERE VorgangID = ? ORDER BY Version DESC LIMIT 1", (vid,)).fetchone()
    return int(r[0]) if r else 0


def signed_contract_id(vid):
    """Juengste unterzeichnete (gesperrte) Version; 0 wenn keine."""
    r = db.con().execute("SELECT ID FROM tblVertraege WHERE VorgangID = ? AND Gesperrt = 1 ORDER BY Version DESC LIMIT 1", (vid,)).fetchone()
    return int(r[0]) if r else 0


def get_contract(cid):
    c = db.get("tblVertraege", cid)
    if c is None:
        raise AppError("Vertragsversion %s nicht gefunden" % cid)
    return c


def is_locked(cid):
    return get_contract(cid)["Gesperrt"] == 1


def assert_editable(cid):
    if is_locked(cid):
        raise AppError("Diese Vertragsversion ist unterzeichnet und gesperrt. Änderungen sind nur über einen Nachtrag möglich.")


def stored_clauses(cid):
    """Gespeicherte Klauseln einer Version, sortiert nach Nr."""
    return db.find("tblVertragsklauseln", order="Nr, ID", VertragID=cid)


def _find_by_key(col, key):
    for d in col:
        if d["KlauselKey"] == key:
            return d
    return None


def diff_clauses(alt, neu):
    """Unterschiede zwischen zwei Klauselmengen: Liste von dicts (Art, KlauselKey, Titel, Alt, Neu)."""
    res = []
    for d in neu:
        o = _find_by_key(alt, d["KlauselKey"])
        if o is None:
            res.append({"Art": "NEU", "KlauselKey": d["KlauselKey"], "Titel": d["Titel"], "Alt": "", "Neu": d["Text"]})
        elif o["Text"] != d["Text"]:
            res.append({"Art": "GEAENDERT", "KlauselKey": d["KlauselKey"], "Titel": d["Titel"], "Alt": o["Text"], "Neu": d["Text"]})
    for d in alt:
        if _find_by_key(neu, d["KlauselKey"]) is None:
            res.append({"Art": "ENTFALLEN", "KlauselKey": d["KlauselKey"], "Titel": d["Titel"], "Alt": d["Text"], "Neu": ""})
    return res


def diff_versions(cid_alt, cid_neu):
    return diff_clauses(stored_clauses(cid_alt), stored_clauses(cid_neu))


def diff_as_text(diff):
    if not diff:
        return "Keine inhaltlichen Unterschiede."
    s = ""
    for d in diff:
        if d["Art"] == "NEU":
            s += "NEU AUFGENOMMEN: " + d["Titel"] + "\n" + d["Neu"].replace("\t", "   ") + "\n\n"
        elif d["Art"] == "ENTFALLEN":
            s += "ENTFALLEN: " + d["Titel"] + "\n\n"
        else:
            s += ("GEÄNDERT: " + d["Titel"] + "\n--- bisher:\n" + d["Alt"].replace("\t", "   ") + "\n+++ neu:\n"
                  + d["Neu"].replace("\t", "   ") + "\n\n")
    return s


def change_impact(vid):
    """Welche Vertragsbestandteile muessen nach Aenderungen der Absprache angepasst werden?"""
    cid = latest_contract_id(vid)
    if cid == 0:
        return []
    return diff_clauses(stored_clauses(cid), generate_virtual(vid))


def change_impact_text(vid):
    return "".join("- %s (%s)\n" % (d["Titel"], d["Art"].lower()) for d in change_impact(vid))


def contract_text(cid):
    """Volltext einer gespeicherten Version (bei Nachtraegen: nur die Aenderungen gegenueber der Basis)."""
    from . import agreement
    c = get_contract(cid)
    v = agreement.get_vorgang(c["VorgangID"])
    if c["Art"] == "Nachtrag":
        basis = get_contract(int(c["BasisVertragID"]))
        s = ("NACHTRAG (VERSION %d) ZUM %s\nVorgangsnummer %s\n\nDie Parteien ändern den unter der vorgenannten Vorgangsnummer geschlossenen "
             "Vertrag in der Fassung der Version %d (unterzeichnet am %s) wie folgt:\n"
             % (int(c["Version"]), nz(v["Vertragstyp"], "Vertrag").upper(), c["VorgangID"], int(basis["Version"]), basis["AbgeschlossenAm"][:10]))
        n = 0
        for d in diff_versions(int(c["BasisVertragID"]), cid):
            n += 1
            if d["Art"] == "NEU":
                s += "\n%d. Die Regelung »%s« wird neu aufgenommen:\n%s\n" % (n, d["Titel"], d["Neu"].replace("\t", "   "))
            elif d["Art"] == "ENTFALLEN":
                s += "\n%d. Die Regelung »%s« entfällt.\n" % (n, d["Titel"])
            else:
                s += "\n%d. Die Regelung »%s« wird wie folgt neu gefasst:\n%s\n" % (n, d["Titel"], d["Neu"].replace("\t", "   "))
        s += ("\n%d. Im Übrigen bleibt der Vertrag unverändert bestehen. Dieser Nachtrag wird mit Unterzeichnung durch beide Parteien wirksam.\n"
              % (n + 1))
        return s
    s = nz(v["Vertragstyp"], "Veranstaltungsvertrag").upper() + "\nVorgangsnummer %s - Version %d\n" % (c["VorgangID"], int(c["Version"]))
    for d in stored_clauses(cid):
        s += "\n" + _clause_as_text(d) + "\n"
    return s


def create_draft(vid):
    """Erstellt eine neue Vertragsversion (Entwurf) bzw. - nach Unterzeichnung - einen Nachtrag. Liefert die ID.

    Ist der Inhalt gegenueber der juengsten Version unveraendert, wird diese zurueckgegeben.
    """
    from . import agreement
    security.require("VERTRAG_ERSTELLEN")
    neu = generate_virtual(vid)
    latest = latest_contract_id(vid)
    signed = signed_contract_id(vid)
    version = 0
    if latest > 0:
        if not diff_clauses(stored_clauses(latest), neu):
            if signed == latest:
                raise AppError("Keine vertragsrelevante Änderung gegenüber dem unterzeichneten Vertrag - ein Nachtrag ist nicht erforderlich.")
            return latest
        version = int(get_contract(latest)["Version"])
    k = agreement.kunde_of(vid)
    art = "Nachtrag" if signed > 0 else "Vertrag"
    cid = db.insert("tblVertraege", dict(VorgangID=vid, Version=version + 1, Art=art, Status="Entwurf", ErstelltAm=datetime.date.today(),
                                         ErstelltVon=security.user_name, Gesperrt=0, Bestaetigt=0, BasisVertragID=signed,
                                         Kundentyp=k.get("Typ") or "B2C", Signaturart=db.cfg("SIGNATUR_STUFE")))
    for d in neu:
        db.insert("tblVertragsklauseln", dict(VertragID=cid, Nr=d["Nr"], KlauselKey=d["KlauselKey"], KlauselVersion=d["KlauselVersion"],
                                              Thema=d["Thema"], Titel=d["Titel"], Text=d["Text"], Individuell=d["Individuell"],
                                              Rechtsgrundlagen=d["Rechtsgrundlagen"]))
    h = sha256_text(contract_text(cid))
    db.update("tblVertraege", cid, {"TextHash": h})
    if signed == 0:
        agreement.set_status(vid, "Vertragsentwurf")
    titel = "Nachtrag" if signed > 0 else "Vertragsentwurf"
    agreement.add_journal(vid, titel, "%s Version %d erstellt" % (titel, version + 1), "Text-Prüfwert (SHA-256): " + h, 0)
    audit.log_event("VERTRAG_VERSION", "Vertrag", cid, "%s v%d %s" % (vid, version + 1, art))
    return cid


def approve(cid, hinweis=""):
    """Freigabe nach Pruefung. Voraussetzungen abhaengig vom Pruefergebnis und den Richtlinien."""
    from . import agreement, legalcheck, policy
    assert_editable(cid)
    vid = get_contract(cid)["VorgangID"]
    if not legalcheck.has_run(cid):
        raise AppError("Die Vertragsprüfung wurde für diese Version noch nicht durchgeführt.")
    worst = legalcheck.worst_level(cid)
    if worst == "ROT":
        security.require("FREIGABE_ROT")
        if len(hinweis.strip()) < 10:
            raise AppError("Freigabe trotz roter Prüfergebnisse erfordert eine dokumentierte Begründung (z. B. anwaltliche Freigabe).")
    elif worst == "ORANGE":
        security.require("FREIGABE_RISIKO")
    else:
        security.require("FREIGABE_STANDARD")
    if policy.has_blocker(vid):
        security.require("FREIGABE_RISIKO")
        if len(hinweis.strip()) < 10:
            raise AppError("Es bestehen Verstöße gegen Unternehmensrichtlinien. Freigabe nur durch die Geschäftsführung mit dokumentierter "
                           "Begründung.\n" + policy.as_text(vid))
    db.update("tblVertraege", cid, {"Status": "Freigegeben", "FreigabeVon": security.user_name, "FreigabeAm": datetime.date.today(),
                                    "FreigabeHinweis": "Prüfergebnis %s. %s" % (worst, hinweis)})
    if signed_contract_id(vid) == 0:
        agreement.set_status(vid, "Freigegeben")
    audit.log_event("VERTRAG_FREIGABE", "Vertrag", cid, "Prüfergebnis %s; %s" % (worst, hinweis))


def set_bestaetigt(cid, wert):
    assert_editable(cid)
    db.update("tblVertraege", cid, {"Bestaetigt": 1 if wert else 0})
    if wert:
        audit.log_event("VERTRAGSINHALT_BESTAETIGT", "Vertrag", cid, "Ausdrückliche Bestätigung des Vertragsinhalts durch den Auftraggeber")


def mark_signed(cid, pdf_pfad, pdf_hash):
    """Schliesst die Version nach Unterzeichnung ab: Sperre, Hash, Status, Anzahlungsanforderung."""
    from . import agreement
    assert_editable(cid)
    c = get_contract(cid)
    vid = c["VorgangID"]
    if not in_list(c["Status"], "Freigegeben|Versendet"):
        raise AppError("Nur freigegebene Vertragsversionen können unterzeichnet werden.")
    if c["Bestaetigt"] != 1:
        raise AppError("Die ausdrückliche Bestätigung des Vertragsinhalts fehlt.")
    if not c["SigKundeAm"] or not c["SigFirmaAm"]:
        raise AppError("Es fehlen Unterschriften (Auftraggeber und Unternehmensvertreter erforderlich).")
    # ein einziges UPDATE: danach verhindert der Datenbank-Trigger jede weitere Aenderung
    db.update("tblVertraege", cid, {"PdfPfad": pdf_pfad, "PdfHash": pdf_hash, "AbgeschlossenAm": iso_stamp(), "Status": "Unterzeichnet",
                                    "Gesperrt": 1})
    agreement.set_status(vid, "Unterzeichnet")
    agreement.add_journal(vid, "Unterschrift", "%s Version %d unterzeichnet" % (c["Art"], int(c["Version"])),
                          "Auftraggeber: %s am %s\nUnternehmen: %s am %s\nSignaturart: einfache elektronische Signatur (Touchscreen)\n"
                          "PDF-Prüfwert (SHA-256): %s" % (c["SigKundeName"], c["SigKundeAm"], c["SigFirmaName"], c["SigFirmaAm"], pdf_hash), 0)
    audit.log_event("VERTRAG_UNTERZEICHNET", "Vertrag", cid, "TextHash %s; PdfHash %s" % (c["TextHash"], pdf_hash))
    if c["Art"] == "Vertrag":
        ctx = build_context(vid)
        if ctx["ANZAHLUNG_BETRAG_NUM"] > 0:
            agreement.add_zahlung(vid, "Anzahlung", ctx["ANZAHLUNG_BETRAG_NUM"], agreement.get_vorgang(vid)["AnzahlungFaellig"])


def verify_integrity(cid):
    """Prueft die Unversehrtheit einer Version (Text und PDF) gegen die gespeicherten Referenzwerte."""
    c = get_contract(cid)
    if sha256_text(contract_text(cid)) == c["TextHash"]:
        s = "Vertragstext: unverändert (Prüfwert stimmt überein)."
    else:
        s = "ACHTUNG: Der gespeicherte Vertragstext weicht vom Referenzprüfwert ab!"
    if c["PdfPfad"]:
        if not os.path.isfile(c["PdfPfad"]):
            s += "\nPDF-Datei nicht gefunden: " + c["PdfPfad"]
        elif sha256_file(c["PdfPfad"]) == c["PdfHash"]:
            s += "\nPDF-Datei: unverändert (SHA-256 stimmt überein)."
        else:
            s += "\nACHTUNG: Die PDF-Datei wurde nach Vertragsabschluss verändert (SHA-256 weicht ab)!"
    return s


def new_clause_version(d):
    """Neue Version einer Bibliotheksklausel (bisherige Version wird deaktiviert, nicht ueberschrieben)."""
    security.require("KLAUSELN_PFLEGEN")
    d = dict(d)
    if not d.get("KlauselKey") or not d.get("Text"):
        raise AppError("KlauselKey und Text sind erforderlich.")
    version = 0
    for r in db.all_rows("tblKlauseln"):
        if r["KlauselKey"].lower() == d["KlauselKey"].lower():
            version = max(version, int(r["Version"]))
            db.update("tblKlauseln", r["ID"], {"Aktiv": 0})
    d.update(ID=db.next_id("tblKlauseln"), Version=version + 1, Aktiv=1, GueltigAb=datetime.date.today(),
             GeaendertVon=security.user_name, Pruefstatus="ENTWURF_UNGEPRUEFT")
    db.insert("tblKlauseln", d)
    audit.log_event("KLAUSEL_VERSION", "Klausel", d["KlauselKey"], "Version %d" % (version + 1))
    return int(d["ID"])
