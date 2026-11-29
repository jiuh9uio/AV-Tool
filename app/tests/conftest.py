import datetime
import os
import sys

import pytest

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from avtool import agreement, db, security  # noqa: E402


@pytest.fixture(autouse=True)
def frische_datenbank(tmp_path):
    db.open_db(":memory:")
    security.set_session("Testlauf", "ADMIN")
    db.set_cfg("PFAD_BASIS", str(tmp_path))
    yield
    db.close_db()
    security.set_session("", "")


def heute(plus=0):
    return datetime.date.today() + datetime.timedelta(days=plus)


def set_firma():
    db.set_cfg("FIRMA_NAME", "Testhotel Elbblick GmbH")
    db.set_cfg("FIRMA_ANSCHRIFT", "Uferweg 5, 01067 Dresden")
    db.set_cfg("FIRMA_VERTRETER", "Geschäftsführerin Anna Test")
    db.set_cfg("FIRMA_EMAIL", "info@example.org")
    db.set_cfg("GERICHTSSTAND_ORT", "Dresden")


def make_kunde(typ="B2C", kaufmann=0):
    d = {"Typ": typ, "Kaufmann": kaufmann, "Strasse": "Hauptstraße 1", "PLZ": "01067", "Ort": "Dresden", "Email": "kunde@example.org"}
    if typ == "B2C":
        d.update(Anrede="Frau", Vorname="Erika", Nachname="Mustermann")
    else:
        d.update(Firma="Beispiel Maschinenbau GmbH", Vertreter="Geschäftsführer Max Beispiel", Anrede="Herr", Vorname="Max", Nachname="Beispiel")
    return agreement.new_kunde(d)


def make_vorgang(kid, art, personen, tage_voraus):
    vid = agreement.new_vorgang(kid, art)
    v = agreement.get_vorgang(vid)
    v.update(Datum=heute(tage_voraus), Beginn="17:00", Ende="23:00", Personen=personen, MindestPersonen=personen - 10, RaumID=2,
             AnzahlungProzent=30, AnzahlungFaellig=heute(14))
    agreement.save_vorgang(v)
    return vid


STROKES = [[(10, 10), (50, 40), (90, 12), (140, 44)], [(150, 20), (200, 60)]]


def clause_row(cid, key):
    rows = db.find("tblVertragsklauseln", VertragID=cid, KlauselKey=key)
    return rows[-1] if rows else None


def finding_for(cid, nr, teil):
    """Stufe der (letzten) Feststellung einer Klausel, deren Begruendung/Rechtsgrundlage den Teiltext enthaelt."""
    st = ""
    for r in db.find("tblPruefung", order="ID", VertragID=cid, Instanz="VALIDIERUNG"):
        if int(r["KlauselNr"]) == int(nr) and teil.lower() in (r["Begruendung"] + r["Rechtsgrundlage"]).lower():
            st = r["Stufe"]
    return st


def has_attack(cid, teil):
    return any(teil.lower() in r["Titel"].lower() for r in db.find("tblPruefung", VertragID=cid, Instanz="GEGENPRUEFUNG"))
