"""Hauptfenster: Anmeldung, Navigation, Dashboard, Vorgangsliste, Neuanlage."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import (QDialog, QFrame, QGridLayout, QHBoxLayout, QLabel, QLineEdit, QMainWindow, QStackedWidget, QVBoxLayout,
                               QWidget)

from .. import APP_TITLE, agreement, backup, db, mail, security
from ..util import AppError, fmt_date, fmt_euro
from . import style
from .stamm import SettingsPage, TableEditor
from .vorgang import TYP_TEXT, VorgangPage
from .widgets import ask, button, combo, fill_table, guard, info, label, selected_key, table, warn

KPIS = [("OFFENE_ABSPRACHEN", "Offene Absprachen"), ("UNBESTAETIGT", "Unbestätigte Veranstaltungen"),
        ("UNTERSCHRIFT_OFFEN", "Ausstehende Vertragsunterschriften"), ("ANSTEHEND", "Anstehende Veranstaltungen (30 Tage)"),
        ("ANZAHLUNG_OFFEN", "Offene Anzahlungen"), ("ANGEBOT_LAEUFT_AB", "Auslaufende Angebotsfristen"),
        ("RECHT_WARNUNG", "Rechtliche Warnmeldungen"), ("UNRENTABEL", "Unrentable Veranstaltungen"),
        ("UMSATZ", "Erwarteter Umsatz (netto)"), ("RISIKO", "Vertrags- und Stornorisiken")]


class _PinPad(QDialog):
    def __init__(self, parent, titel, fester_benutzer=""):
        super().__init__(parent)
        self.setWindowTitle(titel)
        lay = QVBoxLayout(self)
        lay.addWidget(label(titel, "h1"))
        namen = [u["Name"] for u in db.all_rows("tblBenutzer") if u["Aktiv"] == 1]
        self.user = combo(namen)
        if fester_benutzer:
            self.user.setCurrentText(fester_benutzer)
            self.user.setEnabled(False)
        lay.addWidget(label("Benutzer", "hint"))
        lay.addWidget(self.user)
        lay.addWidget(label("PIN", "hint"))
        self.pin = QLineEdit()
        self.pin.setEchoMode(QLineEdit.Password)
        self.pin.returnPressed.connect(self.ok)
        lay.addWidget(self.pin)
        grid = QGridLayout()
        for i in range(1, 10):
            grid.addWidget(button(str(i), lambda _=False, z=str(i): self.pin.setText(self.pin.text() + z)), (i - 1) // 3, (i - 1) % 3)
        grid.addWidget(button("Löschen", lambda: self.pin.setText("")), 3, 0)
        grid.addWidget(button("0", lambda: self.pin.setText(self.pin.text() + "0")), 3, 1)
        grid.addWidget(button("OK", self.ok, "primary"), 3, 2)
        lay.addLayout(grid)
        lay.addWidget(button("Abbrechen", self.reject))
        self.setMinimumWidth(420)

    def ok(self):
        raise NotImplementedError


class LoginDialog(_PinPad):
    def __init__(self, parent=None):
        super().__init__(parent, "Anmeldung")

    def ok(self):
        if security.login(self.user.currentText(), self.pin.text()):
            self.accept()
        else:
            self.pin.setText("")
            warn(self, "Anmeldung fehlgeschlagen. Bitte Benutzer und PIN prüfen.")


class PinDialog(_PinPad):
    """PIN-Abfrage zum Verlassen des Kundenmodus."""

    def __init__(self, parent, benutzer):
        super().__init__(parent, "Kundenmodus verlassen", benutzer)

    def ok(self):
        if security.check_pin(self.user.currentText(), self.pin.text()):
            self.accept()
        else:
            self.pin.setText("")
            warn(self, "PIN falsch.")

    @staticmethod
    def confirm(parent, benutzer):
        from . import widgets
        if widgets.TEST_MODE:
            return True
        return PinDialog(parent, benutzer).exec() == QDialog.Accepted


class NeuDialog(QDialog):
    def __init__(self, parent):
        super().__init__(parent)
        self.setWindowTitle("Neue Absprache")
        self.vid = ""
        lay = QVBoxLayout(self)
        lay.addWidget(label("Neue Absprache", "h1"))
        self.art = combo([r["Art"] for r in db.all_rows("tblEventTypen")])
        self.kunde = combo(["(Neuer Kunde)"])
        for k in reversed(db.all_rows("tblKunden")):
            if k["Anonymisiert"] != 1:
                self.kunde.addItem("%d: %s" % (int(k["ID"]), agreement.kunden_name(k)), int(k["ID"]))
        self.typ = combo(list(TYP_TEXT.values()))
        for t, w in (("Veranstaltungsart", self.art), ("Auftraggeber", self.kunde), ("Art des Auftraggebers (bei neuem Kunden)", self.typ)):
            lay.addWidget(label(t, "hint"))
            lay.addWidget(w)
        row = QHBoxLayout()
        row.addWidget(button("Abbrechen", self.reject))
        row.addWidget(button("Anlegen und öffnen", self.ok, "primary", 240))
        lay.addLayout(row)
        self.setMinimumWidth(560)

    @guard
    def ok(self):
        kid = self.kunde.currentData()
        if not kid:
            typ = [c for c, t in TYP_TEXT.items() if t == self.typ.currentText()][0]
            kid = agreement.new_kunde({"Typ": typ, "Kaufmann": 1 if typ == "OEFF" else 0})
        self.vid = agreement.new_vorgang(kid, self.art.currentText())
        self.accept()


class Dashboard(QWidget):
    def __init__(self, main):
        super().__init__()
        self.setObjectName("page")
        self.main = main
        self.kpi = ""
        lay = QVBoxLayout(self)
        row = QHBoxLayout()
        row.addWidget(label("Übersicht", "h1"), 1)
        row.addWidget(button("Aktualisieren", self.refresh))
        lay.addLayout(row)
        grid = QGridLayout()
        self.nums = {}
        for i, (code, titel) in enumerate(KPIS):
            f = QFrame()
            f.setObjectName("tile")
            f.setCursor(Qt.PointingHandCursor)
            v = QVBoxLayout(f)
            n = label("–", "num")
            v.addWidget(n)
            v.addWidget(label(titel, "cap", True))
            f.mousePressEvent = lambda ev, c=code: self.show_kpi(c)
            f.setMinimumHeight(104)
            self.nums[code] = n
            grid.addWidget(f, i // 5, i % 5)
        lay.addLayout(grid)
        self.titel = label("Bitte eine Kennzahl antippen, um die zugehörigen Vorgänge anzuzeigen.", "h2")
        lay.addWidget(self.titel)
        self.liste = table(["Vorgang / Hinweis"], [])
        self.liste.itemDoubleClicked.connect(lambda *_: self.open())
        lay.addWidget(self.liste, 1)
        row = QHBoxLayout()
        row.addWidget(button("Vorgang öffnen", self.open, "primary", 240))
        row.addStretch(1)
        lay.addLayout(row)

    @guard
    def refresh(self):
        for code, _ in KPIS:
            if code == "UMSATZ":
                self.nums[code].setText(fmt_euro(agreement.erwarteter_umsatz()))
            else:
                n = len(agreement.kpi_list(code))
                self.nums[code].setText(str(n))
                rot = code in ("RECHT_WARNUNG", "UNRENTABEL", "RISIKO") and n > 0
                self.nums[code].setStyleSheet("color: %s;" % (style.WARN if rot else style.NAVY))
        if self.kpi:
            self.show_kpi(self.kpi)

    @guard
    def show_kpi(self, code):
        self.kpi = code
        e = agreement.kpi_list(code)
        fill_table(self.liste, [[t] for _, t in e], [v for v, _ in e])
        self.titel.setText("%s (%d)" % (dict(KPIS)[code], len(e)))

    @guard
    def open(self):
        vid = selected_key(self.liste)
        if not vid:
            raise AppError("Bitte zuerst einen Vorgang in der Liste auswählen.")
        self.main.open_vorgang(vid)


class Liste(QWidget):
    def __init__(self, main):
        super().__init__()
        self.setObjectName("page")
        self.main = main
        lay = QVBoxLayout(self)
        lay.addWidget(label("Vorgänge", "h1"))
        self.suche = QLineEdit()
        self.suche.setPlaceholderText("Suche (Nummer, Kunde, Art, Status) …")
        self.suche.textChanged.connect(lambda *_: self.refresh())
        lay.addWidget(self.suche)
        self.liste = table(["Nummer", "Datum", "Art", "Kunde", "Status", "Personen"], [140, 120, 220, 330, 160])
        self.liste.itemDoubleClicked.connect(lambda *_: self.open())
        lay.addWidget(self.liste, 1)
        row = QHBoxLayout()
        row.addWidget(button("Öffnen", self.open, "primary", 220))
        row.addWidget(button("Neue Absprache", main.neu))
        row.addStretch(1)
        lay.addLayout(row)

    def refresh(self):
        s = self.suche.text().strip().lower()
        rows, keys = [], []
        for v in reversed(db.all_rows("tblVorgaenge")):
            kunde = agreement.kunden_name(agreement.get_kunde(int(v["KundeID"])))
            if s and s not in ("%s %s %s %s" % (v["ID"], kunde, v["Veranstaltungsart"], v["Status"])).lower():
                continue
            rows.append([v["ID"], fmt_date(v["Datum"]), v["Veranstaltungsart"], kunde, v["Status"], int(v["Personen"]) or ""])
            keys.append(v["ID"])
        fill_table(self.liste, rows, keys)

    @guard
    def open(self):
        vid = selected_key(self.liste)
        if not vid:
            raise AppError("Bitte einen Vorgang auswählen.")
        self.main.open_vorgang(vid)


class MainWindow(QMainWindow):
    def __init__(self):
        super().__init__()
        self.setWindowTitle(APP_TITLE)
        root = QWidget()
        self.setCentralWidget(root)
        h = QHBoxLayout(root)
        h.setContentsMargins(0, 0, 0, 0)
        h.setSpacing(0)
        self.nav = QWidget()
        self.nav.setObjectName("navbar")
        self.nav.setFixedWidth(250)
        n = QVBoxLayout(self.nav)
        t = QLabel("Vertrags-\nmanagement")
        t.setStyleSheet("font-size: 17pt; font-weight: bold;")
        n.addWidget(t)
        self.userinfo = QLabel("")
        n.addWidget(self.userinfo)
        b = button("＋  Neue Absprache", self.neu, "primary")
        n.addWidget(b)
        for text, fn in (("Dashboard", self.show_dashboard), ("Vorgänge", self.show_liste),
                         ("Leistungskatalog", lambda: self.open_editor("tblKatalog", "Leistungskatalog", "KATALOG_PFLEGEN")),
                         ("Klauselbibliothek", lambda: self.open_editor("tblKlauseln", "Klauselbibliothek", "KLAUSELN_PFLEGEN")),
                         ("Rechtsdatenbank", lambda: self.open_editor("tblRecht", "Rechtsdatenbank", "RECHT_PFLEGEN")),
                         ("Einstellungen", self.show_settings)):
            n.addWidget(button(text, fn, "nav"))
        self.btn_versand = button("Versandwarteschlange", self.versand, "nav")
        n.addWidget(self.btn_versand)
        n.addWidget(button("Datensicherung", self.backup, "nav"))
        n.addStretch(1)
        n.addWidget(button("Beenden", self.close, "danger"))
        h.addWidget(self.nav)
        self.stack = QStackedWidget()
        h.addWidget(self.stack, 1)
        self.dashboard = Dashboard(self)
        self.liste = Liste(self)
        self.settings = SettingsPage(self.open_editor)
        for w in (self.dashboard, self.liste, self.settings):
            self.stack.addWidget(w)
        self._temp = None
        self.show_dashboard()

    def _replace_temp(self, w):
        if self._temp is not None:
            self.stack.removeWidget(self._temp)
            self._temp.deleteLater()
        self._temp = w
        if w is not None:
            self.stack.addWidget(w)
            self.stack.setCurrentWidget(w)

    def refresh_nav(self):
        self.userinfo.setText("%s (%s)" % (security.user_name, security.user_role))
        self.btn_versand.setText("Versandwarteschlange (%d)" % mail.queue_count())

    @guard
    def show_dashboard(self):
        self._replace_temp(None)
        self.nav.setVisible(True)
        self.stack.setCurrentWidget(self.dashboard)
        self.dashboard.refresh()
        self.refresh_nav()

    @guard
    def show_liste(self):
        self._replace_temp(None)
        self.stack.setCurrentWidget(self.liste)
        self.liste.refresh()

    @guard
    def show_settings(self):
        self._replace_temp(None)
        self.stack.setCurrentWidget(self.settings)

    @guard
    def open_editor(self, tbl, titel, recht, filter_feld="", filter_wert=""):
        self._replace_temp(TableEditor(tbl, titel, recht, filter_feld, filter_wert))

    @guard
    def neu(self):
        d = NeuDialog(self)
        if d.exec() == QDialog.Accepted and d.vid:
            self.open_vorgang(d.vid)

    @guard
    def open_vorgang(self, vid):
        p = VorgangPage(vid)
        p.closed.connect(self.close_vorgang)
        self._replace_temp(p)
        self.nav.setVisible(False)          # volle Breite fuer das Kundengespraech

    def close_vorgang(self):
        if security.kundenmodus:
            if not PinDialog.confirm(self, security.user_name):
                return
            security.kundenmodus = False
        self.show_dashboard()

    @guard
    def versand(self):
        n = mail.queue_count()
        if n == 0:
            info(self, "Die Versandwarteschlange ist leer.")
        elif ask(self, "%d E-Mail(s) warten auf den Versand. Jetzt senden? (Internetverbindung erforderlich)" % n):
            info(self, mail.send_queued())
        self.refresh_nav()

    @guard
    def backup(self):
        info(self, "Datensicherung erstellt:\n" + backup.backup_now(True))

    def erinnerungen(self):
        z = []
        for code, text in (("ANGEBOT_LAEUFT_AB", "Angebot(e) laufen in den nächsten 7 Tagen ab oder sind abgelaufen"),
                           ("UNTERSCHRIFT_OFFEN", "Vertrag/Verträge warten auf die Unterschrift"), ("ANZAHLUNG_OFFEN", "Anzahlung(en) sind offen"),
                           ("RISIKO", "Vertrags-/Stornorisiko(en)")):
            n = len(agreement.kpi_list(code))
            if n:
                z.append("- %d %s" % (n, text))
        if mail.queue_count():
            z.append("- %d E-Mail(s) in der Versandwarteschlange" % mail.queue_count())
        if z:
            info(self, "Erinnerungen:\n\n" + "\n".join(z) + "\n\nDetails im Dashboard.")
