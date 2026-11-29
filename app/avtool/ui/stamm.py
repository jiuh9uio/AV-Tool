"""Stammdaten-Editor (Katalog, Klauselbibliothek, Rechtsdatenbank, Konfiguration, Benutzer, Raeume, Vorlagen,
Audit-Protokoll) und Einstellungsseite."""
from PySide6.QtCore import Qt
from PySide6.QtWidgets import (QFileDialog, QFormLayout, QGridLayout, QHBoxLayout, QLineEdit, QPlainTextEdit, QScrollArea, QVBoxLayout,
                               QWidget)

from .. import agreement, audit, backup, catalog, contract, db, legalkb, mail, security
from ..util import AppError, fmt_date, to_date
from .widgets import InputDialog, ask, button, fill_table, guard, info, label, selected_key, show_keyboard, table, touch_scroll

LANG = {"Text", "Beschreibung", "Kurzinhalt", "Anwendungsbereich", "Erlaeuterung", "Inhalt", "Details", "Leitsatz", "Hinweis",
        "Stornobedingungen", "Rechtsprechung"}
GESPERRT = {"PinSalt", "PinHash", "Hash", "VorHash", "Verifiziert", "LetztePruefung", "GeprueftVon", "BruttoVK", "Version", "GueltigAb",
            "GeaendertVon", "Pruefstatus"}
ANZEIGE = {"tblKatalog": ("Kategorie", "Bezeichnung"), "tblKlauseln": ("KlauselKey", "Titel"), "tblRecht": ("ID", "Verifiziert"),
           "tblConfig": ("Schluessel", "Wert"), "tblAudit": ("Zeit", "Aktion"), "tblBenutzer": ("Name", "Rolle"),
           "tblRaeume": ("Name", "KapazitaetMax"), "tblEventTypen": ("Art", "Vertragstyp"), "tblVorlagen": ("Schluessel", "Betreff"),
           "tblRechtsprechung": ("Gericht", "Aktenzeichen")}
HINWEIS = {
    "tblRecht": "Einträge gelten erst nach dokumentierter manueller Prüfung gegen die amtliche Quelle als verifiziert. Die Erstbefüllung ist "
                "NICHT verifiziert. Ein automatischer Online-Abgleich ist nicht implementiert.",
    "tblKlauseln": "Speichern erzeugt eine neue Version der Klausel; die bisherige Version bleibt erhalten und wird deaktiviert. Neue "
                   "Versionen haben den Status ENTWURF_UNGEPRUEFT (anwaltliche Prüfung empfohlen).",
    "tblBenutzer": "Rollen: ADMIN, GF (Geschäftsführung), MA (Mitarbeiter).",
    "tblAudit": "Revisionsprotokoll (nur lesend). Jeder Eintrag ist mit dem Hash des Vorgängers verkettet; die Datenbank verhindert Änderungen.",
    "tblKatalog": "Klauseln: Themen der Klauselbibliothek (mit ; getrennt). Kombinations-/Ausschlussregeln: IDs anderer Leistungen "
                  "(mit | bzw. , getrennt). Bild: Pfad zu einer Bilddatei (optional).",
    "tblConfig": "Nur das Feld »Wert« kann geändert werden. Änderungen werden protokolliert.",
    "tblRechtsprechung": "Entscheidungen nur mit überprüfbarer Fundstelle erfassen.",
}


