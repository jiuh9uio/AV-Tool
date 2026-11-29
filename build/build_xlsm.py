#!/usr/bin/env python3
"""Erzeugt dist/AVTool.xlsm (Daten + VBA-Projekt) und dist/AVTool_Basis.xlsx (nur Daten).

Aufruf:  python3 build/build_xlsm.py
Die XLSM entsteht ohne Microsoft Excel (openpyxl + eigener MS-OVBA-Writer, siehe ovba.py).
Alternative unter Windows mit installiertem Excel: build/Build-AVTool.ps1.
"""
import datetime
import glob
import json
import os
import sys
import zipfile

import openpyxl
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE)
import ovba  # noqa: E402
import schema  # noqa: E402
import seed  # noqa: E402

SRC = os.path.join(ROOT, "src", "vba")
DATA = os.path.join(ROOT, "src", "data")
DIST = os.path.join(ROOT, "dist")


def code_name(sheet):
    return "sh" + sheet


def build_workbook():
    wb = openpyxl.Workbook()
    ws = wb.active
    ws.title = "Start"
    ws.sheet_properties.codeName = code_name("Start")
    ws.sheet_view.showGridLines = False
    ws.column_dimensions["A"].width = 4
    ws.column_dimensions["B"].width = 110
    ws["B2"] = "Smart Contract & Agreement Management"
    ws["B2"].font = Font(size=26, bold=True, color="1F3A5F")
    ws["B3"] = "Vertrags- und Veranstaltungsmanagement für Hotellerie und Gastronomie"
    ws["B3"].font = Font(size=13, color="555555")
    lines = [
        "",
        "Die Anwendung startet automatisch, sobald Makros aktiviert sind.",
        "",
        "Startet sie nicht:",
        "1. Gelbe Leiste »Inhalt aktivieren« bestätigen (Makros zulassen).",
        "2. Wird die Datei als »aus dem Internet« blockiert: Datei schließen, Rechtsklick > Eigenschaften > »Zulassen«.",
        "3. Erststart: Datei > Optionen > Trust Center > Einstellungen > Makroeinstellungen >",
        "    »Zugriff auf das VBA-Projektobjektmodell vertrauen« aktivieren (einmalig, siehe Installationsanleitung).",
        "4. Danach: Alt+F8 > AVTool_Start > Ausführen.",
        "",
        "Hinweis: Die Datentabellen sind im Normalbetrieb ausgeblendet und geschützt.",
    ]
    for i, t in enumerate(lines):
        c = ws.cell(row=5 + i, column=2, value=t)
        c.font = Font(size=12)

    doc = wb.create_sheet("Dokument")
    doc.sheet_properties.codeName = code_name("Dokument")
    doc.sheet_state = "hidden"

    for tbl, cols in schema.TABLES.items():
        t = wb.create_sheet(tbl)
        t.sheet_properties.codeName = code_name(tbl)
        t.sheet_state = "veryHidden"
        for i, (name, typ) in enumerate(cols, start=1):
            c = t.cell(row=1, column=i, value=name)
            c.font = Font(bold=True, color="FFFFFF")
            c.fill = PatternFill("solid", fgColor="1F3A5F")
            L = get_column_letter(i)
            t.column_dimensions[L].width = 18
            fmt = {"T": "@", "D": "DD.MM.YYYY", "N": "General"}[typ]
            # Spaltenformat fuer kuenftige Zeilen (Text bleibt Text, z. B. PLZ 01067)
            t.column_dimensions[L].number_format = fmt
        t.freeze_panes = "A2"
    return wb


def put_rows(wb, tbl, rows):
    ws = wb[tbl]
    cols = schema.TABLES[tbl]
    for r in rows:
        assert len(r) == len(cols), (tbl, len(r), len(cols), r)
        ws.append(list(r))
        rr = ws.max_row
        for i, (_, typ) in enumerate(cols, start=1):
            c = ws.cell(row=rr, column=i)
            if typ == "T":
                c.number_format = "@"
                if c.value is not None:
                    c.value = str(c.value)
                c.alignment = Alignment(wrap_text=False, vertical="top")
            elif typ == "D":
                c.number_format = "DD.MM.YYYY"


