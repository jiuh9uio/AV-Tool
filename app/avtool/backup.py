"""Automatische lokale Datensicherung der Datenbank (konsistente Kopie ueber die SQLite-Backup-Funktion)
sowie optionale Sicherung auf einen externen Datentraeger."""
import glob
import os
import shutil
import sqlite3

from . import audit, db, paths
from .util import AppError, file_stamp, iso_stamp


def _copy_db(ziel):
    dst = sqlite3.connect(ziel)
    try:
        db.con().backup(dst)
    finally:
        dst.close()


def backup_now(extern=True):
    """Erstellt eine Sicherung. Rueckgabe: Hinweistext mit Pfad."""
    name = "AVTool_Sicherung_%s.db" % file_stamp()
    ziel = os.path.join(paths.bereichs_ordner("Datensicherungen"), name)
    _copy_db(ziel)
    db.set_cfg("SYS_LETZTES_BACKUP", iso_stamp())
    audit.log_event("BACKUP", "System", ziel)
    _prune()
    text = ziel
    ext = db.cfg("PFAD_BACKUP_EXTERN")
    if extern and ext:
        try:
            if not os.path.isdir(ext):
                raise OSError("Externer Sicherungsordner nicht erreichbar")
            shutil.copy2(ziel, os.path.join(ext, name))
            audit.log_event("BACKUP_EXTERN", "System", os.path.join(ext, name))
            text += "\nZusätzlich: " + os.path.join(ext, name)
        except OSError as e:
            audit.log_event("BACKUP_EXTERN_FEHLER", "System", ext, str(e))
            text += "\nACHTUNG: Externe Sicherung fehlgeschlagen (%s)." % e
    return text


def backup_to(ordner):
    """Sicherung der Datenbank und der Dokumentenablage in einen frei gewaehlten Ordner."""
    if not os.path.isdir(ordner):
        raise AppError("Ordner nicht gefunden: " + ordner)
    ziel = os.path.join(ordner, "AVTool_Sicherung_%s.db" % file_stamp())
    _copy_db(ziel)
    audit.log_event("BACKUP_EXTERN", "System", ziel)
    return ziel


def _prune():
    behalten = max(3, int(db.cfgn("POL_BACKUP_ANZAHL")))
    dateien = sorted(glob.glob(os.path.join(paths.bereichs_ordner("Datensicherungen"), "AVTool_Sicherung_*.db")))
    for f in dateien[:-behalten]:
        try:
            os.remove(f)
        except OSError:
            pass


def auto_backup_if_due():
    """Taegliche automatische Sicherung beim Start."""
    if db.cfg("SYS_LETZTES_BACKUP")[:10] != iso_stamp()[:10]:
        try:
            backup_now(True)
        except Exception:
            pass