class TableEditor(QWidget):
    def __init__(self, tbl, titel, recht, filter_feld="", filter_wert="", on_close=None):
        super().__init__()
        self.setObjectName("page")
        self.tbl, self.recht, self.ff, self.fw = tbl, recht, filter_feld, filter_wert
        self.key = None
        self.on_close = on_close
        lay = QVBoxLayout(self)
        row = QHBoxLayout()
        row.addWidget(label(titel, "h1"), 1)
        if recht != "NIE" and tbl != "tblConfig":
            row.addWidget(button("Neu", self.neu))
        if recht != "NIE":
            row.addWidget(button("Speichern", self.save, "primary", 160))
        if tbl == "tblRecht":
            row.addWidget(button("Als geprüft dokumentieren", self.verify))
            row.addWidget(button("CSV-Import", self.import_csv))
        if tbl == "tblBenutzer":
            row.addWidget(button("PIN setzen", self.set_pin))
        if tbl == "tblAudit":
            row.addWidget(button("Protokollkette prüfen", self.chain))
        if on_close:
            row.addWidget(button("Zurück", on_close))
        lay.addLayout(row)
        lay.addWidget(label(HINWEIS.get(tbl, ""), "hint", True))
        h = QHBoxLayout()
        left = QVBoxLayout()
        self.suche = QLineEdit()
        self.suche.setPlaceholderText("Suche …")
        self.suche.textChanged.connect(lambda *_: self.fill())
        left.addWidget(self.suche)
        a = ANZEIGE.get(tbl, tuple(db.fields(tbl)[:2]))
        self.liste = table(list(a), [190])
        self.liste.setMinimumWidth(430)
        self.liste.itemSelectionChanged.connect(self.show_row)
        left.addWidget(self.liste, 1)
        h.addLayout(left, 2)
        form_w = QWidget()
        form = QFormLayout(form_w)
        form.setLabelAlignment(Qt.AlignRight | Qt.AlignTop)
        self.f = {}
        for feld in db.fields(tbl):
            lang = feld in LANG or (tbl == "tblVorlagen" and feld == "Text")
            w = QPlainTextEdit() if lang else QLineEdit()
            if lang:
                w.setMinimumHeight(260 if (tbl == "tblKlauseln" and feld == "Text") else 110)
            if recht == "NIE" or feld in GESPERRT or (tbl == "tblConfig" and feld != "Wert"):
                w.setReadOnly(True)
                w.setStyleSheet("background:#f0f1f3;")
            self.f[feld] = w
            form.addRow(feld, w)
        sc = QScrollArea()
        sc.setWidgetResizable(True)
        sc.setWidget(form_w)
        touch_scroll(sc)
        h.addWidget(sc, 3)
        lay.addLayout(h, 1)
        self.fill()

    def fill(self):
        a = ANZEIGE.get(self.tbl, tuple(db.fields(self.tbl)[:2]))
        s = self.suche.text().strip().lower()
        rows, keys = [], []
        daten = db.all_rows(self.tbl)
        if self.tbl == "tblAudit":
            daten = list(reversed(daten))[:1000]
        for r in daten:
            if self.ff and str(r[self.ff]) not in self.fw.split("|"):
                continue
            if self.tbl == "tblKlauseln" and r["Aktiv"] != 1 and not s:
                continue
            zeile = " ".join(str(r[x]) for x in a)
            if self.tbl == "tblRecht":
                zeile += " %s %s %s %s" % (r["Kurzinhalt"], r["Rechtsgebiet"], r["Paragraf"], r["Gesetz"])
            if self.tbl == "tblKlauseln":
                zeile += " " + r["Thema"]
            if s and s not in zeile.lower():
                continue
            b = str(r[a[1]]) if not isinstance(r[a[1]], float) else ("%g" % r[a[1]])
            if self.tbl == "tblKlauseln":
                b += " (v%d%s)" % (int(r["Version"]), "" if r["Aktiv"] == 1 else ", inaktiv")
            rows.append([r[a[0]], b])
            keys.append(r[db.pk(self.tbl)])
        fill_table(self.liste, rows, keys)

    def show_row(self):
        k = selected_key(self.liste)
        if k is None:
            return
        self.key = k
        r = db.get(self.tbl, k)
        for feld, w in self.f.items():
            v = r[feld]
            if db.field_type(self.tbl, feld) == "D":
                t = fmt_date(v)
            elif isinstance(v, float):
                t = ("%g" % v).replace(".", ",")
            else:
                t = str(v)
            w.setPlainText(t) if isinstance(w, QPlainTextEdit) else w.setText(t)

    def collect(self):
        d = {}
        for feld, w in self.f.items():
            t = (w.toPlainText() if isinstance(w, QPlainTextEdit) else w.text()).strip()
            typ = db.field_type(self.tbl, feld)
            if typ == "D":
                d[feld] = to_date(t)
            elif typ == "N":
                d[feld] = t
            else:
                d[feld] = t
        return d

    @guard
    def neu(self):
        self.key = None
        self.liste.clearSelection()
        for feld, w in self.f.items():
            w.setPlainText("") if isinstance(w, QPlainTextEdit) else w.setText("1" if feld == "Aktiv" else "")

    @guard
    def save(self):
        security.require(self.recht)
        d = self.collect()
        pk = db.pk(self.tbl)
        tbl = self.tbl
        if tbl == "tblKatalog":
            if self.key is None:
                d["ID"] = ""
            w = catalog.save_item(d)
            if w:
                info(self, "Gespeichert. Hinweis: " + w)
        elif tbl == "tblKlauseln":
            if self.key is not None and not ask(self, "Es wird eine neue Version der Klausel »%s« angelegt. Bestehende Verträge bleiben unverändert. Fortfahren?" % d["KlauselKey"]):
                return
            contract.new_clause_version(d)
        elif tbl == "tblConfig":
            if self.key is None:
                return
            audit.log_event("EINSTELLUNG", "Konfiguration", self.key, "alt: %s | neu: %s" % (db.cfg(self.key), d["Wert"]))
            db.set_cfg(self.key, d["Wert"])
        else:
            if tbl == "tblRecht":
                if not d["ID"]:
                    raise AppError("Bitte eine eindeutige ID vergeben (z. B. BGB-309-5).")
                if not d["Quelle"]:
                    raise AppError("Ohne überprüfbare Quellenangabe kann keine Rechtsgrundlage gespeichert werden.")
                d.update(Verifiziert=legalkb.ST_UNVERIFIZIERT, LetztePruefung=None, GeprueftVon="")
            if self.key is not None:
                d.pop(pk, None)
                db.update(tbl, self.key, d)
            else:
                if db.field_type(tbl, pk) == "N":
                    d[pk] = ""
                elif not d[pk]:
                    raise AppError("Bitte das Feld »%s« ausfüllen." % pk)
                if tbl == "tblBenutzer":
                    d.update(PinSalt="neu", PinHash="")
                self.key = db.insert(tbl, d)
            audit.log_event("STAMMDATEN", tbl, self.key, "gespeichert")
        self.fill()

    @guard
    def verify(self):
        if self.key is None:
            raise AppError("Bitte zuerst eine Rechtsgrundlage auswählen.")
        r = db.get("tblRecht", self.key)
        s = InputDialog.get(self, "Prüfung dokumentieren", "Ich habe »%s« gegen die amtliche Quelle (%s) geprüft. Geprüfter Rechtsstand "
                            "(z. B. »zuletzt geändert durch Gesetz vom …«):" % (legalkb.zitat(self.key), r["Quelle"]), True)
        if s:
            legalkb.mark_verified(self.key, s)
            self.fill()

    @guard
    def import_csv(self):
        pfad, _ = QFileDialog.getOpenFileName(self, "CSV-Datei wählen", "", "CSV (*.csv)")
        if pfad:
            info(self, "%d Einträge importiert (Status: nicht verifiziert)." % legalkb.import_csv(pfad))
            self.fill()

    @guard
    def set_pin(self):
        if self.key is None:
            raise AppError("Bitte zuerst einen Benutzer auswählen.")
        name = db.get("tblBenutzer", self.key)["Name"]
        if name != security.user_name:
            security.require("BENUTZER")
        s = InputDialog.get(self, "PIN setzen", "Neue PIN für »%s« (mindestens 4 Ziffern):" % name, True, True)
        if s:
            security.set_pin(name, s)
            info(self, "PIN geändert.")

    @guard
    def chain(self):
        n = audit.verify_chain()
        info(self, "Die Protokollkette ist unversehrt." if n == 0 else "ACHTUNG: Die Protokollkette ist ab Eintrag %d verändert worden." % n)


