"""Audit Engine: Aenderungsprotokoll mit Hash-Verkettung (nur anfuegbar; Aenderungen verhindert ein DB-Trigger)."""
from . import db
from .util import iso_stamp, sha256_text


def _hash(vor, id_, zeit, benutzer, aktion, objekt, objekt_id, details):
    return sha256_text("|".join([vor, str(id_), zeit, benutzer, aktion, objekt, objekt_id, details]))


def log_event(aktion, objekt, objekt_id, details="", benutzer=None):
    from . import security
    benutzer = security.user_name if benutzer is None else benutzer
    details = str(details)
    if len(details) > 2000:
        details = details[:2000] + " [...]"
    last = db.con().execute("SELECT Hash FROM tblAudit ORDER BY ID DESC LIMIT 1").fetchone()
    vor = last[0] if last else ""
    id_ = db.next_id("tblAudit")
    zeit = iso_stamp()
    db.insert("tblAudit", dict(ID=id_, Zeit=zeit, Benutzer=benutzer, Aktion=aktion, Objekt=objekt, ObjektID=str(objekt_id),
                               Details=details, VorHash=vor, Hash=_hash(vor, id_, zeit, benutzer, aktion, objekt, str(objekt_id), details)))


def verify_chain():
    """Liefert 0, wenn die Kette unversehrt ist, sonst die ID des ersten fehlerhaften Eintrags."""
    vor = ""
    for r in db.all_rows("tblAudit", order="ID"):
        if r["VorHash"] != vor:
            return int(r["ID"])
        h = _hash(vor, int(r["ID"]), r["Zeit"], r["Benutzer"], r["Aktion"], r["Objekt"], r["ObjektID"], r["Details"])
        if h != r["Hash"]:
            return int(r["ID"])
        vor = h
    return 0
