"""Ordnerstruktur der lokalen Dokumentenablage."""
import os
import tempfile

from . import db
from .util import AppError, safe_name

BEREICHE = ["Kunden", "Absprachen", "Angebote", "Vertragsentwürfe", "Unterzeichnete Verträge", "Vertragsnachträge",
            "Stornierungen", "Rechtsdatenbank", "Vorlagen", "Versandprotokolle", "Datensicherungen"]
_tmp = None


def base_path():
    global _tmp
    p = db.cfg("PFAD_BASIS")
    if not p:
        if db.path() in (None, ":memory:"):
            if _tmp is None:
                _tmp = tempfile.mkdtemp(prefix="avtool_")
            p = _tmp
        else:
            p = os.path.dirname(os.path.abspath(db.path()))
    p = p.rstrip("/\\") or p
    return os.path.join(p, "Vertragsmanagement")


def ensure_folders():
    """Legt die Ordnerstruktur an (idempotent)."""
    b = base_path()
    if b.lower().startswith("http"):
        raise AppError("Der Basisordner liegt in einem Cloud-Ordner. Bitte unter Einstellungen > Pfade einen lokalen Basisordner (PFAD_BASIS) eintragen.")
    os.makedirs(b, exist_ok=True)
    for x in BEREICHE:
        os.makedirs(os.path.join(b, x), exist_ok=True)


def bereichs_ordner(bereich):
    ensure_folders()
    return os.path.join(base_path(), bereich)


def vorgangs_ordner_name(vid, bereich):
    return os.path.join(base_path(), bereich, safe_name(vid))


def vorgangs_ordner(vid, bereich):
    ensure_folders()
    p = vorgangs_ordner_name(vid, bereich)
    os.makedirs(p, exist_ok=True)
    return p


def list_files(vid, suche=""):
    """Alle Dateien eines Vorgangs ueber alle Bereiche: Liste vollstaendiger Pfade."""
    res = []
    for b in BEREICHE:
        p = vorgangs_ordner_name(vid, b)
        if os.path.isdir(p):
            for f in sorted(os.listdir(p)):
                full = os.path.join(p, f)
                if os.path.isfile(full) and (not suche or suche.lower() in f.lower()):
                    res.append(full)
    return res