class SettingsPage(QWidget):
    def __init__(self, open_editor):
        super().__init__()
        self.setObjectName("page")
        self.open_editor = open_editor
        lay = QVBoxLayout(self)
        lay.addWidget(label("Einstellungen und Verwaltung", "h1"))
        grid = QGridLayout()
        eintraege = [
            ("Firmenstammdaten und Briefpapier", lambda: self.cfg("Firmenstammdaten", "Firma")),
            ("Unternehmensrichtlinien", lambda: self.cfg("Unternehmensrichtlinien", "Richtlinie")),
            ("Kalkulationsparameter", lambda: self.cfg("Kalkulationsparameter", "Kalkulation")),
            ("E-Mail-Einstellungen", lambda: self.cfg("E-Mail-Einstellungen", "EMail")),
            ("SMTP-Passwort sicher speichern", self.smtp_pw),
            ("Pfade und Signatur", lambda: self.cfg("Pfade und Signatur", "Pfade|Signatur")),
            ("Benutzer und PIN", lambda: open_editor("tblBenutzer", "Benutzer und PIN", "BENUTZER")),
            ("Räume", lambda: open_editor("tblRaeume", "Räume", "RICHTLINIEN")),
            ("Veranstaltungsarten (Maske)", lambda: open_editor("tblEventTypen", "Veranstaltungsarten", "RICHTLINIEN")),
            ("E-Mail-Vorlagen", lambda: open_editor("tblVorlagen", "E-Mail-Vorlagen", "RICHTLINIEN")),
            ("Rechtsprechung (Datenbank)", lambda: open_editor("tblRechtsprechung", "Rechtsprechung", "RECHT_PFLEGEN")),
            ("Audit-Protokoll", self.audit),
            ("Sicherung auf externen Datenträger", self.extern),
            ("Löschkonzept (Aufbewahrungsfristen)", self.loeschen),
        ]
        for i, (t, fn) in enumerate(eintraege):
            grid.addWidget(button(t, lambda _=False, f=fn: self._run(f)), i // 2, i % 2)
        lay.addLayout(grid)
        lay.addWidget(label("Datenbank: %s" % db.path(), "hint", True))
        lay.addStretch(1)

    @guard
    def _run(self, fn):
        fn()

    def cfg(self, titel, gruppe):
        self.open_editor("tblConfig", titel, "RICHTLINIEN", "Gruppe", gruppe)

    def smtp_pw(self):
        security.require("RICHTLINIEN")
        s = InputDialog.get(self, "SMTP-Passwort", "Das Passwort wird ausschließlich in der Anmeldeinformationsverwaltung von Windows gespeichert – "
                            "nicht in der Datenbank. Passwort für »%s«:" % db.cfg("SMTP_BENUTZER"), True, True)
        if s:
            mail.set_smtp_password(s)
            audit.log_event("SMTP_PASSWORT_GESETZT", "System", db.cfg("SMTP_BENUTZER"))
            info(self, "Passwort sicher gespeichert.")

    def audit(self):
        security.require("RICHTLINIEN")
        self.open_editor("tblAudit", "Audit-Protokoll", "NIE")

    def extern(self):
        ordner = QFileDialog.getExistingDirectory(self, "Zielordner auf dem externen Datenträger")
        if ordner:
            info(self, "Sicherung erstellt:\n" + backup.backup_to(ordner))

    def loeschen(self):
        n = agreement.anonymisiere_abgelaufene(False)
        if n == 0:
            info(self, "Keine Kundendatensätze mit abgelaufener Aufbewahrungsfrist (%s Jahre)." % db.cfg("POL_AUFBEWAHRUNG_JAHRE"))
        elif ask(self, "%d Kundendatensatz/-sätze mit abgelaufener Aufbewahrungsfrist gefunden. Personenbezogene Daten jetzt unwiderruflich "
                       "anonymisieren? (Vorher wird eine Sicherung empfohlen.)" % n):
            info(self, "%d Datensätze anonymisiert. Zugehörige Dokumente im Dateisystem bitte gesondert löschen." % agreement.anonymisiere_abgelaufene(True))
