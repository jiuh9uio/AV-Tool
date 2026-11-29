"""Gemeinsame Bausteine der Oberflaeche: Meldungen, Fehlerbehandlung, Unterschriftsfeld, Dialoge."""
import functools
import os
import subprocess
import sys
import traceback

from PySide6.QtCore import QPointF, Qt, QDate
from PySide6.QtGui import QColor, QPainter, QPainterPath, QPen
from PySide6.QtWidgets import (QAbstractItemView, QCheckBox, QComboBox, QDateEdit, QDialog, QHBoxLayout, QHeaderView, QLabel, QLineEdit,
                               QMessageBox, QPlainTextEdit, QPushButton, QScroller, QTableWidget, QTableWidgetItem, QTextBrowser,
                               QVBoxLayout, QWidget)

from .. import APP_TITLE, agreement, audit, contract, db, mail, security, signature
from ..util import AppError, to_date

TEST_MODE = False          # in automatisierten Tests: keine blockierenden Meldungsfenster
last_message = ""


def info(parent, text):
    global last_message
    last_message = text
    if not TEST_MODE:
        QMessageBox.information(parent, APP_TITLE, text)


def warn(parent, text):
    global last_message
    last_message = text
    if not TEST_MODE:
        QMessageBox.warning(parent, APP_TITLE, text)


def ask(parent, text):
    if TEST_MODE:
        return True
    return QMessageBox.question(parent, APP_TITLE, text, QMessageBox.Yes | QMessageBox.No) == QMessageBox.Yes


def guard(fn):
    """Faengt Fehler in Bedienaktionen ab: fachliche Fehler als Hinweis, unerwartete mit Protokollierung."""
    @functools.wraps(fn)
    def wrapper(self, *args, **kwargs):
        try:
            return fn(self, *args[:fn.__code__.co_argcount - 1], **kwargs)
        except AppError as e:
            warn(self if isinstance(self, QWidget) else None, str(e))
        except Exception as e:  # noqa: BLE001
            traceback.print_exc()
            try:
                audit.log_event("FEHLER", "UI", fn.__name__, repr(e))
            except Exception:  # noqa: BLE001
                pass
            if TEST_MODE:
                raise
            QMessageBox.critical(self if isinstance(self, QWidget) else None, APP_TITLE, "Unerwarteter Fehler: %s" % e)
    return wrapper


def button(text, slot=None, kind=None, min_width=None):
    b = QPushButton(text)
    if kind:
        b.setObjectName(kind)
    if slot:
        b.clicked.connect(slot)
    if min_width:
        b.setMinimumWidth(min_width)
    return b


def label(text, kind=None, wrap=False):
    l = QLabel(text)
    if kind:
        l.setObjectName(kind)
    l.setWordWrap(wrap)
    return l


def touch_scroll(w):
    """Wischgesten zum Scrollen (Finger) aktivieren."""
    try:
        QScroller.grabGesture(w.viewport(), QScroller.TouchGesture)
    except Exception:  # noqa: BLE001
        pass
    return w


class DropTable(QTableWidget):
    """Tabelle als Ablageziel fuer Drag-and-drop; ruft on_drop(quelle) auf."""
    on_drop = None

    def dragEnterEvent(self, ev):
        ev.acceptProposedAction()

    def dragMoveEvent(self, ev):
        ev.acceptProposedAction()

    def dropEvent(self, ev):
        ev.acceptProposedAction()
        if self.on_drop:
            self.on_drop(ev.source())


def table(spalten, breiten=None, cls=QTableWidget):
    t = cls(0, len(spalten))
    t.setHorizontalHeaderLabels(spalten)
    t.verticalHeader().setVisible(False)
    t.verticalHeader().setDefaultSectionSize(42)
    t.setSelectionBehavior(QAbstractItemView.SelectRows)
    t.setSelectionMode(QAbstractItemView.SingleSelection)
    t.setEditTriggers(QAbstractItemView.NoEditTriggers)
    t.setAlternatingRowColors(True)
    t.setWordWrap(False)
    h = t.horizontalHeader()
    h.setStretchLastSection(True)
    for i, b in enumerate(breiten or []):
        if b:
            t.setColumnWidth(i, b)
    touch_scroll(t)
    return t


