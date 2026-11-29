"""Oberflaechentest (ohne Bildschirm): durchlaeuft den Kernprozess ueber die echten Formulare
von der Absprache bis zur unterzeichneten PDF. Optional werden Bildschirmfotos gespeichert (AVTOOL_SCREENSHOTS)."""
import datetime
import os

os.environ.setdefault("QT_QPA_PLATFORM", "offscreen")

import pytest
from PySide6.QtCore import QPoint, Qt
from PySide6.QtTest import QTest
from PySide6.QtWidgets import QApplication

from avtool import agreement, catalog, contract, db, legalcheck, security, signature
from avtool.ui import style, widgets
from avtool.ui.main_window import MainWindow
from avtool.ui.widgets import SignatureDialog, SignaturePad

SHOTS = os.environ.get("AVTOOL_SCREENSHOTS", "")


@pytest.fixture(scope="module")
def app():
    a = QApplication.instance() or QApplication([])
    a.setStyleSheet(style.QSS)
    widgets.TEST_MODE = True
    return a


def shot(w, name):
    if SHOTS:
        os.makedirs(SHOTS, exist_ok=True)
        QApplication.processEvents()
        w.grab().save(os.path.join(SHOTS, name + ".png"))


def firma(tmp_path):
    db.set_cfg("PFAD_BASIS", str(tmp_path))
    for k, v in (("FIRMA_NAME", "Hotel & Restaurant Elbblick GmbH"), ("FIRMA_ANSCHRIFT", "Uferweg 5, 01067 Dresden"),
                 ("FIRMA_VERTRETER", "Geschäftsführerin Anna Test"), ("FIRMA_EMAIL", "info@example.org"),
                 ("FIRMA_REGISTER", "Amtsgericht Dresden HRB 00000"), ("FIRMA_BANK", "IBAN DE00 0000 0000 0000 0000 00")):
        db.set_cfg(k, v)


def test_signaturfeld_zeichnet_striche(app):
    pad = SignaturePad()
    pad.resize(700, 230)
    pad.show()
    QTest.mousePress(pad, Qt.LeftButton, Qt.NoModifier, QPoint(50, 100))
    for x in range(60, 300, 20):
        QTest.mouseMove(pad, QPoint(x, 100 + (x % 40)))
    QTest.mouseRelease(pad, Qt.LeftButton, Qt.NoModifier, QPoint(300, 120))
    assert len(pad.strokes) == 1 and len(pad.strokes[0]) > 5
    pad.clear()
    assert pad.is_empty()


