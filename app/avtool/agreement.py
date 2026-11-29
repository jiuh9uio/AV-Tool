"""Agreement Engine: Kunden, Vorgaenge (digitale Vorgangsakte), Journal, Zahlungen, Kennzahlen."""
import datetime

from . import audit, db, security
from .util import AppError, fmt_date, fmt_euro, fmt_num, fmt_pct, in_list, iso_stamp, nz, round2, to_date, to_num

RELEVANT_FELDER = ("Veranstaltungsart|Vertragstyp|Datum|Beginn|Ende|Personen|MindestPersonen|RaumID|Exklusiv|Serviceform|AufbauAb|AbbauBis|"
                   "Sonderwuensche|Nebenabsprachen|ZahlungszielTage|AnzahlungProzent|AnzahlungFaellig|Mindestumsatz|Anrechnung|RabattProzent|"
                   "Sonderoeffnung|Fremddienstleister|EigeneSpeisen|Musik|Abschlussort|RechnungName|RechnungStrasse|RechnungPLZ|RechnungOrt").split("|")


def n_str(x):
    """Zahl als Text: ganzzahlig ohne Nachkommastellen, sonst deutsches Dezimalformat."""
    x = to_num(x)
    if abs(x - round(x)) < 1e-9:
        return str(int(round(x)))
    return fmt_num(x, 2).rstrip("0").rstrip(",")


def new_kunde(d):
    d = dict(d)
    if not d.get("Typ"):
        d["Typ"] = "B2C"
    d["ID"] = db.next_id("tblKunden")
    d["AngelegtAm"] = datetime.date.today()
    d["LetzteAktivitaet"] = datetime.date.today()
    db.insert("tblKunden", d)
    audit.log_event("KUNDE_ANGELEGT", "Kunde", d["ID"], kunden_name(d))
    return int(d["ID"])


def save_kunde(d):
    if not d.get("ID") or db.get("tblKunden", d["ID"]) is None:
        raise AppError("Kunde nicht gefunden")
    d = dict(d)
    d["LetzteAktivitaet"] = datetime.date.today()
    db.update("tblKunden", d["ID"], d)


def get_kunde(kid):
    return db.get("tblKunden", kid) or {}


def kunden_name(k):
    if k.get("Firma"):
        return k["Firma"]
    return (nz(k.get("Vorname")) + " " + nz(k.get("Nachname"))).strip()


def kunden_anschrift(k):
    a = nz(k.get("Strasse")).strip()
    ort = (nz(k.get("PLZ")) + " " + nz(k.get("Ort"))).strip()
    if ort:
        a = (a + ", " if a else "") + ort
    return a


def anrede(k):
    if not k.get("Nachname"):
        return "Sehr geehrte Damen und Herren"
    a = nz(k.get("Anrede")).lower()
    if a == "frau":
        return "Sehr geehrte Frau " + k["Nachname"]
    if a == "herr":
        return "Sehr geehrter Herr " + k["Nachname"]
    return "Sehr geehrte Damen und Herren"


def _next_vorgangs_nr():
    pre = "V-%d-" % datetime.date.today().year
    m = 0
    for r in db.con().execute("SELECT ID FROM tblVorgaenge WHERE ID LIKE ?", (pre + "%",)).fetchall():
        try:
            m = max(m, int(r[0][len(pre):]))
        except ValueError:
            pass
    return pre + str(m + 1).rjust(4, "0")


def new_vorgang(kunde_id, art="Veranstaltung"):
    k = get_kunde(kunde_id)
    typ = k.get("Typ") or "B2C"
    heute = datetime.date.today()
    d = dict(ID=_next_vorgangs_nr(), KundeID=kunde_id, Status="Absprache", Veranstaltungsart=art, Abschlussort="GESCHAEFTSRAUM",
             Abrechnungsmodell=7, ZahlungszielTage=db.cfgn("POL_ZAHLUNGSZIEL_" + typ), AnzahlungProzent=0,
             AngebotGueltigBis=heute + datetime.timedelta(days=int(db.cfgn("POL_ANGEBOT_GUELTIG_TAGE"))),
             AngelegtVon=security.user_name, AngelegtAm=heute, GeaendertAm=heute)
    apply_event_defaults(d)
    db.insert("tblVorgaenge", d)
    audit.log_event("VORGANG_ANGELEGT", "Vorgang", d["ID"], art)
    add_journal(d["ID"], "System", "Vorgang angelegt", "Veranstaltungsart: " + art, 0)
    return d["ID"]


