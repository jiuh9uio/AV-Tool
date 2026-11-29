"""Unternehmensspezifische Vertragsrichtlinien: Pruefung eines Vorgangs gegen tblConfig (Gruppe Richtlinie)."""
import datetime

from . import audit, db, security
from .util import fmt_date, fmt_euro, fmt_num, fmt_pct


def _n(x):
    from .agreement import n_str
    return n_str(x)


def check(vid):
    """Liste von dicts (Regel, Stufe, Text). Stufe BLOCK verhindert die Standardfreigabe, WARN ist ein Hinweis."""
    from . import agreement, catalog, contract, pricing
    res = []

    def add(regel, stufe, text):
        res.append({"Regel": regel, "Stufe": stufe, "Text": text})

    v = agreement.get_vorgang(vid)
    k = agreement.kunde_of(vid)
    t = catalog.totals(vid)
    c = pricing.calculate(vid)
    typ = k.get("Typ") or "B2C"

    if v["Personen"] >= db.cfgn("POL_VERTRAGSPFLICHT_AB_PERSONEN") and contract.signed_contract_id(vid) == 0:
        add("VERTRAGSPFLICHT", "WARN", "Ab %s Personen ist ein unterzeichneter Vertrag verpflichtend." % _n(db.cfgn("POL_VERTRAGSPFLICHT_AB_PERSONEN")))
    if v["Exklusiv"] == 1 and v["Mindestumsatz"] < db.cfgn("POL_MINDESTUMSATZ_EXKLUSIV"):
        add("MINDESTUMSATZ_EXKLUSIV", "BLOCK", "Exklusive Raumnutzung erfordert einen Mindestumsatz von mindestens %s netto (vereinbart: %s)."
            % (fmt_euro(db.cfgn("POL_MINDESTUMSATZ_EXKLUSIV")), fmt_euro(v["Mindestumsatz"])))
    if (v["Personen"] >= db.cfgn("POL_ANZAHLUNG_PFLICHT_AB_PERSONEN") or t["Brutto"] >= db.cfgn("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ")) \
            and v["AnzahlungProzent"] <= 0:
        add("ANZAHLUNG_PFLICHT", "BLOCK", "Für Großveranstaltungen (ab %s Personen oder %s Auftragswert) ist eine Anzahlung verpflichtend."
            % (_n(db.cfgn("POL_ANZAHLUNG_PFLICHT_AB_PERSONEN")), fmt_euro(db.cfgn("POL_ANZAHLUNG_PFLICHT_AB_UMSATZ"))))
    if (v["Sonderoeffnung"] == 1 or c["SonderStunden"] >= 0.5) and t["NettoSonder"] <= 0:
        add("SONDEROEFFNUNG_ZUSCHLAG", "BLOCK", "Die Veranstaltung liegt %s Std. außerhalb der Öffnungszeit; der Zuschlag für Sonderöffnungszeiten "
            "(%s je Stunde) fehlt." % (fmt_num(c["SonderStunden"], 1), fmt_euro(db.cfgn("POL_SONDEROEFFNUNG_ZUSCHLAG_STUNDE"))))
    if c["Bewertung"] not in ("RENTABEL", "OFFEN"):
        add("MINDEST_DB", "BLOCK", "Deckungsbeitrag %s unterschreitet den Mindestdeckungsbeitrag von %s (Fehlbetrag %s)."
            % (fmt_pct(c["DBQuote"]), fmt_pct(c["ZielQuote"]), fmt_euro(c["Fehlbetrag"])))
    if v["RabattProzent"] >= db.cfgn("POL_RABATT_GENEHMIGUNG_AB") and v["RabattProzent"] > 0 and not v["RabattGenehmigtVon"]:
        add("RABATT_GENEHMIGUNG", "BLOCK", "Rabatt von %s erfordert die Genehmigung der Geschäftsführung." % fmt_pct(v["RabattProzent"]))
    if v["RabattProzent"] > db.cfgn("POL_KULANZ_MAX_PROZENT") and security.user_role == "MA" and not v["RabattGenehmigtVon"]:
        add("KULANZGRENZE", "BLOCK", "Rabatt überschreitet die Kulanzgrenze für Mitarbeiter (%s)." % fmt_pct(db.cfgn("POL_KULANZ_MAX_PROZENT")))
    ziel = db.cfgn("POL_ZAHLUNGSZIEL_" + typ)
    if v["ZahlungszielTage"] > ziel > 0:
        add("ZAHLUNGSZIEL", "WARN", "Zahlungsziel %s Tage überschreitet den Standard für diese Kundengruppe (%s Tage)." % (_n(v["ZahlungszielTage"]), _n(ziel)))
    if typ == "B2C" and v["AnzahlungProzent"] > db.cfgn("POL_ANZAHLUNG_MAX_B2C"):
        add("ANZAHLUNG_MAX", "WARN", "Anzahlung über %s bei Verbrauchern ist nach Unternehmensrichtlinie nicht vorgesehen." % fmt_pct(db.cfgn("POL_ANZAHLUNG_MAX_B2C")))
    if c["Warnung"]:
        add("KAPAZITAET", "WARN", c["Warnung"])
    return res


def has_blocker(vid):
    return any(d["Stufe"] == "BLOCK" for d in check(vid))


def as_text(vid):
    s = "".join(("[SPERRE] " if d["Stufe"] == "BLOCK" else "[Hinweis] ") + d["Text"] + "\n" for d in check(vid))
    return s or "Keine Verstöße gegen Unternehmensrichtlinien festgestellt."


def rabatt_genehmigen(vid):
    """Genehmigung eines Rabatts durch die Geschaeftsfuehrung."""
    from . import agreement
    security.require("RABATT_GENEHMIGEN")
    v = agreement.get_vorgang(vid)
    v["RabattGenehmigtVon"] = security.user_name + " am " + fmt_date(datetime.date.today())
    agreement.save_vorgang(v)
    audit.log_event("RABATT_GENEHMIGT", "Vorgang", vid, fmt_pct(v["RabattProzent"]))