def fill_seed(wb):
    put_rows(wb, "tblConfig", seed.CONFIG)
    put_rows(wb, "tblBenutzer", seed.USERS)
    put_rows(wb, "tblRaeume", seed.ROOMS)
    put_rows(wb, "tblEventTypen", seed.EVENT_TYPES)
    put_rows(wb, "tblVorlagen", seed.MAIL_TEMPLATES)
    cat = []
    for (i, kat, bez, beschr, ek, sk, vk, ust, einheit, mm, zeit, marge, kl, storno, kombi, aus, schnell) in seed.CATALOG:
        cat.append((i, kat, bez, beschr, ek, sk, vk, ust, round(vk * (1 + ust / 100.0), 2), einheit, mm, zeit, marge,
                    kl, storno, kombi, aus, "", schnell, 1))
    put_rows(wb, "tblKatalog", cat)

    today = datetime.date.today()
    klauseln = json.load(open(os.path.join(DATA, "klauseln.json"), encoding="utf-8"))
    rows = []
    for i, k in enumerate(sorted(klauseln, key=lambda x: x["sort"]), start=1):
        rows.append((i, k["key"], k.get("version", 1), k["thema"], k["titel"], k["text"], k.get("bedingung", ""),
                     k.get("ausschluss", ""), k.get("zielgruppe", "ALLE"), ";".join(k.get("rechtsgrundlagen", [])),
                     k["sort"], k.get("pruefstatus", "ENTWURF_UNGEPRUEFT"), k.get("erlaeuterung", ""), today, 1,
                     "Erstbefüllung"))
    put_rows(wb, "tblKlauseln", rows)

    recht = json.load(open(os.path.join(DATA, "recht.json"), encoding="utf-8"))
    rows = []
    for r in recht:
        rows.append((r["id"], r["gesetz"], r["paragraf"], r.get("absatz", ""), r.get("rechtsgebiet", ""),
                     r.get("kurzinhalt", ""), r.get("anwendungsbereich", ""), r.get("quelle", ""), r.get("stand", ""),
                     None, r.get("verifiziert", "NICHT_VERIFIZIERT"), r.get("rechtsprechung", ""), ""))
    put_rows(wb, "tblRecht", rows)
    return len(klauseln), len(recht)


def load_modules(wb):
    mods = []
    files = sorted(glob.glob(os.path.join(SRC, "*.bas")) + glob.glob(os.path.join(SRC, "*.cls")))
    if os.environ.get("AVTOOL_EXTRA_MODULES"):   # nur fuer Fehlersuche
        files += sorted(glob.glob(os.path.join(os.environ["AVTOOL_EXTRA_MODULES"], "*.bas")))
    names = set()
    tw = ""
    for f in files:
        name = os.path.splitext(os.path.basename(f))[0]
        src = open(f, encoding="utf-8").read()
        src.encode("cp1252")  # bricht ab, falls Zeichen ausserhalb von Windows-1252 enthalten sind
        if name == "ThisWorkbook":
            tw = src
            continue
        kind = "class" if f.endswith(".cls") else "std"
        mods.append((name, kind, src))
        names.add(name)
    docs = [("ThisWorkbook", "workbook", tw or "Option Explicit\n")]
    for ws in wb.worksheets:
        docs.append((ws.sheet_properties.codeName, "sheet", "Option Explicit\n"))
    return docs + mods


def patch_package(xlsx_path, xlsm_path, vba_bin):
    zin = zipfile.ZipFile(xlsx_path)
    zout = zipfile.ZipFile(xlsm_path, "w", zipfile.ZIP_DEFLATED)
    for it in zin.infolist():
        data = zin.read(it.filename)
        if it.filename == "[Content_Types].xml":
            s = data.decode("utf-8")
            s = s.replace("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml",
                          "application/vnd.ms-excel.sheet.macroEnabled.main+xml")
            s = s.replace('<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">',
                          '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
                          '<Default Extension="bin" ContentType="application/vnd.ms-office.vbaProject"/>', 1)
            data = s.encode("utf-8")
        elif it.filename == "xl/_rels/workbook.xml.rels":
            s = data.decode("utf-8").replace(
                "</Relationships>",
                '<Relationship Id="rIdVbaProject" '
                'Type="http://schemas.microsoft.com/office/2006/relationships/vbaProject" '
                'Target="vbaProject.bin"/></Relationships>')
            data = s.encode("utf-8")
        elif it.filename == "xl/workbook.xml":
            s = data.decode("utf-8")
            assert "<workbookPr" in s
            if "<workbookPr/>" in s:
                s = s.replace("<workbookPr/>", '<workbookPr codeName="ThisWorkbook"/>')
            else:
                s = s.replace("<workbookPr ", '<workbookPr codeName="ThisWorkbook" ', 1)
            data = s.encode("utf-8")
        zout.writestr(it, data)
    zout.writestr("xl/vbaProject.bin", vba_bin)
    zout.close()


def main():
    os.makedirs(DIST, exist_ok=True)
    wb = build_workbook()
    nk, nr = fill_seed(wb)
    base = os.path.join(DIST, "AVTool_Basis.xlsx")
    wb.save(base)
    mods = load_modules(wb)
    vba_bin = ovba.build_vba_project(mods)
    out = os.environ.get("AVTOOL_OUT") or os.path.join(DIST, "AVTool.xlsm")
    patch_package(base, out, vba_bin)
    print("OK %s (%d Module, %d Klauseln, %d Rechtsgrundlagen, vbaProject.bin %d Bytes)" %
          (out, len(mods), nk, nr, len(vba_bin)))


if __name__ == "__main__":
    main()
