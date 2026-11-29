"""Datenzugriffsschicht: lokale SQLite-Datenbank (eine Datei, kein Server).

Tabellen und Felder entsprechen avtool/data/schema.py. Datensaetze sind dicts mit den Feldnamen.
Datenbank-Trigger erzwingen, dass unterzeichnete Vertragsversionen und das Audit-Protokoll
nicht veraendert oder geloescht werden koennen - unabhaengig vom Programmcode.
"""
import datetime
import json
import os
import sqlite3

from .data import schema, seed
from .util import AppError, to_date, to_num

_con = None
_path = None
SQLTYPE = {"T": "TEXT", "N": "REAL", "D": "TEXT"}


def con():
    if _con is None:
        raise AppError("Datenbank ist nicht geöffnet.")
    return _con


def path():
    return _path


def _types(tbl):
    return dict(schema.TABLES[tbl])


def pk(tbl):
    return schema.TABLES[tbl][0][0]


def _out(tbl, row):
    t = _types(tbl)
    d = {}
    for k in row.keys():
        v = row[k]
        if t[k] == "D":
            v = to_date(v)
        elif t[k] == "N":
            v = 0.0 if v is None else v
        elif v is None:
            v = ""
        d[k] = v
    return d


def _in(tbl, feld, v):
    t = _types(tbl)
    if feld not in t:
        raise AppError(f"Unbekanntes Feld '{feld}' in Tabelle '{tbl}'")
    if t[feld] == "D":
        d = to_date(v)
        return d.isoformat() if d else None
    if t[feld] == "N":
        if v is None or v == "":
            return None
        return to_num(v)
    return "" if v is None else str(v)


def open_db(db_path):
    """Oeffnet die Datenbank; legt sie mit Schema und Stammdaten an, falls sie nicht existiert."""
    global _con, _path
    close_db()
    neu = db_path == ":memory:" or not os.path.exists(db_path)
    if db_path != ":memory:":
        os.makedirs(os.path.dirname(os.path.abspath(db_path)), exist_ok=True)
    _con = sqlite3.connect(db_path, isolation_level=None)
    _con.row_factory = sqlite3.Row
    _con.execute("PRAGMA foreign_keys = ON")
    _con.execute("PRAGMA journal_mode = WAL" if db_path != ":memory:" else "PRAGMA journal_mode = MEMORY")
    _path = db_path
    if neu:
        _create()
        _seed()
    return _con


def close_db():
    global _con, _path
    if _con is not None:
        _con.close()
    _con = None
    _path = None


def _create():
    c = con()
    for tbl, cols in schema.TABLES.items():
        defs = []
        for i, (name, typ) in enumerate(cols):
            defs.append(f'"{name}" {SQLTYPE[typ]}' + (" PRIMARY KEY" if i == 0 else ""))
        c.execute(f'CREATE TABLE "{tbl}" ({", ".join(defs)})')
    for tbl, feld in (("tblVorgaenge", "KundeID"), ("tblPositionen", "VorgangID"), ("tblVertraege", "VorgangID"),
                      ("tblVertragsklauseln", "VertragID"), ("tblPruefung", "VertragID"), ("tblJournal", "VorgangID"),
                      ("tblZahlungen", "VorgangID"), ("tblVersand", "VorgangID"), ("tblSignaturen", "VertragID"),
                      ("tblSigStriche", "SignaturID"), ("tblKlauseln", "KlauselKey")):
        c.execute(f'CREATE INDEX "ix_{tbl}_{feld}" ON "{tbl}" ("{feld}")')
    # Unveraenderlichkeit unterzeichneter Vertragsversionen
    c.executescript("""
    CREATE TRIGGER trg_vertrag_gesperrt_upd BEFORE UPDATE ON tblVertraege WHEN OLD.Gesperrt = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_vertrag_gesperrt_del BEFORE DELETE ON tblVertraege WHEN OLD.Gesperrt = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_klausel_gesperrt_upd BEFORE UPDATE ON tblVertragsklauseln
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = OLD.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_klausel_gesperrt_del BEFORE DELETE ON tblVertragsklauseln
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = OLD.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_klausel_gesperrt_ins BEFORE INSERT ON tblVertragsklauseln
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = NEW.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_sig_gesperrt_upd BEFORE UPDATE ON tblSignaturen
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = OLD.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_sig_gesperrt_del BEFORE DELETE ON tblSignaturen
    WHEN (SELECT Gesperrt FROM tblVertraege WHERE ID = OLD.VertragID) = 1
    BEGIN SELECT RAISE(ABORT, 'Unterzeichnete Vertragsversion ist gesperrt'); END;
    CREATE TRIGGER trg_audit_upd BEFORE UPDATE ON tblAudit
    BEGIN SELECT RAISE(ABORT, 'Das Audit-Protokoll ist nicht aenderbar'); END;
    CREATE TRIGGER trg_audit_del BEFORE DELETE ON tblAudit
    BEGIN SELECT RAISE(ABORT, 'Das Audit-Protokoll ist nicht aenderbar'); END;
    """)