def apply_event_defaults(d):
    """Setzt Vertragstyp und Serviceform anhand der Veranstaltungsart (dynamische Maske)."""
    e = db.get("tblEventTypen", d.get("Veranstaltungsart", ""))
    if not e:
        return
    d["Vertragstyp"] = e["Vertragstyp"]
    if not d.get("Serviceform"):
        d["Serviceform"] = e["Serviceform"]


def event_gruppen(art):
    e = db.get("tblEventTypen", art)
    return e["Gruppen"] if e else ""


def get_vorgang(vid):
    v = db.get("tblVorgaenge", vid)
    if v is None:
        raise AppError("Vorgang %s nicht gefunden" % vid)
    return v


def kunde_of(vid):
    v = db.get("tblVorgaenge", vid)
    return get_kunde(int(v["KundeID"])) if v else {}


def _norm(feld, v):
    t = db.field_type("tblVorgaenge", feld)
    if t == "D":
        return fmt_date(v)
    if t == "N":
        x = to_num(v)
        return "" if x == 0 else str(float(x))
    s = nz(v).strip()
    return "" if s == "0" else s


def save_vorgang(d):
    """Speichert den Vorgang. Liefert die Liste der geaenderten vertragsrelevanten Felder (protokolliert in Journal und Audit)."""
    from . import contract
    alt = db.get("tblVorgaenge", d.get("ID"))
    if alt is None:
        raise AppError("Vorgang nicht gefunden")
    res = []
    txt = ""
    for k in d:
        if k in RELEVANT_FELDER and _norm(k, alt.get(k)) != _norm(k, d[k]):
            res.append(k)
            a, b = _norm(k, alt.get(k)), _norm(k, d[k])
            if db.field_type("tblVorgaenge", k) == "N":
                a, b = (n_str(a) if a else ""), (n_str(b) if b else "")
            txt += "%s: »%s« -> »%s«\n" % (k, a, b)
    d = dict(d)
    d["GeaendertAm"] = datetime.date.today()
    db.update("tblVorgaenge", d["ID"], d)
    if res:
        audit.log_event("VORGANG_GEAENDERT", "Vorgang", d["ID"], txt)
        if contract.latest_contract_id(d["ID"]) > 0:
            add_journal(d["ID"], "Änderung", "Vertragsrelevante Änderung (%d Feld/er)" % len(res), txt, 1)
    return res


def set_status(vid, status):
    v = db.get("tblVorgaenge", vid)
    if not v or v["Status"] == status:
        return
    db.update("tblVorgaenge", vid, {"Status": status})
    audit.log_event("STATUS", "Vorgang", vid, status)


def add_journal(vid, typ, betreff, inhalt, relevant=0):
    jid = db.insert("tblJournal", dict(VorgangID=vid, Zeit=iso_stamp(), Typ=typ, Betreff=betreff, Inhalt=inhalt,
                                       Benutzer=security.user_name, Vertragsrelevant=int(relevant)))
    if typ != "System":
        audit.log_event("JOURNAL", "Vorgang", vid, typ + ": " + betreff)
    return jid


# ---------------------------------------------------------------- Stornierung
def storno_staffel(kundentyp):
    return db.cfg("POL_STORNO_B2C") if kundentyp == "B2C" else db.cfg("POL_STORNO_B2B")


def _staffel(kundentyp):
    res = []
    for p in storno_staffel(kundentyp).split(";"):
        q = p.split(":")
        if len(q) == 2:
            res.append((int(to_num(q[0])), to_num(q[1])))
    return res


def storno_prozent(kundentyp, tage_vorher):
    pct = 0.0
    for tage, p in _staffel(kundentyp):
        pct = p
        if tage_vorher >= tage:
            return pct
    return pct


