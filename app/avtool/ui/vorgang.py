"""Vorgangsbildschirm: Abspracheassistent (dynamische Maske), Beratungskatalog mit Live-Preis und Drag-and-drop,
interne Kalkulation, Live-Vertragsvorschau mit Pruefung, Vorgangsakte, Vertragsabschluss.

Kundenmodus: interne Kalkulation, Margen, Risikobewertungen und Richtlinien sind ausgeblendet.
"""
import os

from PySide6.QtCore import QRect, QSize, Qt, Signal
from PySide6.QtGui import QColor, QFont, QIcon, QPainter, QPen, QPixmap
from PySide6.QtWidgets import (QAbstractItemView, QCheckBox, QDialog, QFormLayout, QFrame, QGridLayout, QHBoxLayout, QLabel, QLineEdit,
                               QListView, QListWidget, QListWidgetItem, QPlainTextEdit, QSpinBox, QSplitter, QStyle, QStyledItemDelegate, QTableWidgetItem, QTabWidget,
                               QTextBrowser, QVBoxLayout, QWidget)

from .. import adversarial, agreement, backup, catalog, contract, db, document, legalcheck, paths, policy, pricing, security
from ..util import AppError, fmt_date, fmt_euro, fmt_num, fmt_pct, nz, to_num
from . import style
from .widgets import (DateField, DropTable, InputDialog, MailDialog, NoteDialog, SignatureDialog, TextDialog, ask, button, combo, fill_table, guard,
                      info, label, selected_key, set_combo, show_keyboard, table, touch_scroll)

class TileDelegate(QStyledItemDelegate):
    """Zeichnet Katalogleistungen als Karten: Bezeichnung, Preis, Beschreibung, optionales Bild."""

    def paint(self, p, opt, index):
        p.save()
        p.setRenderHint(QPainter.Antialiasing, True)
        r = opt.rect.adjusted(5, 5, -5, -5)
        sel = bool(opt.state & QStyle.State_Selected)
        p.setPen(QPen(QColor(style.ACCENT if sel else "#cdd0d6"), 2.5 if sel else 1))
        p.setBrush(QColor("#eaf4f2" if sel else "white"))
        p.drawRoundedRect(r, 8, 8)
        titel, preis, beschr = (index.data(Qt.DisplayRole).split("\n") + ["", ""])[:3]
        x, w = r.left() + 12, r.width() - 24
        icon = index.data(Qt.DecorationRole)
        if icon is not None and not icon.isNull():
            icon.paint(p, r.right() - 66, r.top() + 8, 58, 58)
            w -= 66
        f = QFont(opt.font)
        f.setBold(True)
        p.setFont(f)
        p.setPen(QColor(style.NAVY))
        p.drawText(QRect(x, r.top() + 8, w, 44), Qt.TextWordWrap | Qt.AlignLeft | Qt.AlignTop, titel)
        p.setPen(QColor(style.ACCENT))
        p.drawText(QRect(x, r.top() + 54, r.width() - 24, 22), Qt.AlignLeft | Qt.AlignVCenter, preis)
        f.setBold(False)
        f.setPointSizeF(max(8.0, f.pointSizeF() - 1.5))
        p.setFont(f)
        p.setPen(QColor("#555555"))
        p.drawText(QRect(x, r.top() + 80, r.width() - 24, r.height() - 86), Qt.TextWordWrap | Qt.AlignLeft | Qt.AlignTop, beschr)
        p.restore()

    def sizeHint(self, opt, index):
        return QSize(264, 164)


TYP_TEXT = {"B2C": "Privatkunde (Verbraucher)", "B2B": "Geschäftskunde", "OEFF": "Öffentliche Einrichtung"}
ORT_TEXT = {"GESCHAEFTSRAUM": "In den Geschäftsräumen", "AUSSERHALB": "Außerhalb (z. B. beim Kunden)", "FERNABSATZ": "Fernabsatz (Telefon/E-Mail)"}
ZEITEN = ["%02d:%02d" % (h % 24, m) for h in range(6, 30) for m in (0, 30)]


