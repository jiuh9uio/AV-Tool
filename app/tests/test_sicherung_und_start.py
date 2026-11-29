"""Datensicherung und Starttest des Programms."""
import os
import sqlite3
import subprocess
import sys

from avtool import backup, db


def test_datensicherung_erzeugt_lesbare_kopie(tmp_path):
    db.set_cfg("PFAD_BASIS", str(tmp_path))
    ext = tmp_path / "extern"
    ext.mkdir()
    db.set_cfg("PFAD_BACKUP_EXTERN", str(ext))
    text = backup.backup_now(True)
    pfad = text.split("\n")[0]
    assert os.path.exists(pfad) and len(list(ext.iterdir())) == 1
    c = sqlite3.connect(pfad)
    assert c.execute("SELECT COUNT(*) FROM tblKlauseln").fetchone()[0] == 48
    c.close()
    assert db.cfg("SYS_LETZTES_BACKUP")
    assert os.path.exists(backup.backup_to(str(ext)))


def test_programmstart_selbsttest(tmp_path):
    """Startet das Programm als eigenen Prozess im Selbsttestmodus (wie auf dem Build-Server die fertige EXE)."""
    env = dict(os.environ, QT_QPA_PLATFORM="offscreen", AVTOOL_SELBSTTEST="1", AVTOOL_DATEN=str(tmp_path))
    main = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "main.py")
    r = subprocess.run([sys.executable, main], env=env, capture_output=True, text=True, timeout=180)
    fehler = tmp_path / "selbsttest_fehler.txt"
    assert r.returncode == 0, (fehler.read_text(encoding="utf-8") if fehler.exists() else r.stderr[-2000:])
    assert (tmp_path / "selbsttest_ok.txt").exists()
