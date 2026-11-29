"""Legal Knowledge Base: lokal gespeicherte, erweiterbare Rechtsdatenbank (tblRecht, tblRechtsprechung).

Die Erstbefuellung ist NICHT verifiziert. Eine Rechtsgrundlage gilt erst als verifiziert, wenn ein Benutzer sie
gegen die amtliche Quelle geprueft und dies dokumentiert hat. Das System nimmt selbst keine Verifizierung vor.
"""
import csv
import datetime
import os

from . import audit, db, security
from .util import AppError

ST_UNVERIFIZIERT = "NICHT_VERIFIZIERT"
ST_GEPRUEFT = "MANUELL_GEPRUEFT"
_IMPORT_FELDER = ["ID", "Gesetz", "Paragraf", "Absatz", "Rechtsgebiet", "Kurzinhalt", "Anwendungsbereich", "Quelle", "Rechtsprechung"]


def exists(rid):
    return db.get("tblRecht", rid) is not None


def status(rid):
    """Status einer Rechtsgrundlage: OK | UNVERIFIZIERT | VERALTET | FEHLT"""
    r = db.get("tblRecht", rid)
    if r is None:
        return "FEHLT"
    if r["Verifiziert"] != ST_GEPRUEFT or not r["LetztePruefung"]:
        return "UNVERIFIZIERT"
    if (datetime.date.today() - r["LetztePruefung"]).days > int(db.cfgn("POL_RECHT_PRUEFINTERVALL_TAGE")):
        return "VERALTET"
    return "OK"


def _ids(ids):
    return [p.strip() for p in str(ids or "").split(";") if p.strip()]


def status_of_list(ids):
    """Schlechtester Status einer mit ; getrennten Liste von Rechtsgrundlagen."""
    lst = _ids(ids)
    if not lst:
        return "KEINE"
    worst = "OK"
    for p in lst:
        s = status(p)
        if s == "FEHLT":
            worst = "FEHLT"
        elif s == "UNVERIFIZIERT" and worst != "FEHLT":
            worst = "UNVERIFIZIERT"
        elif s == "VERALTET" and worst == "OK":
            worst = "VERALTET"
    return worst


def zitat(rid):
    r = db.get("tblRecht", rid)
    if r is None:
        return rid + " (nicht in Rechtsdatenbank)"
    return (r["Paragraf"] + " " + r["Absatz"]).strip() + " " + r["Gesetz"]


def zitat_liste(ids):
    return "; ".join(zitat(p) for p in _ids(ids))


def count_outdated():
    return sum(1 for r in db.all_rows("tblRecht") if status(r["ID"]) != "OK")


def mark_verified(rid, stand):
    """Dokumentiert die manuelle Pruefung einer Rechtsgrundlage gegen die amtliche Quelle."""
    security.require("RECHT_PFLEGEN")
    if db.get("tblRecht", rid) is None:
        raise AppError("Rechtsgrundlage nicht gefunden: " + rid)
    if not str(stand or "").strip():
        raise AppError("Bitte den geprüften Gültigkeitsstand angeben (z. B. Datum der letzten Gesetzesänderung laut amtlicher Quelle).")
    db.update("tblRecht", rid, {"Verifiziert": ST_GEPRUEFT, "LetztePruefung": datetime.date.today(), "Stand": stand,
                                "GeprueftVon": security.user_name})
    audit.log_event("RECHT_VERIFIZIERT", "Recht", rid, "Stand: " + stand)


def import_csv(pfad):
    """Manueller Import aktualisierter Rechtsinformationen (Semikolon-getrennt, Kopfzeile mit Feldnamen wie in tblRecht).

    Importierte Eintraege sind stets NICHT_VERIFIZIERT. Rueckgabe: Anzahl importierter/aktualisierter Eintraege.
    """
    security.require("RECHT_PFLEGEN")
    if not os.path.isfile(pfad):
        raise AppError("Datei nicht gefunden: " + pfad)
    n = 0
    with open(pfad, encoding="utf-8-sig", newline="") as f:
        for row in csv.DictReader(f, delimiter=";"):
            d = {k.strip(): (v or "").strip() for k, v in row.items() if k and k.strip() in _IMPORT_FELDER}
            if not d.get("ID") or not d.get("Quelle"):
                continue
            d.update(Verifiziert=ST_UNVERIFIZIERT, Stand="", GeprueftVon="", LetztePruefung=None)
            if db.get("tblRecht", d["ID"]) is not None:
                db.update("tblRecht", d["ID"], d)
            else:
                db.insert("tblRecht", d)
            n += 1
    audit.log_event("RECHT_IMPORT", "Recht", pfad, "%d Einträge (nicht verifiziert)" % n)
    return n