def _seed():
    here = os.path.join(os.path.dirname(os.path.abspath(__file__)), "data")
    c = con()
    c.execute("BEGIN")

    def put(tbl, rows):
        cols = [n for n, _ in schema.TABLES[tbl]]
        for r in rows:
            insert(tbl, dict(zip(cols, r)))

    put("tblConfig", seed.CONFIG)
    put("tblBenutzer", seed.USERS)
    put("tblRaeume", seed.ROOMS)
    put("tblEventTypen", seed.EVENT_TYPES)
    put("tblVorlagen", seed.MAIL_TEMPLATES)
    for (i, kat, bez, beschr, ek, sk, vk, ust, einheit, mm, zeit, marge, kl, storno, kombi, aus, schnell) in seed.CATALOG:
        insert("tblKatalog", dict(ID=i, Kategorie=kat, Bezeichnung=bez, Beschreibung=beschr, Einkaufskosten=ek, Selbstkosten=sk,
                                  NettoVK=vk, UStSatz=ust, BruttoVK=round(vk * (1 + ust / 100.0), 2), Einheit=einheit, Mindestmenge=mm,
                                  Zeitabhaengig=zeit, Mindestmarge=marge, Klauseln=kl, Stornobedingungen=storno,
                                  Kombinationsregeln=kombi, Ausschlussregeln=aus, Bild="", Schnellwahl=schnell, Aktiv=1))
    heute = datetime.date.today()
    with open(os.path.join(here, "klauseln.json"), encoding="utf-8") as f:
        klauseln = json.load(f)
    for i, k in enumerate(sorted(klauseln, key=lambda x: x["sort"]), start=1):
        insert("tblKlauseln", dict(ID=i, KlauselKey=k["key"], Version=k.get("version", 1), Thema=k["thema"], Titel=k["titel"],
                                   Text=k["text"], Bedingung=k.get("bedingung", ""), Ausschluss=k.get("ausschluss", ""),
                                   Zielgruppe=k.get("zielgruppe", "ALLE"), Rechtsgrundlagen=";".join(k.get("rechtsgrundlagen", [])),
                                   Sort=k["sort"], Pruefstatus=k.get("pruefstatus", "ENTWURF_UNGEPRUEFT"),
                                   Erlaeuterung=k.get("erlaeuterung", ""), GueltigAb=heute, Aktiv=1, GeaendertVon="Erstbefüllung"))
    with open(os.path.join(here, "recht.json"), encoding="utf-8") as f:
        recht = json.load(f)
    for r in recht:
        insert("tblRecht", dict(ID=r["id"], Gesetz=r["gesetz"], Paragraf=r["paragraf"], Absatz=r.get("absatz", ""),
                                Rechtsgebiet=r.get("rechtsgebiet", ""), Kurzinhalt=r.get("kurzinhalt", ""),
                                Anwendungsbereich=r.get("anwendungsbereich", ""), Quelle=r.get("quelle", ""), Stand="",
                                LetztePruefung=None, Verifiziert="NICHT_VERIFIZIERT", Rechtsprechung="", GeprueftVon=""))
    c.execute("COMMIT")