def storno_staffel_text(kundentyp):
    st = _staffel(kundentyp)
    zeilen = []
    vor = 0
    for i, (tage, p) in enumerate(st):
        if i == 0:
            zeilen.append("- bei Zugang der Stornierung bis einschließlich %d Tage vor Veranstaltungsbeginn: %s" % (tage, fmt_pct(p)))
        elif tage == 0:
            zeilen.append("- bei Zugang ab %d Tage vor Veranstaltungsbeginn bis zum Veranstaltungstag: %s" % (vor - 1, fmt_pct(p)))
        else:
            zeilen.append("- bei Zugang %d bis %d Tage vor Veranstaltungsbeginn: %s" % (vor - 1, tage, fmt_pct(p)))
        vor = tage
    return "\n".join(zeilen)


def stornieren(vid, grund, zugang):
    """Erfasst eine Stornierung; liefert den Hinweistext mit der pauschalierten Forderung laut Staffel."""
    from . import catalog, contract
    v = get_vorgang(vid)
    k = kunde_of(vid)
    t = catalog.totals(vid)
    zugang = to_date(zugang) or datetime.date.today()
    tage = 0
    if v["Datum"]:
        tage = max(0, (v["Datum"] - zugang).days)
    basis = t["Brutto"]
    if contract.signed_contract_id(vid) > 0:
        pct = storno_prozent(k.get("Typ"), tage)
        txt = ("Stornierung zugegangen am %s (%d Tage vor Veranstaltung). Pauschale laut vertraglicher Staffel: %s von %s = %s. "
               "Ersparte Aufwendungen/anderweitige Verwendung und Gegenbeweis eines geringeren Schadens beachten."
               % (fmt_date(zugang), tage, fmt_pct(pct), fmt_euro(basis), fmt_euro(round2(basis * pct / 100))))
    else:
        txt = ("Stornierung zugegangen am %s. Es liegt kein unterzeichneter Vertrag vor - Anspruch auf Stornopauschale nicht gesichert."
               % fmt_date(zugang))
    if grund:
        txt += "\nGrund: " + grund
    add_journal(vid, "Stornierung", "Stornierung erfasst", txt, 1)
    set_status(vid, "Storniert")
    return txt


# ---------------------------------------------------------------- Zahlungen
def add_zahlung(vid, art, betrag, faellig):
    zid = db.insert("tblZahlungen", dict(VorgangID=vid, Art=art, Betrag=betrag, FaelligAm=to_date(faellig), Status="OFFEN"))
    audit.log_event("ZAHLUNG_ANGEFORDERT", "Vorgang", vid, art + " " + fmt_euro(betrag))
    return zid


def zahlung_erhalten(zahlung_id, am):
    z = db.get("tblZahlungen", zahlung_id)
    if not z:
        return
    db.update("tblZahlungen", zahlung_id, {"ErhaltenAm": to_date(am), "Status": "ERHALTEN"})
    add_journal(z["VorgangID"], "Zahlung", z["Art"] + " erhalten", fmt_euro(z["Betrag"]) + " am " + fmt_date(am), 0)


# ---------------------------------------------------------------- Kennzahlen (Dashboard)
def _aktiv(status):
    return not in_list(status, "Storniert|Durchgeführt")