def fill_table(t, rows, keys=None):
    """rows: Liste von Listen; keys: je Zeile ein Schluessel (in UserRole der ersten Zelle)."""
    t.setRowCount(0)
    t.setRowCount(len(rows))
    for r, row in enumerate(rows):
        for c, v in enumerate(row):
            it = QTableWidgetItem("" if v is None else str(v))
            if c == 0 and keys is not None:
                it.setData(Qt.UserRole, keys[r])
            t.setItem(r, c, it)


def selected_key(t):
    r = t.currentRow()
    if r < 0 or t.item(r, 0) is None:
        return None
    return t.item(r, 0).data(Qt.UserRole)


def show_keyboard():
    """Blendet die Windows-Bildschirmtastatur ein (nur Windows)."""
    if sys.platform != "win32":
        return
    for p in (os.path.join(os.environ.get("CommonProgramFiles", r"C:\Program Files\Common Files"), "microsoft shared", "ink", "TabTip.exe"), "osk.exe"):
        try:
            os.startfile(p)  # noqa: S606
            return
        except OSError:
            continue


class DateField(QDateEdit):
    """Datumsauswahl mit Kalender; leerer Wert moeglich (Anzeige '-')."""
    LEER = QDate(2000, 1, 1)

    def __init__(self):
        super().__init__()
        self.setCalendarPopup(True)
        self.setDisplayFormat("dd.MM.yyyy")
        self.setMinimumDate(self.LEER)
        self.setSpecialValueText("–")
        self.setDate(self.LEER)

    def value(self):
        d = self.date()
        return None if d == self.LEER else d.toPython()

    def set_value(self, v):
        d = to_date(v)
        self.setDate(QDate(d.year, d.month, d.day) if d else self.LEER)


class SignaturePad(QWidget):
    """Unterschriftsfeld fuer Finger, Stift und Maus. Speichert Strichfolgen als Koordinaten."""

    def __init__(self):
        super().__init__()
        self.setMinimumSize(700, 230)
        self.setAttribute(Qt.WA_StaticContents)
        self.setCursor(Qt.CrossCursor)
        self.strokes = []
        self._cur = None

    def clear(self):
        self.strokes = []
        self._cur = None
        self.update()

    def is_empty(self):
        return not self.strokes

    def _pt(self, ev):
        p = ev.position()
        x = min(max(p.x(), 0), self.width())
        y = min(max(p.y(), 0), self.height())
        return (round(x, 1), round(y, 1))

    def mousePressEvent(self, ev):
        self._cur = [self._pt(ev)]
        self.strokes.append(self._cur)
        self.update()

    def mouseMoveEvent(self, ev):
        if self._cur is not None:
            p = self._pt(ev)
            if abs(p[0] - self._cur[-1][0]) + abs(p[1] - self._cur[-1][1]) >= 0.8:
                self._cur.append(p)
                self.update()

    def mouseReleaseEvent(self, ev):
        self._cur = None

    def paintEvent(self, ev):
        p = QPainter(self)
        p.fillRect(self.rect(), QColor("white"))
        p.setPen(QPen(QColor("#9aa3af"), 1, Qt.DashLine))
        y = self.height() * 0.78
        p.drawLine(QPointF(30, y), QPointF(self.width() - 30, y))
        p.setRenderHint(QPainter.Antialiasing, True)
        pen = QPen(QColor(20, 20, 90), 2.6)
        pen.setCapStyle(Qt.RoundCap)
        pen.setJoinStyle(Qt.RoundJoin)
        p.setPen(pen)
        for s in self.strokes:
            path = QPainterPath(QPointF(*s[0]))
            if len(s) == 1:
                path.lineTo(s[0][0] + 0.8, s[0][1] + 0.8)
            for x, yy in s[1:]:
                path.lineTo(x, yy)
            p.drawPath(path)
        p.setPen(QPen(QColor("#b9bfc9"), 1))
        p.drawRect(self.rect().adjusted(0, 0, -1, -1))


