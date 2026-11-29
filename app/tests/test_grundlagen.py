"""Hilfsfunktionen, Anmeldung/Rollen, Audit, Datenbank-Trigger."""
import sqlite3

import pytest

from avtool import audit, db, security, util
from avtool.util import AppError


def test_waehrungsformat():
    assert util.fmt_euro(1234.5) == "1.234,50 €"
    assert util.fmt_num(999.995, 2) == "1.000,00"
    assert util.fmt_num(0.5, 2) == "0,50"


def test_zahlenparser():
    assert util.to_num("1.234,56") == pytest.approx(1234.56)
    assert util.to_num("12.5") == pytest.approx(12.5)


def test_datum():
    assert util.fmt_date(util.to_date("24.12.2026")) == "24.12.2026"
    assert util.to_date("31.02.2026") is None


def test_dauer_prozent_runden():
    assert util.dauer_std("18:00", "01:00") == pytest.approx(7)
    assert util.max_percent("bis 30 Tage: 50 %, danach 90 %") == pytest.approx(90)
    assert util.round_up(101, 10) == pytest.approx(110)


def test_sha256():
    assert util.sha256_text("abc") == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"
    assert util.sha256_text("") == "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"


def test_anmeldung_und_start_pin():
    assert security.login("Administrator", "0000")
    assert not security.login("Administrator", "9999")
    assert security.is_default_pin("Administrator")
    security.set_pin("Administrator", "4711")
    assert not security.is_default_pin("Administrator")
    assert security.login("Administrator", "4711")
    with pytest.raises(AppError):
        security.set_pin("Administrator", "12")


def test_rollen_und_kundenmodus():
    security.set_session("Testlauf", "MA")
    assert not security.can("RICHTLINIEN")
    assert not security.can("FREIGABE_ROT")
    security.set_session("Testlauf", "MA", True)
    assert not security.can("INTERN_SEHEN")
    security.set_session("Testlauf", "ADMIN")
    assert security.can("INTERN_SEHEN")
    with pytest.raises(AppError):
        security.set_session("Testlauf", "MA")
        security.require("BENUTZER")


def test_audit_kette_und_unveraenderlichkeit():
    audit.log_event("TEST", "Objekt", 1, "eins")
    audit.log_event("TEST", "Objekt", 2, "zwei")
    assert audit.verify_chain() == 0
    with pytest.raises(sqlite3.IntegrityError):
        db.con().execute("UPDATE tblAudit SET Details = 'manipuliert' WHERE ID = 1")
    with pytest.raises(sqlite3.IntegrityError):
        db.con().execute("DELETE FROM tblAudit")
    assert audit.verify_chain() == 0


def test_audit_manipulation_wird_erkannt():
    audit.log_event("TEST", "Objekt", 1, "eins")
    audit.log_event("TEST", "Objekt", 2, "zwei")
    # Angriff mit Vollzugriff auf die Datei: Trigger entfernen und Eintrag aendern
    db.con().execute("DROP TRIGGER trg_audit_upd")
    db.con().execute("UPDATE tblAudit SET Details = 'manipuliert' WHERE ID = 1")
    assert audit.verify_chain() > 0


def test_erstbefuellung():
    assert len(db.all_rows("tblKlauseln")) == 48
    assert len(db.all_rows("tblRecht")) == 121
    assert len(db.all_rows("tblRechtsprechung")) == 0
    assert db.cfgn("POL_MIN_DB_PROZENT") == 25