def kpi_list(code):
    """Liefert Eintraege (VorgangsID, Beschreibung) zu einer Kennzahl."""
    from . import catalog, contract, legalcheck, legalkb, pricing
    res = []
    heute = datetime.date.today()
    for v in db.all_rows("tblVorgaenge"):
        vid = v["ID"]
        st = v["Status"]
        dt = v["Datum"]
        tage = (dt - heute).days if dt else 9999
        info = "%s  %s  %s  %s  [%s]" % (vid, fmt_date(dt), v["Veranstaltungsart"], kunden_name(get_kunde(int(v["KundeID"]))), st)
        offen = in_list(st, "Angebot|Vertragsentwurf|Freigegeben|Versendet")
        if code == "OFFENE_ABSPRACHEN":
            if st == "Absprache":
                res.append((vid, info))
        elif code == "UNBESTAETIGT":
            if offen and tage >= 0:
                res.append((vid, info))
        elif code == "UNTERSCHRIFT_OFFEN":
            if in_list(st, "Freigegeben|Versendet"):
                res.append((vid, info))
        elif code == "ANSTEHEND":
            if st == "Unterzeichnet" and 0 <= tage <= 30:
                res.append((vid, info))
        elif code == "ANGEBOT_LAEUFT_AB":
            if offen and v["AngebotGueltigBis"] and (v["AngebotGueltigBis"] - heute).days <= 7:
                res.append((vid, info))
        elif code == "RECHT_WARNUNG":
            cid = contract.latest_contract_id(vid)
            if _aktiv(st) and cid > 0:
                w = legalcheck.worst_level(cid)
                if w in ("ROT", "ORANGE"):
                    res.append((vid, info + "  Prüfergebnis: " + w))
        elif code == "UNRENTABEL":
            if _aktiv(st) and catalog.positions(vid):
                c = pricing.calculate(vid)
                if c["Bewertung"] != "RENTABEL":
                    res.append((vid, info + "  DB %s (%s)" % (fmt_pct(c["DBQuote"]), c["Bewertung"])))
        elif code == "UMSATZ":
            if _aktiv(st) and 0 <= tage < 9999:
                res.append((vid, info + "  " + fmt_euro(catalog.totals(vid)["Netto"]) + " netto"))
        elif code == "RISIKO":
            if _aktiv(st) and st != "Unterzeichnet" and 0 <= tage <= 30:
                res.append((vid, info + "  Veranstaltung in %d Tagen ohne unterzeichneten Vertrag" % tage))
    if code in ("ANZAHLUNG_OFFEN", "RISIKO"):
        for z in db.find("tblZahlungen", Status="OFFEN"):
            info = "%s  %s %s  fällig %s" % (z["VorgangID"], z["Art"], fmt_euro(z["Betrag"]), fmt_date(z["FaelligAm"]))
            if code == "ANZAHLUNG_OFFEN":
                res.append((z["VorgangID"], info))
            elif z["FaelligAm"] and z["FaelligAm"] < heute:
                res.append((z["VorgangID"], info + "  ÜBERFÄLLIG"))
    if code == "RECHT_WARNUNG":
        n = legalkb.count_outdated()
        if n > 0:
            res.append(("", "%d Rechtsgrundlage(n) nicht verifiziert oder Prüfung veraltet (Rechtsdatenbank öffnen)" % n))
    return res


def erwarteter_umsatz():
    from . import catalog
    s = 0.0
    heute = datetime.date.today()
    for v in db.all_rows("tblVorgaenge"):
        if _aktiv(v["Status"]) and v["Datum"] and v["Datum"] >= heute:
            s += catalog.totals(v["ID"])["Netto"]
    return s


def anonymisiere_abgelaufene(ausfuehren):
    """Loeschkonzept: anonymisiert Kunden, deren letzte Aktivitaet/Veranstaltung laenger als die Aufbewahrungsfrist zurueckliegt."""
    security.require("LOESCHEN")
    heute = datetime.date.today()
    jahre = int(db.cfgn("POL_AUFBEWAHRUNG_JAHRE"))
    try:
        grenze = heute.replace(year=heute.year - jahre)
    except ValueError:
        grenze = heute.replace(year=heute.year - jahre, day=28)
    n = 0
    for k in db.all_rows("tblKunden"):
        if k["Anonymisiert"] == 1:
            continue
        juengstes = k["LetzteAktivitaet"] or datetime.date.min
        for v in db.find("tblVorgaenge", KundeID=k["ID"]):
            if v["Datum"] and v["Datum"] > juengstes:
                juengstes = v["Datum"]
        if juengstes < grenze:
            n += 1
            if ausfuehren:
                d = {f: "" for f in "Firma|Vorname|Vertreter|Strasse|PLZ|Ort|Email|Telefon|UStID".split("|")}
                d["Nachname"] = "[anonymisiert]"
                d["Anonymisiert"] = 1
                db.update("tblKunden", k["ID"], d)
                audit.log_event("KUNDE_ANONYMISIERT", "Kunde", int(k["ID"]), "Aufbewahrungsfrist abgelaufen")
    return n