class SignatureDialog(QDialog):
    def __init__(self, parent, cid, rolle):
        super().__init__(parent)
        self.cid, self.rolle = cid, rolle
        c = contract.get_contract(cid)
        k = agreement.kunde_of(c["VorgangID"])
        self.setWindowTitle("Unterschrift")
        lay = QVBoxLayout(self)
        lay.addWidget(label("Unterschrift " + ("Auftraggeber" if rolle == "KUNDE" else "Unternehmensvertreter"), "h1"))
        lay.addWidget(label("%s Version %d zu Vorgang %s. Mit der Unterschrift wird der Vertrag in der angezeigten Fassung angenommen. "
                            "Bitte mit Finger oder Stift im weißen Feld unterschreiben." % (c["Art"], int(c["Version"]), c["VorgangID"]), "hint", True))
        row = QHBoxLayout()
        row.addWidget(label("Name des Unterzeichnenden:"))
        self.name = QLineEdit()
        if rolle == "KUNDE":
            n = ("%s %s" % (k.get("Vorname", ""), k.get("Nachname", ""))).strip()
            if k.get("Firma") and n:
                n += " (für %s)" % k["Firma"]
            self.name.setText(n)
        else:
            self.name.setText(security.user_name)
        row.addWidget(self.name, 1)
        row.addWidget(button("Tastatur", show_keyboard))
        lay.addLayout(row)
        self.pad = SignaturePad()
        lay.addWidget(self.pad, 1)
        row = QHBoxLayout()
        row.addWidget(button("Löschen und wiederholen", self.pad.clear))
        row.addStretch(1)
        row.addWidget(button("Abbrechen", self.reject))
        row.addWidget(button("Unterschrift übernehmen", self.accept_sig, "primary", 260))
        lay.addLayout(row)
        self.resize(860, 520)

    @guard
    def accept_sig(self):
        signature.save_signature(self.cid, self.rolle, self.name.text().strip(), self.pad.strokes, self.pad.width(), self.pad.height())
        self.accept()


class MailDialog(QDialog):
    def __init__(self, parent, vid, cid, vorlage, anhang):
        super().__init__(parent)
        self.vid, self.cid, self.anhang = vid, cid, anhang
        self.setWindowTitle("E-Mail-Vorschau")
        k = agreement.kunde_of(vid)
        lay = QVBoxLayout(self)
        lay.addWidget(label("E-Mail an den Kunden", "h1"))
        self.an = QLineEdit(k.get("Email", ""))
        self.cc = QLineEdit(db.cfg("MAIL_KOPIE_AN"))
        self.betreff = QLineEdit(mail.render_template(vorlage, vid, cid, True))
        self.text = QPlainTextEdit(mail.render_template(vorlage, vid, cid, False))
        for titel, w in (("An", self.an), ("Blindkopie an das Unternehmen", self.cc), ("Betreff", self.betreff)):
            lay.addWidget(label(titel, "hint"))
            lay.addWidget(w)
        lay.addWidget(self.text, 1)
        lay.addWidget(label("Anhang: %s     Versandweg: %s" % (os.path.basename(anhang) if anhang else "(keiner)", db.cfg("MAIL_WEG")), "hint"))
        row = QHBoxLayout()
        row.addWidget(button("Tastatur", show_keyboard))
        row.addStretch(1)
        row.addWidget(button("Abbrechen", self.reject))
        row.addWidget(button("In Warteschlange legen", lambda: self.send(False)))
        row.addWidget(button("Jetzt senden", lambda: self.send(True), "primary", 200))
        lay.addLayout(row)
        self.resize(820, 620)

    @guard
    def send(self, sofort):
        id_ = mail.enqueue(self.vid, self.cid, self.an.text().strip(), self.cc.text().strip(), self.betreff.text(), self.text.toPlainText(), self.anhang)
        if sofort:
            if mail.send_one(id_):
                info(self, "E-Mail wurde übergeben (%s). Versandzeitpunkt und Status sind in der Vorgangsakte dokumentiert." % db.cfg("MAIL_WEG"))
            else:
                info(self, "Der Versand ist fehlgeschlagen. Die E-Mail bleibt in der lokalen Warteschlange und kann später erneut gesendet werden.\n\n"
                     + db.get("tblVersand", id_)["Fehler"])
        else:
            info(self, "E-Mail in die Warteschlange gelegt.")
        self.accept()