# ---------------------------------------------------------------- CRUD
def next_id(tbl):
    r = con().execute(f'SELECT COALESCE(MAX("{pk(tbl)}"), 0) + 1 FROM "{tbl}"').fetchone()
    return int(r[0])


def insert(tbl, d):
    """Fuegt einen Datensatz ein; vergibt bei fehlendem Primaerschluessel eine laufende Nummer. Liefert den Schluessel."""
    d = dict(d)
    p = pk(tbl)
    if d.get(p) in (None, "", 0) and _types(tbl)[p] == "N":
        d[p] = next_id(tbl)
    cols = list(d.keys())
    vals = [_in(tbl, k, d[k]) for k in cols]
    con().execute(f'INSERT INTO "{tbl}" ({", ".join(chr(34) + k + chr(34) for k in cols)}) VALUES ({", ".join("?" * len(cols))})', vals)
    key = d[p]
    return int(key) if _types(tbl)[p] == "N" else key


def update(tbl, key, d):
    if not d:
        return
    cols = [k for k in d.keys() if k != pk(tbl)]
    if not cols:
        return
    try:
        con().execute(f'UPDATE "{tbl}" SET {", ".join(chr(34) + k + chr(34) + " = ?" for k in cols)} WHERE "{pk(tbl)}" = ?',
                      [_in(tbl, k, d[k]) for k in cols] + [key])
    except sqlite3.IntegrityError as e:
        raise AppError(str(e) + ". Änderungen sind nur über einen Nachtrag möglich.")


def get(tbl, key):
    r = con().execute(f'SELECT * FROM "{tbl}" WHERE "{pk(tbl)}" = ?', (key,)).fetchone()
    return _out(tbl, r) if r else None


def find(tbl, order=None, **where):
    """Alle Datensaetze mit feld = wert (UND-verknuepft), sortiert nach order (Standard: Einfuegereihenfolge)."""
    sql = f'SELECT * FROM "{tbl}"'
    vals = []
    if where:
        sql += " WHERE " + " AND ".join(f'"{k}" = ?' for k in where)
        vals = [_in(tbl, k, v) for k, v in where.items()]
    sql += f" ORDER BY {order}" if order else " ORDER BY rowid"
    return [_out(tbl, r) for r in con().execute(sql, vals).fetchall()]


def all_rows(tbl, order=None):
    return find(tbl, order=order)


def delete(tbl, key):
    try:
        con().execute(f'DELETE FROM "{tbl}" WHERE "{pk(tbl)}" = ?', (key,))
    except sqlite3.IntegrityError as e:
        raise AppError(str(e))


def delete_where(tbl, **where):
    try:
        con().execute(f'DELETE FROM "{tbl}" WHERE ' + " AND ".join(f'"{k}" = ?' for k in where),
                      [_in(tbl, k, v) for k, v in where.items()])
    except sqlite3.IntegrityError as e:
        raise AppError(str(e))


def fields(tbl):
    return [n for n, _ in schema.TABLES[tbl]]


def field_type(tbl, feld):
    return _types(tbl)[feld]


# ---------------------------------------------------------------- Konfiguration
def cfg(key):
    r = con().execute('SELECT Wert FROM tblConfig WHERE Schluessel = ?', (key,)).fetchone()
    return (r[0] or "") if r else ""


def cfgn(key):
    return to_num(cfg(key))


def set_cfg(key, wert):
    if con().execute('SELECT 1 FROM tblConfig WHERE Schluessel = ?', (key,)).fetchone():
        con().execute('UPDATE tblConfig SET Wert = ? WHERE Schluessel = ?', (str(wert), key))
    else:
        con().execute('INSERT INTO tblConfig (Schluessel, Wert, Gruppe, Beschreibung) VALUES (?, ?, ?, ?)', (key, str(wert), "System", ""))
