"""Programmstart: Smart Contract & Agreement Management (eigenstaendige Desktopanwendung)."""
import os
import sys

from PySide6.QtWidgets import QApplication, QDialog, QMessageBox

from avtool import APP_TITLE, backup, db, paths, security
from avtool.ui import style
from avtool.ui.main_window import LoginDialog, MainWindow


def data_dir():
    """Datenordner: neben dem Programm (portabel); falls dort nicht schreibbar, im Benutzerprofil."""
    if os.environ.get("AVTOOL_DATEN"):
        return os.environ["AVTOOL_DATEN"]
    base = os.path.dirname(sys.executable if getattr(sys, "frozen", False) else os.path.abspath(__file__))
    d = os.path.join(base, "AVTool-Daten")
    try:
        os.makedirs(d, exist_ok=True)
        with open(os.path.join(d, ".schreibtest"), "w") as f:
            f.write("ok")
        os.remove(os.path.join(d, ".schreibtest"))
        return d
    except OSError:
        d = os.path.join(os.environ.get("LOCALAPPDATA") or os.path.expanduser("~"), "AVTool-Daten")
        os.makedirs(d, exist_ok=True)
        return d


def selbsttest(app):
    """Starttest der gebauten Anwendung (wird vom Build-Server ausgefuehrt): Datenbank anlegen, Fenster aufbauen,
    Kernprozess bis zur unterzeichneten PDF durchlaufen. Schreibt selbsttest_ok.txt in den Datenordner."""
    import datetime
    from avtool import agreement, catalog, contract, document, legalcheck, signature
    from avtool.ui import widgets
    widgets.TEST_MODE = True
    d = data_dir()
    db.open_db(os.path.join(d, "selbsttest.db"))
    paths.ensure_folders()
    assert security.login("Administrator", "0000")
    for k, v in (("FIRMA_NAME", "Selbsttest GmbH"), ("FIRMA_ANSCHRIFT", "Testweg 1, 01067 Dresden"), ("FIRMA_VERTRETER", "Test"),
                 ("FIRMA_EMAIL", "info@example.org")):
        db.set_cfg(k, v)
    win = MainWindow()
    win.show()
    kid = agreement.new_kunde({"Typ": "B2C", "Vorname": "Erika", "Nachname": "Muster", "Strasse": "Weg 1", "PLZ": "01067", "Ort": "Dresden"})
    vid = agreement.new_vorgang(kid, "Hochzeit")
    v = agreement.get_vorgang(vid)
    v.update(Datum=datetime.date.today() + datetime.timedelta(days=200), Beginn="17:00", Ende="23:00", Personen=60, MindestPersonen=50, RaumID=2)
    agreement.save_vorgang(v)
    catalog.add_position(vid, 1)
    catalog.add_position(vid, 13)
    win.open_vorgang(vid)
    app.processEvents()
    cid = contract.create_draft(vid)
    legalcheck.run(cid)
    contract.approve(cid, "Selbsttest - Freigabe dokumentiert")
    contract.set_bestaetigt(cid, True)
    for rolle in ("KUNDE", "FIRMA"):
        signature.save_signature(cid, rolle, "Selbsttest", [[(10, 40), (60, 10), (120, 50)]], 300, 100)
    pfad = document.finalize_signed(cid)
    assert os.path.getsize(pfad) > 1000 and contract.is_locked(cid)
    with open(os.path.join(d, "selbsttest_ok.txt"), "w", encoding="utf-8") as f:
        f.write("Selbsttest bestanden: %s (%d Bytes)\n" % (os.path.basename(pfad), os.path.getsize(pfad)))
    db.close_db()
    return 0


def main():
    app = QApplication(sys.argv)
    app.setApplicationName(APP_TITLE)
    app.setStyleSheet(style.QSS)
    if os.environ.get("AVTOOL_SELBSTTEST"):
        try:
            return selbsttest(app)
        except Exception:  # noqa: BLE001
            import traceback
            with open(os.path.join(data_dir(), "selbsttest_fehler.txt"), "w", encoding="utf-8") as f:
                f.write(traceback.format_exc())
            return 1
    try:
        db.open_db(os.path.join(data_dir(), "avtool.db"))
        paths.ensure_folders()
    except Exception as e:  # noqa: BLE001
        QMessageBox.critical(None, APP_TITLE, "Die Datenbank konnte nicht geöffnet werden:\n%s" % e)
        return 1
    if LoginDialog().exec() != QDialog.Accepted:
        return 0
    backup.auto_backup_if_due()
    win = MainWindow()
    win.showMaximized()
    if security.is_default_pin(security.user_name):
        QMessageBox.information(win, APP_TITLE, "Sie verwenden noch die Start-PIN 0000. Bitte ändern Sie die PIN unter »Einstellungen > Benutzer und PIN«.")
    win.erinnerungen()
    code = app.exec()
    db.close_db()
    return code


if __name__ == "__main__":
    sys.exit(main())