def test_kernprozess_ueber_die_oberflaeche(app, tmp_path):
    firma(tmp_path)
    security.set_session("Administrator", "ADMIN")
    win = MainWindow()
    win.resize(1366, 768)
    win.show()
    shot(win, "01_dashboard")

    kid = agreement.new_kunde({"Typ": "B2C"})
    vid = agreement.new_vorgang(kid, "Hochzeit")
    win.open_vorgang(vid)
    page = win._temp
    # --- Absprache ueber die Maske erfassen
    page.w[("k", "Anrede")].setCurrentText("Frau")
    page.w[("k", "Vorname")].setText("Erika")
    page.w[("k", "Nachname")].setText("Mustermann")
    page.w[("k", "Strasse")].setText("Hauptstraße 1")
    page.w[("k", "PLZ")].setText("01067")
    page.w[("k", "Ort")].setText("Dresden")
    page.w[("k", "Email")].setText("kunde@example.org")
    page.w[("v", "Datum")].set_value(datetime.date.today() + datetime.timedelta(days=200))
    page.w[("v", "Beginn")].setEditText("16:00")
    page.w[("v", "Ende")].setEditText("23:00")
    page.w[("v", "Personen")].setValue(80)
    page.w[("v", "MindestPersonen")].setValue(70)
    page.w[("v", "RaumID")].setCurrentText("Saal")
    page.w[("v", "AnzahlungProzent")].setValue(30)
    page.w[("v", "AnzahlungFaellig")].set_value(datetime.date.today() + datetime.timedelta(days=14))
    shot(win, "02_absprache")
    page.abs_inner.setCurrentIndex(1)
    shot(win, "03_absprache_veranstaltung")
    # dynamische Maske: Firmenfelder nur bei Geschaeftskunden
    form = page._form_of[page.w[("k", "Firma")]]
    assert not form.isRowVisible(page.w[("k", "Firma")])
    page.w[("k", "Typ")].setCurrentText("Geschäftskunde")
    assert form.isRowVisible(page.w[("k", "Firma")])
    page.w[("k", "Typ")].setCurrentText("Privatkunde (Verbraucher)")
    # Tagung blendet Dekoration aus
    page.w[("v", "Veranstaltungsart")].setCurrentText("Tagung")
    assert not page._form_of[page.w[("v", "Dekoration")]].isRowVisible(page.w[("v", "Dekoration")])
    page.w[("v", "Veranstaltungsart")].setCurrentText("Hochzeit")
    assert page._form_of[page.w[("v", "Dekoration")]].isRowVisible(page.w[("v", "Dekoration")])

    # --- Leistungen (Reiterwechsel speichert die Absprache)
    page.tabs.setCurrentIndex(1)
    v = agreement.get_vorgang(vid)
    assert v["Personen"] == 80 and agreement.kunde_of(vid)["PLZ"] == "01067"
    assert page.tiles.count() >= 5
    page.kat.setCurrentRow(1)
    for lid in (1, 14, 20):
        page.add_leistung(lid)
    assert page.pos.rowCount() == 3
    page.pos.selectRow(0)
    page.change_menge(1)
    page.change_menge(-1)
    assert "Gesamt: 8.782,80" in page.lbl_brutto.text()
    assert "INTERN" in page.lbl_intern.text()
    shot(win, "04_leistungen")

    # --- Kundenmodus blendet Internes aus
    page.toggle_kundenmodus()
    assert security.kundenmodus and not page.tabs.isTabVisible(2) and not page.tabs.isTabVisible(4)
    assert page.lbl_intern.isHidden()
    shot(win, "05_leistungen_kundenmodus")
    page.toggle_kundenmodus()
    assert not security.kundenmodus and page.tabs.isTabVisible(2)

    # --- Kalkulation
    page.tabs.setCurrentIndex(2)
    assert page.ksug.rowCount() == 7 and "INTERNE KALKULATION" in page.kreport.toPlainText()
    page.ksug.selectRow(0)
    assert len(page.kgrund.toPlainText()) > 50
    shot(win, "06_kalkulation")

    # --- Vertrag: Vorschau, Version, Pruefung, Freigabe
    page.tabs.setCurrentIndex(3)
    assert "Erika Mustermann" in page.vtext.toPlainText() and "Deckungsbeitrag" not in page.vtext.toPlainText()
    page.save_version()
    cid = contract.latest_contract_id(vid)
    assert cid > 0 and page.cid == cid
    page.run_check()
    assert page.vfind.rowCount() > 10
    page.vfind.selectRow(0)
    assert "Begründung" in page.vdetail.toPlainText()
    shot(win, "07_vertrag_pruefung")
    page.approve()
    assert contract.get_contract(cid)["Status"] == "Freigegeben"

    # --- Abschluss: Bestaetigung, Unterschriften, finale PDF
    page.tabs.setCurrentIndex(5)
    page.abest.setChecked(True)
    page.a_bestaetigt()
    dlg = SignatureDialog(page, cid, "KUNDE")
    dlg.show()
    QTest.mousePress(dlg.pad, Qt.LeftButton, Qt.NoModifier, QPoint(60, 120))
    for i, x in enumerate(range(80, 420, 15)):
        QTest.mouseMove(dlg.pad, QPoint(x, 120 + (30 if i % 2 else -30)))
    QTest.mouseRelease(dlg.pad, Qt.LeftButton, Qt.NoModifier, QPoint(420, 120))
    shot(dlg, "08_unterschrift")
    dlg.accept_sig()
    signature.save_signature(cid, "FIRMA", "Anna Test", [[(10, 60), (80, 20), (150, 70), (220, 30)]], 300, 100)
    page.a_final()
    c = contract.get_contract(cid)
    assert c["Gesperrt"] == 1 and len(c["PdfHash"]) == 64 and os.path.exists(c["PdfPfad"])
    with open(c["PdfPfad"], "rb") as f:
        assert f.read(5) == b"%PDF-"
    assert os.path.exists(c["PdfPfad"] + ".sha256.txt")
    assert "unverändert" in contract.verify_integrity(cid)
    shot(win, "09_abschluss")
    if SHOTS:
        import shutil
        shutil.copy(c["PdfPfad"], os.path.join(SHOTS, "vertrag_unterzeichnet.pdf"))

    # --- Aenderung nach Abschluss fuehrt zu einem Nachtrag
    page.tabs.setCurrentIndex(0)
    page.w[("v", "Personen")].setValue(90)
    page.tabs.setCurrentIndex(3)
    assert "weicht" in page.lbl_impact.text()
    page.cid = 0
    page.save_version()
    assert contract.get_contract(page.cid)["Art"] == "Nachtrag"

    # --- Akte, Dashboard, Stammdaten
    page.tabs.setCurrentIndex(4)
    assert page.jlist.rowCount() >= 3 and page.dlist.count() >= 1
    shot(win, "10_akte")
    page.close_page()
    assert win.stack.currentWidget() is win.dashboard
    win.dashboard.show_kpi("ANZAHLUNG_OFFEN")
    assert win.dashboard.liste.rowCount() == 1
    shot(win, "11_dashboard_kennzahl")
    win.show_liste()
    assert win.liste.liste.rowCount() == 1
    for tbl, titel, recht in (("tblKatalog", "Leistungskatalog", "KATALOG_PFLEGEN"), ("tblKlauseln", "Klauselbibliothek", "KLAUSELN_PFLEGEN"),
                              ("tblRecht", "Rechtsdatenbank", "RECHT_PFLEGEN"), ("tblAudit", "Audit-Protokoll", "NIE")):
        win.open_editor(tbl, titel, recht)
        ed = win._temp
        assert ed.liste.rowCount() > 0
        ed.liste.selectRow(0)
    shot(win, "12_rechtsdatenbank")
    win.open_editor("tblConfig", "Unternehmensrichtlinien", "RICHTLINIEN", "Gruppe", "Richtlinie")
    ed = win._temp
    ed.liste.selectRow(0)
    ed.f["Wert"].setText("25")
    ed.save()
    assert db.cfg(ed.key) == "25"
    win.show_settings()
    shot(win, "13_einstellungen")
    win.close()
