#!/usr/bin/python3
"""Grenzt in LibreOffice nicht kompilierbare Prozeduren eines Moduls ein. Aufruf: lo_bisect.py modName [modName ...]"""
import os, subprocess, sys, time, tempfile, shutil, re
import uno
HERE = os.path.dirname(os.path.abspath(__file__)); ROOT = os.path.dirname(HERE)
sys.path.insert(0, HERE); sys.path.insert(0, os.path.join(ROOT, "build"))
from lo_run import pv
import ovba, build_xlsm, openpyxl
PING = ("modPing", "std", "Option Explicit\nPublic Function Ping() As String\n    Ping = \"ok\"\nEnd Function\n")

def split(src):
    lines = src.split("\n"); head = []; procs = []; cur = None
    for ln in lines:
        if cur is None and re.match(r"\s*(Public |Private )?(Sub|Function|Property Get|Property Let) ", ln):
            cur = [ln]
        elif cur is not None:
            cur.append(ln)
            if re.match(r"\s*End (Sub|Function|Property)\s*$", ln):
                procs.append("\n".join(cur)); cur = None
        else:
            head.append(ln)
    return "\n".join(head), procs

def main():
    tmp = tempfile.mkdtemp(prefix="lo_bi_")
    wb = openpyxl.Workbook(); wb.active.title = "Start"; wb.active.sheet_properties.codeName = "shStart"
    base = os.path.join(tmp, "b.xlsx"); wb.save(base)
    port = 2900 + os.getpid() % 90; prof = tempfile.mkdtemp(prefix="lo_prof_")
    proc = subprocess.Popen(["soffice", "--headless", "--norestore", "-env:UserInstallation=file://" + prof,
                             "--accept=socket,host=127.0.0.1,port=%d;urp;" % port], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        local = uno.getComponentContext()
        r = local.ServiceManager.createInstanceWithContext("com.sun.star.bridge.UnoUrlResolver", local)
        for _ in range(120):
            try: ctx = r.resolve("uno:socket,host=127.0.0.1,port=%d;urp;StarOffice.ComponentContext" % port); break
            except Exception: time.sleep(0.5)
        desk = ctx.ServiceManager.createInstanceWithContext("com.sun.star.frame.Desktop", ctx)
        n = [0]
        def ok(name, kind, src):
            n[0] += 1
            out = os.path.join(tmp, "t%d.xlsm" % n[0])
            mods = [("ThisWorkbook", "workbook", "Option Explicit\n"), ("shStart", "sheet", "Option Explicit\n"), (name, kind, src), PING]
            build_xlsm.patch_package(base, out, ovba.build_vba_project(mods))
            doc = desk.loadComponentFromURL("file://" + out, "_blank", 0, (pv("MacroExecutionMode", 4),))
            try: res = doc.getScriptProvider().getScript("vnd.sun.star.script:VBAProject.modPing.Ping?language=Basic&location=document").invoke((), (), ())[0]
            except Exception: res = None
            doc.close(True); os.remove(out)
            return res == "ok"
        for name in sys.argv[1:]:
            f = os.path.join(ROOT, "src", "vba", name + (".cls" if name.startswith("cls") else ".bas"))
            kind = "class" if f.endswith(".cls") else "std"
            head, procs = split(open(f, encoding="utf-8").read())
            if not ok(name, kind, head): print(name, ": Deklarationsteil fehlerhaft"); continue
            for p in procs:
                if not ok(name, kind, head + "\n" + p):
                    title = p.split("\n")[0][:70]
                    body = p.split("\n")
                    # Zeilenweise eingrenzen: Zeilen einzeln entfernen
                    cand = [i for i in range(1, len(body) - 1) if ok(name, kind, head + "\n" + "\n".join(body[:i] + body[i+1:]))]
                    print(name, "|", title, "| verdaechtige Zeilen:")
                    for i in cand[:6]: print("     ", body[i].strip()[:150])
    finally:
        proc.terminate(); shutil.rmtree(prof, ignore_errors=True); shutil.rmtree(tmp, ignore_errors=True)
main()
