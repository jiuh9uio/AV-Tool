"""Unterschriften: speichert auf dem Touchscreen erfasste Unterschriften (Strichfolgen) versionsgebunden.

Rechtliche Einordnung: einfache elektronische Signatur (Art. 3 Nr. 10 eIDAS-VO) - KEINE fortgeschrittene oder
qualifizierte elektronische Signatur; ersetzt nicht die Schriftform.
"""
from . import audit, db, security
from .util import AppError, in_list, iso_stamp

MAX_PUNKTE = 1500


def _fmt(p):
    return "%s,%s" % (round(float(p[0]), 1), round(float(p[1]), 1))


def save_signature(cid, rolle, name, strokes, breite, hoehe):
    """strokes: Liste von Strichen, jeder Strich = Liste von (x, y) relativ zum Unterschriftsfeld (breite x hoehe)."""
    from . import contract
    contract.assert_editable(cid)
    c = contract.get_contract(cid)
    if not in_list(c["Status"], "Freigegeben|Versendet"):
        raise AppError("Nur freigegebene Vertragsversionen können unterzeichnet werden.")
    if not str(name or "").strip():
        raise AppError("Bitte den Namen des Unterzeichnenden angeben.")
    strokes = [s for s in (strokes or []) if s]
    if not strokes:
        raise AppError("Die Unterschrift ist leer.")
    rolle = rolle.upper()
    if rolle not in ("KUNDE", "FIRMA"):
        raise AppError("Unbekannte Rolle")
    for s in db.find("tblSignaturen", VertragID=cid, Rolle=rolle):      # Wiederholen: vorhandene ersetzen
        db.delete_where("tblSigStriche", SignaturID=s["ID"])
        db.delete("tblSignaturen", s["ID"])
    zeit = iso_stamp()
    sig_id = db.insert("tblSignaturen", dict(VertragID=cid, Rolle=rolle, Name=name, Zeit=zeit, Breite=breite, Hoehe=hoehe,
                                             Benutzer=security.user_name))
    nr = 0
    for s in strokes:
        for i in range(0, len(s), MAX_PUNKTE):
            teil = s[max(0, i - 1) if i else 0:i + MAX_PUNKTE]
            nr += 1
            db.insert("tblSigStriche", dict(SignaturID=sig_id, Nr=nr, Punkte=";".join(_fmt(p) for p in teil)))
    if rolle == "KUNDE":
        db.update("tblVertraege", cid, {"SigKundeName": name, "SigKundeAm": zeit})
    else:
        db.update("tblVertraege", cid, {"SigFirmaName": name, "SigFirmaAm": zeit})
    audit.log_event("UNTERSCHRIFT_ERFASST", "Vertrag", cid, "%s: %s (%d Striche), Version %d" % (rolle, name, nr, int(c["Version"])))
    return sig_id


def signature_id(cid, rolle):
    rows = db.find("tblSignaturen", VertragID=cid, Rolle=rolle.upper())
    return int(rows[-1]["ID"]) if rows else 0


def get_signature(cid, rolle):
    """None oder dict(Name, Zeit, Breite, Hoehe, strokes=[[(x, y), ...], ...])."""
    sid = signature_id(cid, rolle)
    if not sid:
        return None
    s = db.get("tblSignaturen", sid)
    strokes = []
    for r in db.find("tblSigStriche", order="Nr", SignaturID=sid):
        pts = []
        for p in r["Punkte"].split(";"):
            q = p.split(",")
            if len(q) == 2:
                pts.append((float(q[0]), float(q[1])))
        if pts:
            strokes.append(pts)
    return {"Name": s["Name"], "Zeit": s["Zeit"], "Breite": s["Breite"], "Hoehe": s["Hoehe"], "strokes": strokes}
