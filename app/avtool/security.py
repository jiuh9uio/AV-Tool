"""Rollen- und Rechteverwaltung, Anmeldung, Kundenmodus.

Rollen: ADMIN (alles), GF (Geschaeftsfuehrung: Freigaben, Richtlinien), MA (Mitarbeiter).
"""
import hashlib
import secrets

from . import audit, db
from .util import AppError

user_name = ""
user_role = ""
kundenmodus = False


def set_session(name, role, kunde=False):
    global user_name, user_role, kundenmodus
    user_name, user_role, kundenmodus = name, role, kunde


def pin_hash(salt, pin):
    return hashlib.sha256((salt + pin).encode("utf-8")).hexdigest()


def _user(name):
    rows = db.find("tblBenutzer", Name=name)
    return rows[0] if rows else None


def login(name, pin):
    u = _user(name)
    if not u or u["Aktiv"] != 1:
        return False
    if pin_hash(u["PinSalt"], pin) != u["PinHash"]:
        audit.log_event("ANMELDUNG_FEHLGESCHLAGEN", "Benutzer", name, benutzer=name)
        return False
    set_session(name, u["Rolle"], False)
    audit.log_event("ANMELDUNG", "Benutzer", name)
    return True


def check_pin(name, pin):
    u = _user(name)
    return bool(u) and pin_hash(u["PinSalt"], pin) == u["PinHash"]


def set_pin(name, pin):
    u = _user(name)
    if not u:
        raise AppError("Benutzer nicht gefunden")
    if len(pin) < 4:
        raise AppError("Die PIN muss mindestens 4 Zeichen haben")
    salt = secrets.token_hex(8)
    db.update("tblBenutzer", u["ID"], {"PinSalt": salt, "PinHash": pin_hash(salt, pin)})
    audit.log_event("PIN_GEAENDERT", "Benutzer", name)


def is_default_pin(name):
    return check_pin(name, "0000")


def can(recht):
    r = recht.upper()
    if r == "INTERN_SEHEN":
        return (not kundenmodus) and bool(user_name)
    if r in ("VORGANG_BEARBEITEN", "VERTRAG_ERSTELLEN", "VERSAND"):
        return bool(user_name)
    if r == "FREIGABE_STANDARD":
        return bool(user_name) and not kundenmodus
    if r in ("FREIGABE_RISIKO", "RABATT_GENEHMIGEN", "RICHTLINIEN", "KATALOG_PFLEGEN", "KLAUSELN_PFLEGEN", "RECHT_PFLEGEN"):
        return user_role in ("ADMIN", "GF") and not kundenmodus
    if r in ("BENUTZER", "LOESCHEN", "FREIGABE_ROT"):
        return user_role == "ADMIN" and not kundenmodus
    return False


def require(recht):
    if not can(recht):
        raise AppError(f"Keine Berechtigung für diese Aktion ({recht}).")