class NoteDialog(QDialog):
    def __init__(self, parent, vid, typ):
        super().__init__(parent)
        self.vid, self.typ = vid, typ
        self.setWindowTitle(typ + " erfassen")
        lay = QVBoxLayout(self)
        lay.addWidget(label(typ + " dokumentieren", "h1"))
        lay.addWidget(label("Betreff", "hint"))
        self.betreff = QLineEdit()
        lay.addWidget(self.betreff)
        lay.addWidget(label("Verhandlungsverlauf (Wunsch des Kunden, besprochene Alternativen, Ergebnis)" if typ == "Aushandlung" else "Inhalt", "hint"))
        self.inhalt = QPlainTextEdit()
        lay.addWidget(self.inhalt, 1)
        self.rel = QCheckBox("Vertragsrelevante Absprache")
        self.rel.setChecked(typ in ("Telefonat", "Aushandlung", "Gesprächsnotiz"))
        lay.addWidget(self.rel)
        row = QHBoxLayout()
        row.addWidget(button("Tastatur", show_keyboard))
        row.addStretch(1)
        row.addWidget(button("Abbrechen", self.reject))
        row.addWidget(button("Speichern", self.save, "primary", 200))
        lay.addLayout(row)
        self.resize(680, 500)

    @guard
    def save(self):
        if not self.betreff.text().strip():
            raise AppError("Bitte einen Betreff angeben.")
        agreement.add_journal(self.vid, self.typ, self.betreff.text().strip(), self.inhalt.toPlainText(), 1 if self.rel.isChecked() else 0)
        self.accept()


class TextDialog(QDialog):
    def __init__(self, parent, titel, text):
        super().__init__(parent)
        self.setWindowTitle(titel)
        lay = QVBoxLayout(self)
        lay.addWidget(label(titel, "h2"))
        t = QTextBrowser()
        t.setPlainText(text)
        touch_scroll(t)
        lay.addWidget(t, 1)
        lay.addWidget(button("Schließen", self.accept, "primary"))
        self.resize(900, 640)


class InputDialog(QDialog):
    """Mehrzeilige Texteingabe mit grossen Schaltflaechen."""

    def __init__(self, parent, titel, frage, einzeilig=False, passwort=False):
        super().__init__(parent)
        self.setWindowTitle(titel)
        lay = QVBoxLayout(self)
        lay.addWidget(label(frage, None, True))
        self.edit = QLineEdit() if einzeilig else QPlainTextEdit()
        if passwort:
            self.edit.setEchoMode(QLineEdit.Password)
        lay.addWidget(self.edit, 1)
        row = QHBoxLayout()
        row.addWidget(button("Tastatur", show_keyboard))
        row.addStretch(1)
        row.addWidget(button("Abbrechen", self.reject))
        row.addWidget(button("OK", self.accept, "primary", 160))
        lay.addLayout(row)
        self.resize(640, 220 if einzeilig else 360)

    def value(self):
        return (self.edit.text() if isinstance(self.edit, QLineEdit) else self.edit.toPlainText()).strip()

    @staticmethod
    def get(parent, titel, frage, einzeilig=False, passwort=False):
        if TEST_MODE:
            return "Automatisierter Testlauf - dokumentierte Begründung"
        d = InputDialog(parent, titel, frage, einzeilig, passwort)
        return d.value() if d.exec() == QDialog.Accepted else ""


def combo(items, editable=False):
    c = QComboBox()
    c.addItems(items)
    c.setEditable(editable)
    return c


def set_combo(c, text):
    i = c.findText(text)
    if i >= 0:
        c.setCurrentIndex(i)
    elif c.isEditable():
        c.setEditText(text)
    elif text:
        c.addItem(text)
        c.setCurrentIndex(c.count() - 1)
    else:
        c.setCurrentIndex(-1)
