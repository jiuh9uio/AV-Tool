#!/usr/bin/python3
"""Kompilierbarkeitspruefung je Modul in LibreOffice: baut je VBA-Modul eine Mini-XLSM (Modul + Ping) und ruft Ping auf.
Schlaegt die Kompilierung der Bibliothek fehl, liefert Ping nichts zurueck. (Syntaxpruefung, kein Ersatz fuer den Excel-Compiler.)"""
import os, subprocess, sys, time, tempfile, shutil, glob, zipfile
import uno
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(ROOT, "build"))
from lo_run import pv
import ovba, build_xlsm, openpyxl

def main():
    only = sys.argv[1:]
    tmp = tempfile.mkdtemp(prefix="lo_cc_")
    wb = openpyxl.Workbook(); wb.active.title = "Start"; wb.active.sheet_properties.codeName = "shStart"
    base = os.path.join(tmp, "b.xlsx"); wb.save(base)
    files = sorted(glob.glob(os.path.join(ROOT, "src", "vba", "*.bas")) + glob.glob(os.path.join(ROOT, "src", "vba", "*.cls")))
    port = 2300 + os.getpid() % 300
    prof = tempfile.mkdtemp(prefix="lo_prof_")
    proc = subprocess.Popen(["soffice", "--headless", "--norestore", "-env:UserInstallation=file://" + prof,
                             "--accept=socket,host=127.0.0.1,port=%d;urp;" % port], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    bad = 0
    try:
        local = uno.getComponentContext()
        r = local.ServiceManager.createInstanceWithContext("com.sun.star.bridge.UnoUrlResolver", local)
        for _ in range(120):
            try:
                ctx = r.resolve("uno:socket,host=127.0.0.1,port=%d;urp;StarOffice.ComponentContext" % port); break
            except Exception:
                time.sleep(0.5)
        desk = ctx.ServiceManager.createInstanceWithContext("com.sun.star.frame.Desktop", ctx)
        for f in files:
            name = os.path.splitext(os.path.basename(f))[0]
            if only and name not in only: continue
            src = open(f, encoding="utf-8").read()
            kind = "class" if f.endswith(".cls") else "std"
            if name == "ThisWorkbook":
                mods = [("ThisWorkbook", "workbook", src), ("shStart", "sheet", "Option Explicit\n")]
            else:
                mods = [("ThisWorkbook", "workbook", "Option Explicit\n"), ("shStart", "sheet", "Option Explicit\n"), (name, kind, src)]
            mods.append(("modPing", "std", "Option Explicit\nPublic Function Ping() As String\n    Ping = \"ok\"\nEnd Function\n"))
            out = os.path.join(tmp, name + ".xlsm")
            build_xlsm.patch_package(base, out, ovba.build_vba_project(mods))
            doc = desk.loadComponentFromURL("file://" + out, "_blank", 0, (pv("MacroExecutionMode", 4),))
            try:
                res = doc.getScriptProvider().getScript("vnd.sun.star.script:VBAProject.modPing.Ping?language=Basic&location=document").invoke((), (), ())[0]
            except Exception as e:
                res = "EXC " + str(e)[:200]
            doc.close(True)
            ok = (res == "ok")
            bad += 0 if ok else 1
            print(("OK    " if ok else "FEHLER") + " " + name)
    finally:
        proc.terminate(); shutil.rmtree(prof, ignore_errors=True); shutil.rmtree(tmp, ignore_errors=True)
    sys.exit(1 if bad else 0)
main()