class VorgangPage(QWidget):
    closed = Signal()

    def __init__(self, vid):
        super().__init__()
        self.setObjectName("page")
        self.vid = vid
        self.w = {}            # Feld-Widgets: ("k"|"v", Feldname) -> Widget
        self.rows = {}         # Gruppe -> Liste (FormLayout, Widget)
        self._loading = False
        self.cid = 0           # im Reiter Vertrag gewaehlte Version (0 = Live-Vorschau)
        lay = QVBoxLayout(self)
        lay.setContentsMargins(0, 0, 0, 0)
        head = QWidget()
        head.setObjectName("header")
        hl = QHBoxLayout(head)
        self.hdr = QLabel("")
        hl.addWidget(self.hdr, 1)
        self.btn_kmode = button("Kundenmodus: AUS", self.toggle_kundenmodus, "kmode")
        hl.addWidget(self.btn_kmode)
        hl.addWidget(button("Speichern und schließen", self.close_page))
        lay.addWidget(head)
        self.tabs = QTabWidget()
        lay.addWidget(self.tabs, 1)
        self.tab_abs = self._build_abs()
        self.tab_lei = self._build_lei()
        self.tab_kal = self._build_kal()
        self.tab_ver = self._build_ver()
        self.tab_akt = self._build_akt()
        self.tab_abl = self._build_abl()
        for t, n in ((self.tab_abs, "Absprache"), (self.tab_lei, "Leistungen"), (self.tab_kal, "Kalkulation"), (self.tab_ver, "Vertrag"),
                     (self.tab_akt, "Vorgangsakte"), (self.tab_abl, "Abschluss")):
            self.tabs.addTab(t, n)
        self._tab = 0
        self.load_absprache()
        self.apply_mode()
        self.refresh_header()
        self.tabs.currentChanged.connect(self.on_tab)

    # ------------------------------------------------------------ Allgemein
    def refresh_header(self):
        v = agreement.get_vorgang(self.vid)
        k = agreement.kunde_of(self.vid)
        t = catalog.totals(self.vid)
        s = "%s   |   %s  %s   |   %s   |   %s" % (self.vid, v["Veranstaltungsart"], fmt_date(v["Datum"]), agreement.kunden_name(k), v["Status"])
        if t["Brutto"] > 0:
            s += "   |   " + (fmt_euro(t["Brutto"]) if k.get("Typ") == "B2C" else fmt_euro(t["Netto"]) + " netto")
        self.hdr.setText(s)

    def apply_mode(self):
        intern = security.can("INTERN_SEHEN")
        self.btn_kmode.setText("Kundenmodus: " + ("EIN" if security.kundenmodus else "AUS"))
        self.btn_kmode.setProperty("aktiv", "true" if security.kundenmodus else "false")
        self.btn_kmode.style().unpolish(self.btn_kmode)
        self.btn_kmode.style().polish(self.btn_kmode)
        self.tabs.setTabVisible(2, intern)
        self.tabs.setTabVisible(4, intern)
        self.lbl_intern.setVisible(intern)
        self.ver_intern.setVisible(intern)
        self.lbl_impact.setVisible(intern)
        for b in (self.btn_check, self.btn_adv, self.btn_approve):
            b.setVisible(intern)
        for feld in ("RabattProzent", "Budget"):
            wdg = self.w[("v", feld)]
            self._form_of[wdg].setRowVisible(wdg, intern)

    @guard
    def toggle_kundenmodus(self):
        if security.kundenmodus:
            from .main_window import PinDialog
            if PinDialog.confirm(self, security.user_name):
                security.kundenmodus = False
        else:
            if self.tabs.currentIndex() == 0:
                self.save_absprache()
            security.kundenmodus = True
            if self.tabs.currentIndex() in (2, 4):
                self.tabs.setCurrentIndex(1)
        self.apply_mode()
        self.on_tab(self.tabs.currentIndex(), False)

    @guard
    def on_tab(self, idx, speichern=True):
        if speichern and self._tab == 0 and idx != 0:
            try:
                self.save_absprache()
            except AppError:
                self.tabs.blockSignals(True)
                self.tabs.setCurrentIndex(0)
                self.tabs.blockSignals(False)
                raise
        self._tab = idx
        [self.load_absprache, self.refresh_lei, self.refresh_kal, lambda: self.refresh_ver(True), self.refresh_akt, self.refresh_abl][idx]()
        self.refresh_header()

    @guard
    def close_page(self):
        if self.tabs.currentIndex() == 0:
            self.save_absprache()
        self.closed.emit()

    # ------------------------------------------------------------ Absprache
    def _feld(self, form, titel, key, widget, gruppe=""):
        self.w[key] = widget
        self._form_of[widget] = form
        if isinstance(widget, QCheckBox):
            widget.setText(titel)
            form.addRow("", widget)
        else:
            form.addRow(titel, widget)
        if gruppe:
            self.rows.setdefault(gruppe, []).append((form, widget))
        return widget

    def _zeit(self):
        return combo([""] + ZEITEN, True)

    def _zahl(self, maxi=100000):
        s = QSpinBox()
        s.setRange(0, maxi)
        s.setSingleStep(1)
        return s

    def _seite(self):
        wdg = QWidget()
        h = QHBoxLayout(wdg)
        f1, f2 = QFormLayout(), QFormLayout()
        for f in (f1, f2):
            f.setVerticalSpacing(8)
            f.setHorizontalSpacing(14)
            f.setLabelAlignment(Qt.AlignRight | Qt.AlignVCenter)
        h.addLayout(f1, 1)
        h.addSpacing(24)
        h.addLayout(f2, 1)
        return wdg, f1, f2

    def _build_abs(self):
        self._form_of = {}
        tab = QWidget()
        lay = QVBoxLayout(tab)
        inner = QTabWidget()
        arten = [r["Art"] for r in db.all_rows("tblEventTypen")]
        raeume = [r["Name"] for r in db.all_rows("tblRaeume") if r["Aktiv"] == 1]

        s1, a, b = self._seite()
        c = self._feld(a, "Art des Auftraggebers", ("k", "Typ"), combo(list(TYP_TEXT.values())))
        c.currentIndexChanged.connect(self.apply_maske)
        self._feld(a, "Firma / Einrichtung", ("k", "Firma"), QLineEdit(), "B2B")
        self._feld(a, "Vertreten durch", ("k", "Vertreter"), QLineEdit(), "B2B")
        self._feld(a, "Kaufmann / juristische Person des öffentlichen Rechts", ("k", "Kaufmann"), QCheckBox(), "B2B")
        self._feld(a, "Anrede", ("k", "Anrede"), combo(["", "Frau", "Herr"]))
        self._feld(a, "Vorname", ("k", "Vorname"), QLineEdit())
        self._feld(a, "Nachname", ("k", "Nachname"), QLineEdit())
        self._feld(a, "Straße, Hausnr.", ("k", "Strasse"), QLineEdit())
        self._feld(a, "PLZ", ("k", "PLZ"), QLineEdit())
        self._feld(a, "Ort", ("k", "Ort"), QLineEdit())
        self._feld(b, "E-Mail", ("k", "Email"), QLineEdit())
        self._feld(b, "Telefon", ("k", "Telefon"), QLineEdit())
        self._feld(b, "USt-IdNr.", ("k", "UStID"), QLineEdit(), "B2B")
        self._feld(b, "Ansprechpartner", ("v", "Ansprechpartner"), QLineEdit())
        b.addRow(label("Abweichende Rechnungsanschrift (optional)", "h2"))
        self._feld(b, "Name / Firma", ("v", "RechnungName"), QLineEdit())
        self._feld(b, "Straße, Hausnr.", ("v", "RechnungStrasse"), QLineEdit())
        self._feld(b, "PLZ", ("v", "RechnungPLZ"), QLineEdit())
        self._feld(b, "Ort", ("v", "RechnungOrt"), QLineEdit())
        inner.addTab(s1, "1  Auftraggeber")

        s2, a, b = self._seite()
        c = self._feld(a, "Veranstaltungsart", ("v", "Veranstaltungsart"), combo(arten))
        c.currentIndexChanged.connect(self.apply_maske)
        self._feld(a, "Datum", ("v", "Datum"), DateField())
        self._feld(a, "Beginn", ("v", "Beginn"), self._zeit())
        self._feld(a, "Ende", ("v", "Ende"), self._zeit())
        self._feld(a, "Personenzahl", ("v", "Personen"), self._zahl())
        self._feld(a, "Garantierte Mindestpersonenzahl", ("v", "MindestPersonen"), self._zahl())
        self._feld(a, "Raum / Bereich", ("v", "RaumID"), combo([""] + raeume))
        self._feld(a, "Exklusive Raumnutzung", ("v", "Exklusiv"), QCheckBox())
        self._feld(a, "Serviceform", ("v", "Serviceform"), combo(["Menü", "Buffet", "À-la-carte", "Tagung", "Ohne"]))
        self._feld(b, "Aufbau ab", ("v", "AufbauAb"), self._zeit(), "AUFBAU")
        self._feld(b, "Abbau bis", ("v", "AbbauBis"), self._zeit(), "AUFBAU")
        self._feld(b, "Betrieb außerhalb der Öffnungszeiten", ("v", "Sonderoeffnung"), QCheckBox())
        self._feld(b, "Externe Dienstleister (DJ, Band, Fotograf …)", ("v", "Fremddienstleister"), QCheckBox())
        self._feld(b, "Musik / Tanz", ("v", "Musik"), QCheckBox(), "MUSIK")
        self._feld(b, "Mitgebrachte Speisen/Getränke gewünscht", ("v", "EigeneSpeisen"), QCheckBox())
        self._feld(b, "Technische Ausstattung", ("v", "Technik"), self._mehrzeilig(), "TECHNIK")
        self._feld(b, "Personalbedarf (Sonderwunsch)", ("v", "Personalbedarf"), self._mehrzeilig(), "PERSONAL")
        inner.addTab(s2, "2  Veranstaltung")

        s3, a, b = self._seite()
        self._feld(a, "Dekoration", ("v", "Dekoration"), self._mehrzeilig(), "DEKO")
        self._feld(a, "Sonderwünsche", ("v", "Sonderwuensche"), self._mehrzeilig())
        self._feld(a, "Individuelle Nebenabsprachen", ("v", "Nebenabsprachen"), self._mehrzeilig())
        a.addRow("", label("Nebenabsprachen gelten nur als individuell ausgehandelt, wenn der Verhandlungsverlauf in der Vorgangsakte "
                           "dokumentiert ist (Typ »Aushandlung«).", "hint", True))
        self._feld(b, "Zahlungsziel (Tage)", ("v", "ZahlungszielTage"), self._zahl(365))
        self._feld(b, "Anzahlung (%)", ("v", "AnzahlungProzent"), self._zahl(100))
        self._feld(b, "Anzahlung fällig am", ("v", "AnzahlungFaellig"), DateField())
        self._feld(b, "Angebot gültig bis", ("v", "AngebotGueltigBis"), DateField())
        self._feld(b, "Ort des Vertragsschlusses", ("v", "Abschlussort"), combo(list(ORT_TEXT.values())))
        self._feld(b, "Rabatt (%) – intern", ("v", "RabattProzent"), self._zahl(100))
        self._feld(b, "Budget des Auftraggebers – intern", ("v", "Budget"), QLineEdit())
        inner.addTab(s3, "3  Details und Konditionen")
        lay.addWidget(inner, 1)
        row = QHBoxLayout()
        self.lbl_maske = label("", "hint", True)
        row.addWidget(self.lbl_maske, 1)
        row.addWidget(button("Bildschirmtastatur", show_keyboard))
        row.addWidget(button("Zwischenspeichern", self.save_clicked, "primary", 220))
        lay.addLayout(row)
        self.abs_inner = inner
        return tab

    def _mehrzeilig(self):
        e = QPlainTextEdit()
        e.setFixedHeight(74)
        return e

    def load_absprache(self):
        v = agreement.get_vorgang(self.vid)
        k = agreement.kunde_of(self.vid)
        self._loading = True
        for (q, feld), wdg in self.w.items():
            wert = (v if q == "v" else k).get(feld)
            if feld == "Typ":
                set_combo(wdg, TYP_TEXT.get(wert or "B2C", TYP_TEXT["B2C"]))
            elif feld == "Abschlussort":
                set_combo(wdg, ORT_TEXT.get(wert or "GESCHAEFTSRAUM", ORT_TEXT["GESCHAEFTSRAUM"]))
            elif feld == "RaumID":
                r = db.get("tblRaeume", int(to_num(wert))) if to_num(wert) else None
                set_combo(wdg, r["Name"] if r else "")
            elif isinstance(wdg, QCheckBox):
                wdg.setChecked(to_num(wert) == 1)
            elif isinstance(wdg, DateField):
                wdg.set_value(wert)
            elif isinstance(wdg, QSpinBox):
                wdg.setValue(int(to_num(wert)))
            elif isinstance(wdg, QPlainTextEdit):
                wdg.setPlainText(nz(wert))
            elif isinstance(wdg, QLineEdit):
                wdg.setText(fmt_num(to_num(wert), 2) if feld == "Budget" and to_num(wert) else ("" if feld == "Budget" else nz(wert)))
            else:
                set_combo(wdg, nz(wert))
        self._loading = False
        self.apply_maske()

    def apply_maske(self, *_):
        """Dynamische Eingabemaske: Feldgruppen abhaengig von Veranstaltungsart und Kundentyp ein-/ausblenden."""
        if self._loading:
            return
        art = self.w[("v", "Veranstaltungsart")].currentText()
        gruppen = [g.strip() for g in agreement.event_gruppen(art).split(";") if g.strip()]
        b2b = not self.w[("k", "Typ")].currentText().startswith("Privat")
        for g, eintraege in self.rows.items():
            sichtbar = b2b if g == "B2B" else g in gruppen
            for form, wdg in eintraege:
                form.setRowVisible(wdg, sichtbar)
        et = [r for r in db.all_rows("tblEventTypen") if r["Art"] == art]
        hinweis = et[0]["Hinweis"] if et else ""
        self.lbl_maske.setText("Die Maske passt sich der Veranstaltungsart und dem Kundentyp an." + (("  Hinweis: " + hinweis) if hinweis else ""))

    def save_absprache(self):
        v = agreement.get_vorgang(self.vid)
        k = agreement.kunde_of(self.vid)
        personen_alt = v["Personen"]
        for (q, feld), wdg in self.w.items():
            ziel = v if q == "v" else k
            if feld == "Typ":
                ziel[feld] = [c for c, t in TYP_TEXT.items() if t == wdg.currentText()][0]
            elif feld == "Abschlussort":
                ziel[feld] = [c for c, t in ORT_TEXT.items() if t == wdg.currentText()][0]
            elif feld == "RaumID":
                r = [x for x in db.all_rows("tblRaeume") if x["Name"] == wdg.currentText()]
                ziel[feld] = r[0]["ID"] if r else 0
            elif isinstance(wdg, QCheckBox):
                ziel[feld] = 1 if wdg.isChecked() else 0
            elif isinstance(wdg, DateField):
                ziel[feld] = wdg.value()
            elif isinstance(wdg, QSpinBox):
                ziel[feld] = wdg.value()
            elif isinstance(wdg, QPlainTextEdit):
                ziel[feld] = wdg.toPlainText().strip()
            elif isinstance(wdg, QLineEdit):
                ziel[feld] = to_num(wdg.text()) if feld == "Budget" else wdg.text().strip()
            else:
                ziel[feld] = wdg.currentText().strip()
        if k.get("Typ") == "OEFF":
            k["Kaufmann"] = 1
        agreement.apply_event_defaults(v)
        if k.get("ID"):
            agreement.save_kunde(k)
        geaendert = agreement.save_vorgang(v)
        if v["Personen"] != personen_alt and v["Personen"] > 0:
            catalog.sync_personen(self.vid, v["Personen"])
        if geaendert and contract.latest_contract_id(self.vid) > 0 and security.can("INTERN_SEHEN"):
            impact = contract.change_impact_text(self.vid)
            if impact:
                info(self, "Vertragsrelevante Angaben wurden geändert. Folgende Vertragsbestandteile müssen angepasst werden:\n\n" + impact + "\n"
                     + ("Der unterzeichnete Vertrag bleibt unverändert; bitte einen Nachtrag erzeugen (Reiter Vertrag)."
                        if contract.signed_contract_id(self.vid) > 0 else "Bitte eine neue Vertragsversion erzeugen (Reiter Vertrag)."))

    @guard
    def save_clicked(self):
        self.save_absprache()
        self.refresh_header()
        info(self, "Absprache gespeichert.")

    # ------------------------------------------------------------ Leistungen
    def _build_lei(self):
        tab = QWidget()
        h = QHBoxLayout(tab)
        left = QVBoxLayout()
        self.kat = touch_scroll(QListWidget())
        self.kat.addItems(["Schnellwahl", "Alle Leistungen"] + list(catalog.KATEGORIEN))
        self.kat.setCurrentRow(0)
        self.kat.setFixedWidth(250)
        self.kat.currentRowChanged.connect(lambda *_: self.refresh_tiles())
        left.addWidget(self.kat, 1)
        self.ksuche = QLineEdit()
        self.ksuche.setPlaceholderText("Suche …")
        self.ksuche.setFixedWidth(250)
        self.ksuche.textChanged.connect(lambda *_: self.refresh_tiles())
        left.addWidget(self.ksuche)
        h.addLayout(left)

        mid = QVBoxLayout()
        self.tiles = touch_scroll(QListWidget())
        self.tiles.setViewMode(QListView.IconMode)
        self.tiles.setResizeMode(QListView.Adjust)
        self.tiles.setMovement(QListView.Static)
        self.tiles.setWordWrap(True)
        self.tiles.setSpacing(8)
        self.tiles.setIconSize(QSize(72, 72))
        self.tiles.setGridSize(QSize(270, 170))
        self.tiles.setItemDelegate(TileDelegate(self.tiles))
        self.tiles.setDragEnabled(True)
        self.tiles.setDragDropMode(QAbstractItemView.DragOnly)
        self.tiles.itemDoubleClicked.connect(lambda *_: self.add_selected())
        mid.addWidget(self.tiles, 1)
        row = QHBoxLayout()
        self.lbl_khinweis = label("Leistung antippen und »Hinzufügen« – oder in die Auswahl ziehen.", "hint", True)
        row.addWidget(self.lbl_khinweis, 1)
        row.addWidget(button("＋  Hinzufügen", self.add_selected, "primary", 220))
        mid.addLayout(row)
        h.addLayout(mid, 1)

        right = QVBoxLayout()
        right.addWidget(label("Ihre Auswahl", "h2"))
        self.pos = table(["Leistung", "Menge", "Summe"], [220, 70], DropTable)
        self.pos.setAcceptDrops(True)
        self.pos.viewport().setAcceptDrops(True)
        self.pos.on_drop = self._drop
        self.pos.setMinimumWidth(400)
        right.addWidget(self.pos, 1)
        row = QHBoxLayout()
        row.addWidget(button("−", lambda: self.change_menge(-1)))
        row.addWidget(button("＋", lambda: self.change_menge(1)))
        row.addWidget(button("Entfernen", self.remove_pos))
        right.addLayout(row)
        self.lbl_netto = label("")
        self.lbl_ust = label("")
        self.lbl_brutto = label("", "h1")
        self.lbl_mu = label("", "hint", True)
        self.lbl_intern = label("", None, True)
        for l in (self.lbl_netto, self.lbl_ust, self.lbl_brutto, self.lbl_mu, self.lbl_intern):
            right.addWidget(l)
        h.addLayout(right)
        return tab

    def _b2c(self):
        return nz(agreement.kunde_of(self.vid).get("Typ"), "B2C") == "B2C"

    def refresh_lei(self):
        self.refresh_tiles()
        self.refresh_auswahl()

    def refresh_tiles(self):
        kat = self.kat.currentItem().text() if self.kat.currentItem() else "Schnellwahl"
        such = self.ksuche.text().strip()
        if such:
            rows = catalog.catalog_rows("", such)
        elif kat == "Schnellwahl":
            rows = catalog.catalog_rows("", "", True)
        elif kat == "Alle Leistungen":
            rows = catalog.catalog_rows("")
        else:
            rows = catalog.catalog_rows(kat)
        b2c = self._b2c()
        self.tiles.clear()
        for r in rows:
            preis = (fmt_euro(r["BruttoVK"]) if b2c else fmt_euro(r["NettoVK"]) + " netto") + " je " + r["Einheit"]
            it = QListWidgetItem("%s\n%s\n%s" % (r["Bezeichnung"], preis, r["Beschreibung"]))
            it.setData(Qt.UserRole, int(r["ID"]))
            it.setTextAlignment(Qt.AlignHCenter | Qt.AlignTop)
            it.setToolTip(r["Beschreibung"])
            if r["Bild"] and os.path.exists(r["Bild"]):
                it.setIcon(QIcon(QPixmap(r["Bild"])))
            self.tiles.addItem(it)

    def refresh_auswahl(self):
        v = agreement.get_vorgang(self.vid)
        b2c = self._b2c()
        rows, keys = [], []
        for p in catalog.positions(self.vid):
            summe = p["Menge"] * p["EinzelNetto"] * (1 - v["RabattProzent"] / 100)
            if b2c:
                summe *= 1 + p["UStSatz"] / 100
            rows.append([p["Bezeichnung"], fmt_num(p["Menge"], 0 if p["Menge"] == int(p["Menge"]) else 1), fmt_euro(summe)])
            keys.append(int(p["ID"]))
        sel = self.pos.currentRow()
        fill_table(self.pos, rows, keys)
        if 0 <= sel < len(rows):
            self.pos.selectRow(sel)
        t = catalog.totals(self.vid)
        self.lbl_netto.setText("Summe netto: " + fmt_euro(t["Netto"]))
        self.lbl_ust.setText("Umsatzsteuer: " + fmt_euro(t["USt"]))
        self.lbl_brutto.setText("Gesamt: " + fmt_euro(t["Brutto"]))
        self.lbl_mu.setText(("Vereinbarter Mindestumsatz: %s netto" % fmt_euro(v["Mindestumsatz"])) if v["Mindestumsatz"] > 0 else "")
        if security.can("INTERN_SEHEN") and t["Anzahl"] > 0:
            c = pricing.calculate(self.vid)
            text = "INTERN  %s\nDeckungsbeitrag %s = %s (Ziel %s)" % (c["Bewertung"], fmt_euro(c["DB3"]), fmt_pct(c["DBQuote"]), fmt_pct(c["ZielQuote"]))
            if c["Bewertung"] != "RENTABEL":
                s = pricing.suggestions(self.vid)
                text += "\nVorschlag: Raummiete %s oder Mindestumsatz %s (Reiter Kalkulation)" % (fmt_euro(s[0]["Raummiete"]), fmt_euro(s[1]["Mindestumsatz"]))
            if c.get("Warnung"):
                text += "\n" + c["Warnung"]
            farbe = style.STUFE_FARBE["GRUEN" if c["Bewertung"] == "RENTABEL" else ("ORANGE" if c["Bewertung"] == "GRENZWERTIG" else "ROT")]
            self.lbl_intern.setText(text)
            self.lbl_intern.setStyleSheet("color: %s; font-weight: bold;" % farbe)
        else:
            self.lbl_intern.setText("")
        self.refresh_header()

    @guard
    def add_leistung(self, leistung_id):
        hinweis = catalog.add_position(self.vid, leistung_id)
        self.lbl_khinweis.setText(hinweis or "Hinzugefügt.")
        self.refresh_auswahl()

    def add_selected(self):
        it = self.tiles.currentItem()
        if it is None:
            self.lbl_khinweis.setText("Bitte zuerst eine Leistung antippen.")
            return
        self.add_leistung(it.data(Qt.UserRole))

    def _drop(self, quelle):
        if quelle is self.tiles and self.tiles.currentItem() is not None:
            self.add_leistung(self.tiles.currentItem().data(Qt.UserRole))

    @guard
    def change_menge(self, delta):
        pid = selected_key(self.pos)
        if pid is None:
            return
        p = db.get("tblPositionen", pid)
        catalog.set_menge(pid, p["Menge"] + delta)
        self.refresh_auswahl()

    @guard
    def remove_pos(self):
        pid = selected_key(self.pos)
        if pid is not None:
            catalog.remove_position(pid)
            self.refresh_auswahl()

    # ------------------------------------------------------------ Kalkulation
    def _build_kal(self):
        tab = QWidget()
        h = QHBoxLayout(tab)
        left = QVBoxLayout()
        self.kreport = QPlainTextEdit()
        self.kreport.setReadOnly(True)
        self.kreport.setFont(QFont("Consolas", 10))
        left.addWidget(self.kreport, 3)
        left.addWidget(label("Unternehmensrichtlinien", "h2"))
        self.kpolicy = QPlainTextEdit()
        self.kpolicy.setReadOnly(True)
        left.addWidget(self.kpolicy, 2)
        h.addLayout(left, 4)
        right = QVBoxLayout()
        right.addWidget(label("Abrechnungsmodelle (Vorschläge der Kalkulationsengine)", "h2"))
        self.ksug = table(["Nr.", "Modell", "Vorschlag", "DB", "DB %"], [50, 300, 190, 90])
        self.ksug.itemSelectionChanged.connect(self.show_begruendung)
        right.addWidget(self.ksug, 3)
        self.kgrund = QPlainTextEdit()
        self.kgrund.setReadOnly(True)
        right.addWidget(self.kgrund, 2)
        row = QHBoxLayout()
        row.addWidget(button("Vorschlag übernehmen", self.apply_suggestion, "primary"))
        row.addWidget(button("Rabatt genehmigen (GF)", self.rabatt_genehmigen))
        right.addLayout(row)
        self.kempf = QPlainTextEdit()
        self.kempf.setReadOnly(True)
        right.addWidget(self.kempf, 2)
        h.addLayout(right, 5)
        return tab

    def refresh_kal(self):
        self.kreport.setPlainText(pricing.report(self.vid))
        self.kpolicy.setPlainText(policy.as_text(self.vid))
        self._sug = pricing.suggestions(self.vid)
        rows = []
        for s in self._sug:
            werte = []
            if s["Raummiete"] > 0:
                werte.append("Miete " + fmt_num(s["Raummiete"], 0))
            if s["Mindestumsatz"] > 0:
                werte.append("MU " + fmt_num(s["Mindestumsatz"], 0))
            w = " / ".join(werte)
            if s["PauschalePP"] > 0:
                w = fmt_num(s["PauschalePP"], 2) + " p. P."
            if s["Machbar"] != 1:
                w = "nicht empfohlen"
            rows.append([int(s["Modell"]), s["Titel"], w, fmt_num(s["DB"], 0), fmt_pct(s["DBQuote"])])
        fill_table(self.ksug, rows, list(range(len(rows))))
        self.kgrund.setPlainText("Modell antippen, um die wirtschaftliche Begründung anzuzeigen.")
        e = pricing.empfehlungen(self.vid)
        self.kempf.setPlainText("\n".join([e["AnzahlungText"], e["VerlaengerungText"], e["PersonalText"], e["UntergrenzeText"]]))

    def show_begruendung(self):
        i = selected_key(self.ksug)
        if i is not None:
            self.kgrund.setPlainText(self._sug[i]["Begruendung"])

    @guard
    def apply_suggestion(self):
        i = selected_key(self.ksug)
        if i is None:
            raise AppError("Bitte zuerst ein Abrechnungsmodell auswählen.")
        if ask(self, "Modell »%s« in den Vorgang übernehmen? Vorhandene Raummieten werden ersetzt." % self._sug[i]["Titel"]):
            pricing.apply_suggestion(self.vid, self._sug[i])
            self.refresh_kal()
            self.refresh_header()

    @guard
    def rabatt_genehmigen(self):
        policy.rabatt_genehmigen(self.vid)
        self.refresh_kal()

    # ------------------------------------------------------------ Vertrag
    def _build_ver(self):
        tab = QWidget()
        lay = QVBoxLayout(tab)
        row = QHBoxLayout()
        self.vver = combo([])
        self.vver.setMinimumWidth(330)
        self.vver.currentIndexChanged.connect(self.on_version)
        row.addWidget(self.vver)
        row.addWidget(button("Version speichern", self.save_version, "primary"))
        self.btn_check = button("Prüfen", self.run_check)
        self.btn_adv = button("Gegenprüfung", self.run_adversarial)
        self.btn_approve = button("Freigeben", self.approve)
        for b in (self.btn_check, self.btn_adv, self.btn_approve):
            row.addWidget(b)
        row.addWidget(button("PDF", self.pdf_entwurf))
        row.addWidget(button("Vergleichen", self.compare))
        row.addStretch(1)
        lay.addLayout(row)
        self.lbl_impact = label("", "warn", True)
        lay.addWidget(self.lbl_impact)
        split = QSplitter(Qt.Horizontal)
        self.vtext = touch_scroll(QTextBrowser())
        split.addWidget(self.vtext)
        self.ver_intern = QWidget()
        r = QVBoxLayout(self.ver_intern)
        r.setContentsMargins(0, 0, 0, 0)
        self.vfind = table(["Stufe", "Klausel / Thema"], [90])
        self.vfind.itemSelectionChanged.connect(self.show_finding)
        r.addWidget(self.vfind, 2)
        rr = QHBoxLayout()
        rr.addWidget(button("Erläuterung ein/aus", lambda: self.vdetail.setVisible(not self.vdetail.isVisible())))
        rr.addWidget(button("Alle Feststellungen", lambda: self.show_report("VALIDIERUNG")))
        rr.addWidget(button("Gegenprüfung", lambda: self.show_report("GEGENPRUEFUNG")))
        r.addLayout(rr)
        self.vdetail = touch_scroll(QTextBrowser())
        r.addWidget(self.vdetail, 3)
        split.addWidget(self.ver_intern)
        split.setSizes([700, 520])
        lay.addWidget(split, 1)
        return tab

    def refresh_ver(self, neu_laden=True):
        if neu_laden:
            self.vver.blockSignals(True)
            self.vver.clear()
            self.vver.addItem("Live-Vorschau (aktueller Stand der Absprache)", 0)
            for c in db.find("tblVertraege", VorgangID=self.vid, order="Version"):
                self.vver.addItem("Version %d – %s – %s" % (int(c["Version"]), c["Art"], c["Status"]), int(c["ID"]))
            i = self.vver.findData(self.cid)
            self.vver.setCurrentIndex(i if i >= 0 else 0)
            self.vver.blockSignals(False)
            self.cid = self.vver.currentData() or 0
        html_text, bilder = document.render_html(self.cid, bool(self.cid) and contract.is_locked(self.cid), None if self.cid else self.vid)
        doc = self.vtext.document()
        from PySide6.QtCore import QUrl
        from PySide6.QtGui import QTextDocument
        for name, img in bilder.items():
            doc.addResource(QTextDocument.ImageResource, QUrl(name), img)
        self.vtext.setHtml(html_text)
        impact = contract.change_impact(self.vid)
        self.lbl_impact.setText(("Absprache weicht von der letzten Vertragsversion ab (%d Bestandteile) – neue Version bzw. Nachtrag speichern." % len(impact)) if impact else "")
        self.fill_findings()

    def on_version(self, *_):
        self.cid = self.vver.currentData() or 0
        self.refresh_ver(False)

    def fill_findings(self):
        self._findings = legalcheck.findings(self.cid, "VALIDIERUNG") if self.cid else []
        rows = []
        for f in self._findings:
            nr = int(f["KlauselNr"])
            rows.append([style.STUFE_TEXT.get(f["Stufe"], f["Stufe"]), ("§ %d " % nr if 0 < nr < 900 else "") + f["Titel"]])
        fill_table(self.vfind, rows, list(range(len(rows))))
        for r, f in enumerate(self._findings):
            it = self.vfind.item(r, 0)
            it.setForeground(QColor("white"))
            it.setBackground(QColor(style.STUFE_FARBE.get(f["Stufe"], "#888")))
        if not self.cid:
            self.vdetail.setPlainText("Live-Vorschau: Zum Prüfen bitte zuerst eine Version speichern.\n\n" + legalcheck.DISCLAIMER)
        elif not rows:
            self.vdetail.setPlainText("Diese Version wurde noch nicht geprüft.")
        else:
            self.vdetail.setPlainText("Gesamtergebnis: %s\nFeststellung antippen für Begründung, Rechtsgrundlage, Angriffspunkte und Verbesserungsvorschlag.\n\n%s"
                                      % (style.STUFE_TEXT[legalcheck.worst_level(self.cid)], legalcheck.DISCLAIMER))

    def show_finding(self):
        i = selected_key(self.vfind)
        if i is None:
            return
        f = self._findings[i]
        s = "[%s] %s\n\nBegründung: %s\nRechtsgrundlage: %s\n" % (style.STUFE_TEXT.get(f["Stufe"], f["Stufe"]), f["Titel"], f["Begruendung"], f["Rechtsgrundlage"])
        for titel, feld in (("Angriffspunkte", "Angriffspunkte"), ("Verbesserung", "Vorschlag"), ("Alternative Formulierung", "Alternative")):
            if f[feld]:
                s += "%s: %s\n" % (titel, f[feld])
        s += "Prüfdatum: %s\nVerifizierungsstatus: %s\n" % (fmt_date(f["Pruefdatum"]), f["Verifizierung"])
        for k in contract.stored_clauses(self.cid):
            if int(k["Nr"]) == int(f["KlauselNr"]):
                lib = db.find("tblKlauseln", KlauselKey=k["KlauselKey"])
                if lib:
                    s += "\nErläuterung zur Klausel (%s): %s\n" % (k["KlauselKey"], lib[-1]["Erlaeuterung"])
        self.vdetail.setVisible(True)
        self.vdetail.setPlainText(s + "\n" + legalcheck.DISCLAIMER)

    def show_report(self, instanz):
        if self.cid:
            self.vdetail.setVisible(True)
            self.vdetail.setPlainText(legalcheck.report(self.cid, instanz) or "Noch nicht durchgeführt.")

    def _need_version(self):
        if not self.cid:
            raise AppError("Bitte zuerst eine gespeicherte Version auswählen (oder »Version speichern«).")
        return self.cid

    @guard
    def save_version(self):
        if policy.has_blocker(self.vid) and security.can("INTERN_SEHEN"):
            info(self, "Hinweis: Es bestehen Verstöße gegen Unternehmensrichtlinien (siehe Reiter Kalkulation). Die Version wird gespeichert, "
                 "die Freigabe ist jedoch eingeschränkt.\n\n" + policy.as_text(self.vid))
        self.cid = contract.create_draft(self.vid)
        self.refresh_ver(True)
        self.refresh_header()

    @guard
    def run_check(self):
        s = legalcheck.run(self._need_version())
        self.refresh_ver(True)
        info(self, "Prüfung abgeschlossen. Gesamtergebnis: %s\n\n%s" % (style.STUFE_TEXT[s], legalcheck.DISCLAIMER))

    @guard
    def run_adversarial(self):
        n = adversarial.run(self._need_version())
        self.refresh_ver(True)
        TextDialog(self, "Gegenprüfung (%d Angriffspunkte) und Verbesserungsvorschläge" % n,
                   "ANGRIFFSPUNKTE AUS SICHT DER GEGENSEITE\n\n" + legalcheck.report(self.cid, "GEGENPRUEFUNG")
                   + "\n\nRECHTLICH ZULÄSSIGE VERBESSERUNGEN (ZWEITE INSTANZ)\n\n" + legalcheck.report(self.cid, "VERBESSERUNG")).exec()

    @guard
    def approve(self):
        cid = self._need_version()
        if not legalcheck.has_run(cid):
            legalcheck.run(cid)
        s = legalcheck.worst_level(cid)
        hinweis = ""
        if legalcheck.rank(s) >= 3 or policy.has_blocker(self.vid):
            hinweis = InputDialog.get(self, "Freigabe mit Risiko", "Prüfergebnis: %s%s. Bitte die Begründung der Freigabe dokumentieren "
                                      "(z. B. anwaltliche Freigabe, Entscheidung der Geschäftsführung):"
                                      % (style.STUFE_TEXT[s], " / Richtlinienverstöße" if policy.has_blocker(self.vid) else ""))
            if not hinweis:
                return
        contract.approve(cid, hinweis)
        self.refresh_ver(True)
        self.refresh_header()
        info(self, "Version freigegeben. Der Vertrag kann jetzt im Reiter »Abschluss« unterzeichnet werden.")

    @guard
    def pdf_entwurf(self):
        cid = self._need_version()
        c = contract.get_contract(cid)
        document.open_file(c["PdfPfad"] if c["Gesperrt"] == 1 and c["PdfPfad"] else document.export_pdf(cid, False))

    @guard
    def compare(self):
        if not self.cid:
            if not contract.latest_contract_id(self.vid):
                raise AppError("Es gibt noch keine gespeicherte Version zum Vergleichen.")
            TextDialog(self, "Vergleich: letzte Version → aktueller Stand", contract.diff_as_text(contract.change_impact(self.vid))).exec()
            return
        ids = [int(c["ID"]) for c in db.find("tblVertraege", VorgangID=self.vid, order="Version")]
        i = ids.index(self.cid)
        if i == 0:
            raise AppError("Zu dieser Version gibt es keine Vorgängerversion.")
        TextDialog(self, "Vergleich mit der Vorgängerversion", contract.diff_as_text(contract.diff_versions(ids[i - 1], self.cid))).exec()

    # ------------------------------------------------------------ Vorgangsakte
    def _build_akt(self):
        tab = QWidget()
        h = QHBoxLayout(tab)
        left = QVBoxLayout()
        left.addWidget(label("Verlauf (Absprachen, Kommunikation, Versionen, Zahlungen)", "h2"))
        self.jlist = table(["Zeit", "Typ", "Betreff"], [170, 130])
        self.jlist.itemSelectionChanged.connect(self.show_journal)
        left.addWidget(self.jlist, 3)
        self.jdetail = QPlainTextEdit()
        self.jdetail.setReadOnly(True)
        left.addWidget(self.jdetail, 1)
        row = QHBoxLayout()
        for typ in ("Telefonat", "E-Mail", "Gesprächsnotiz", "Aushandlung", "Bestätigung"):
            row.addWidget(button("+ " + typ, lambda _=False, t=typ: self.add_note(t)))
        left.addLayout(row)
        row = QHBoxLayout()
        row.addWidget(button("Stornierung erfassen", self.storno, "danger"))
        row.addWidget(button("Akte exportieren", self.export_akte))
        row.addStretch(1)
        left.addLayout(row)
        h.addLayout(left, 3)
        right = QVBoxLayout()
        right.addWidget(label("Dokumente des Vorgangs", "h2"))
        row = QHBoxLayout()
        self.dsuche = QLineEdit()
        self.dsuche.setPlaceholderText("Suche …")
        self.dsuche.textChanged.connect(lambda *_: self.refresh_akt())
        row.addWidget(self.dsuche, 1)
        row.addWidget(button("Öffnen", self.open_doc, "primary"))
        right.addLayout(row)
        self.dlist = touch_scroll(QListWidget())
        right.addWidget(self.dlist, 2)
        right.addWidget(label("Zahlungen", "h2"))
        self.zlist = table(["Zahlung"], [])
        right.addWidget(self.zlist, 1)
        right.addWidget(button("Zahlung als erhalten buchen", self.zahlung_ok))
        h.addLayout(right, 2)
        return tab

    def refresh_akt(self):
        j = list(reversed(db.find("tblJournal", VorgangID=self.vid)))
        fill_table(self.jlist, [[x["Zeit"], x["Typ"], ("[!] " if x["Vertragsrelevant"] == 1 else "") + x["Betreff"]] for x in j], [int(x["ID"]) for x in j])
        self.dlist.clear()
        for p in paths.list_files(self.vid, self.dsuche.text().strip()):
            it = QListWidgetItem(os.path.basename(p))
            it.setData(Qt.UserRole, p)
            self.dlist.addItem(it)
        z = db.find("tblZahlungen", VorgangID=self.vid)
        fill_table(self.zlist, [["%s  %s  fällig %s  %s %s" % (x["Art"], fmt_euro(x["Betrag"]), fmt_date(x["FaelligAm"]), x["Status"], fmt_date(x["ErhaltenAm"]))] for x in z],
                   [int(x["ID"]) for x in z])

    def show_journal(self):
        i = selected_key(self.jlist)
        if i is not None:
            x = db.get("tblJournal", i)
            self.jdetail.setPlainText("%s | %s | %s\n%s\n\n%s" % (x["Typ"], x["Benutzer"], x["Zeit"], x["Betreff"], x["Inhalt"]))

    @guard
    def add_note(self, typ):
        if NoteDialog(self, self.vid, typ).exec() == QDialog.Accepted:
            self.refresh_akt()

    @guard
    def storno(self):
        if ask(self, "Stornierung für diesen Vorgang erfassen? Als Zugangsdatum wird das heutige Datum dokumentiert."):
            import datetime
            grund = InputDialog.get(self, "Stornierung", "Grund / Erklärung des Auftraggebers (optional):")
            text = agreement.stornieren(self.vid, grund, datetime.date.today())
            document.export_akte(self.vid)
            self.refresh_akt()
            self.refresh_header()
            info(self, text)

    @guard
    def export_akte(self):
        document.open_file(document.export_akte(self.vid))
        self.refresh_akt()

    @guard
    def open_doc(self):
        it = self.dlist.currentItem()
        if it is not None:
            document.open_file(it.data(Qt.UserRole))

    @guard
    def zahlung_ok(self):
        i = selected_key(self.zlist)
        if i is not None:
            import datetime
            agreement.zahlung_erhalten(i, datetime.date.today())
            self.refresh_akt()

    # ------------------------------------------------------------ Abschluss
    def _build_abl(self):
        tab = QWidget()
        h = QHBoxLayout(tab)
        left = QVBoxLayout()
        self.astatus = QPlainTextEdit()
        self.astatus.setReadOnly(True)
        left.addWidget(self.astatus, 3)
        left.addWidget(label("Hinweis zur Form: Die Unterschrift auf dem Touchscreen ist eine einfache elektronische Signatur. Sie ist keine "
                             "qualifizierte elektronische Signatur und ersetzt nicht die gesetzliche Schriftform. Für die hier unterstützten "
                             "Vertragstypen ist nach den hinterlegten Regeln keine gesetzliche Schriftform bekannt; im Zweifel anwaltlich klären. "
                             "Zur Beweissicherung wird die Vertragskopie mit Prüfwert unmittelbar per E-Mail versendet.", "hint", True))
        h.addLayout(left, 1)
        right = QVBoxLayout()
        right.addWidget(button("1   Vertragsvorschau (PDF) öffnen", self.a_pdf))
        self.abest = QCheckBox("2   Der Auftraggeber hat den Vertrag vollständig gelesen und bestätigt den Inhalt ausdrücklich.")
        self.abest.clicked.connect(self.a_bestaetigt)
        right.addWidget(self.abest)
        row = QHBoxLayout()
        row.addWidget(button("3   Unterschrift Auftraggeber", lambda: self.a_sign("KUNDE"), "primary"))
        row.addWidget(button("4   Unterschrift Unternehmen", lambda: self.a_sign("FIRMA"), "primary"))
        right.addLayout(row)
        b = button("5   Vertrag abschließen (finale PDF mit Prüfwert)", self.a_final, "nav")
        b.setStyleSheet("text-align:center; font-weight:bold; min-height:54px;")
        right.addWidget(b)
        right.addWidget(button("6   Vertrag per E-Mail senden", self.a_mail))
        row = QHBoxLayout()
        row.addWidget(button("Unterzeichnete PDF öffnen", self.a_open))
        row.addWidget(button("Integrität prüfen (SHA-256)", self.a_verify))
        right.addLayout(row)
        row = QHBoxLayout()
        row.addWidget(button("Anzahlungsanforderung senden", lambda: self.a_vorlage("ANZAHLUNG_ANFORDERUNG")))
        row.addWidget(button("Erinnerung senden", lambda: self.a_vorlage("ERINNERUNG_UNTERSCHRIFT")))
        right.addLayout(row)
        right.addStretch(1)
        h.addLayout(right, 1)
        return tab

    def refresh_abl(self):
        cid = contract.latest_contract_id(self.vid)
        if not cid:
            self.astatus.setPlainText("Es ist noch keine Vertragsversion gespeichert.\nBitte im Reiter »Vertrag« eine Version speichern, prüfen und freigeben.")
            self.abest.setChecked(False)
            return
        c = contract.get_contract(cid)
        s = "%s – Version %d\nStatus: %s%s\nErstellt: %s von %s\n" % (c["Art"], int(c["Version"]), c["Status"],
                                                                     "  (gesperrt – Änderungen nur per Nachtrag)" if c["Gesperrt"] == 1 else "",
                                                                     fmt_date(c["ErstelltAm"]), c["ErstelltVon"])
        if security.can("INTERN_SEHEN"):
            s += ("Prüfergebnis: %s\n" % style.STUFE_TEXT[legalcheck.worst_level(cid)]) if legalcheck.has_run(cid) else "Prüfung: noch nicht durchgeführt\n"
        s += "Freigabe: %s\n" % (("%s am %s" % (c["FreigabeVon"], fmt_date(c["FreigabeAm"]))) if c["FreigabeVon"] else "ausstehend")
        s += "Inhalt bestätigt: %s\n" % ("ja" if c["Bestaetigt"] == 1 else "nein")
        s += "Unterschrift Auftraggeber: %s\n" % (("%s, %s" % (c["SigKundeName"], c["SigKundeAm"])) if c["SigKundeAm"] else "ausstehend")
        s += "Unterschrift Unternehmen: %s\n" % (("%s, %s" % (c["SigFirmaName"], c["SigFirmaAm"])) if c["SigFirmaAm"] else "ausstehend")
        s += "Signaturart: einfache elektronische Signatur\n\nPrüfwert Vertragstext (SHA-256):\n%s\n" % c["TextHash"]
        if c["PdfHash"]:
            s += "\nAbgeschlossen: %s\nPrüfwert PDF (SHA-256):\n%s\n%s" % (c["AbgeschlossenAm"], c["PdfHash"], c["PdfPfad"])
        self.astatus.setPlainText(s)
        self.abest.setChecked(c["Bestaetigt"] == 1)

    def _latest(self):
        cid = contract.latest_contract_id(self.vid)
        if not cid:
            raise AppError("Es ist noch keine Vertragsversion gespeichert (Reiter »Vertrag«).")
        return cid

    @guard
    def a_pdf(self):
        cid = self._latest()
        c = contract.get_contract(cid)
        document.open_file(c["PdfPfad"] if c["Gesperrt"] == 1 else document.export_pdf(cid, False))

    @guard
    def a_bestaetigt(self):
        try:
            cid = self._latest()
            if contract.get_contract(cid)["Status"] not in ("Freigegeben", "Versendet"):
                raise AppError("Die Vertragsversion muss zuerst geprüft und freigegeben werden (Reiter »Vertrag«).")
            contract.set_bestaetigt(cid, self.abest.isChecked())
        finally:
            self.refresh_abl()

    @guard
    def a_sign(self, rolle):
        cid = self._latest()
        contract.assert_editable(cid)
        if rolle == "KUNDE" and contract.get_contract(cid)["Bestaetigt"] != 1:
            raise AppError("Bitte zuerst die ausdrückliche Bestätigung des Vertragsinhalts durch den Auftraggeber einholen (Schritt 2).")
        if SignatureDialog(self, cid, rolle).exec() == QDialog.Accepted:
            self.refresh_abl()

    @guard
    def a_final(self):
        cid = self._latest()
        if not ask(self, "Vertrag jetzt abschließen? Die unterzeichnete Version wird als PDF gespeichert und gesperrt; spätere Änderungen sind "
                         "nur über einen Nachtrag möglich."):
            return
        pfad = document.finalize_signed(cid)
        self.refresh_abl()
        self.refresh_header()
        try:
            backup.backup_now(True)
        except Exception:  # noqa: BLE001
            pass
        if ask(self, "Vertrag abgeschlossen.\n%s\n\nJetzt per E-Mail an den Kunden senden?" % pfad):
            self._mail("VERTRAG_UNTERZEICHNET", cid, pfad)

    def _mail(self, vorlage, cid, anhang):
        from . import widgets
        if widgets.TEST_MODE:
            return
        MailDialog(self, self.vid, cid, vorlage, anhang).exec()
        self.refresh_abl()

    @guard
    def a_mail(self):
        cid = self._latest()
        c = contract.get_contract(cid)
        if c["Gesperrt"] == 1:
            self._mail("VERTRAG_UNTERZEICHNET", cid, c["PdfPfad"])
        else:
            self._mail("VERTRAG_ENTWURF", cid, document.export_pdf(cid, False))

    @guard
    def a_vorlage(self, vorlage):
        self._mail(vorlage, self._latest(), "")

    @guard
    def a_open(self):
        cid = contract.signed_contract_id(self.vid)
        if not cid:
            raise AppError("Es liegt noch kein unterzeichneter Vertrag vor.")
        document.open_file(contract.get_contract(cid)["PdfPfad"])

    @guard
    def a_verify(self):
        cid = contract.signed_contract_id(self.vid)
        if not cid:
            raise AppError("Es liegt noch kein unterzeichneter Vertrag vor.")
        info(self, contract.verify_integrity(cid) + "\n\nHinweis: Der Referenzwert liegt in der Datenbank und in der Begleitdatei *.sha256.txt. "
             "Für einen belastbaren Nachweis sollte er zusätzlich extern aufbewahrt werden (z. B. in der an den Kunden gesendeten E-Mail).")
