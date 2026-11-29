#!/usr/bin/python3
"""Fuehrt ein VBA-Makro der XLSM in LibreOffice (VBA-Kompatibilitaetsmodus, headless) aus.

Aufruf: /usr/bin/python3 tests/lo_run.py <datei.xlsm> <Modul.Funktion> [ausgabedatei]
Hinweis: LibreOffice ist NICHT Microsoft Excel - der Lauf belegt die Funktionsfaehigkeit
der Geschaeftslogik, ersetzt aber keinen Test unter Excel/Windows.
"""
import os, subprocess, sys, time, tempfile, shutil
import uno
from com.sun.star.beans import PropertyValue


def pv(n, v):
    p = PropertyValue(); p.Name = n; p.Value = v; return p


def run(path, macro, save_as=None):
    port = 2002 + os.getpid() % 500
    prof = tempfile.mkdtemp(prefix="lo_prof_")
    proc = subprocess.Popen(["soffice", "--headless", "--norestore", "--nologo",
                             "-env:UserInstallation=file://" + prof,
                             "--accept=socket,host=127.0.0.1,port=%d;urp;" % port],
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        local = uno.getComponentContext()
        resolver = local.ServiceManager.createInstanceWithContext("com.sun.star.bridge.UnoUrlResolver", local)
        ctx = None
        for _ in range(120):
            try:
                ctx = resolver.resolve("uno:socket,host=127.0.0.1,port=%d;urp;StarOffice.ComponentContext" % port)
                break
            except Exception:
                time.sleep(0.5)
        if ctx is None:
            raise RuntimeError("LibreOffice nicht erreichbar")
        desktop = ctx.ServiceManager.createInstanceWithContext("com.sun.star.frame.Desktop", ctx)
        doc = desktop.loadComponentFromURL("file://" + os.path.abspath(path), "_blank", 0,
                                           (pv("MacroExecutionMode", 4),))
        sp = doc.getScriptProvider()
        script = sp.getScript("vnd.sun.star.script:VBAProject.%s?language=Basic&location=document" % macro)
        try:
            res = script.invoke((), (), ())[0]
        except Exception as e:
            res = 'UNO-FEHLER: ' + str(e)[:3000]
        if save_as:
            doc.storeToURL("file://" + os.path.abspath(save_as), (pv("FilterName", "Calc MS Excel 2007 VBA XML"),))
        doc.close(True)
        return res
    finally:
        try:
            proc.terminate(); proc.wait(timeout=20)
        except Exception:
            proc.kill()
        shutil.rmtree(prof, ignore_errors=True)


if __name__ == "__main__":
    out = run(sys.argv[1], sys.argv[2], sys.argv[4] if len(sys.argv) > 4 else None)
    text = "" if out is None else str(out)
    if len(sys.argv) > 3:
        open(sys.argv[3], "w", encoding="utf-8").write(text)
    print(text)
