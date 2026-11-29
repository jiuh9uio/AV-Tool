#!/usr/bin/python3
"""Diagnose: ruft einzelne VBA-Funktionen mit Argumenten in LibreOffice auf. Aufruf: lo_probe.py datei 'Modul.Funktion' arg1 arg2 ..."""
import os, subprocess, sys, time, tempfile, shutil, json
import uno
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lo_run import pv

def main():
    path = sys.argv[1]
    calls = json.loads(sys.argv[2])
    port = 2600 + os.getpid() % 300
    prof = tempfile.mkdtemp(prefix="lo_prof_")
    proc = subprocess.Popen(["soffice", "--headless", "--norestore", "-env:UserInstallation=file://" + prof,
                             "--accept=socket,host=127.0.0.1,port=%d;urp;" % port], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        local = uno.getComponentContext()
        r = local.ServiceManager.createInstanceWithContext("com.sun.star.bridge.UnoUrlResolver", local)
        for _ in range(120):
            try:
                ctx = r.resolve("uno:socket,host=127.0.0.1,port=%d;urp;StarOffice.ComponentContext" % port); break
            except Exception:
                time.sleep(0.5)
        desk = ctx.ServiceManager.createInstanceWithContext("com.sun.star.frame.Desktop", ctx)
        doc = desk.loadComponentFromURL("file://" + os.path.abspath(path), "_blank", 0, (pv("MacroExecutionMode", 4),))
        sp = doc.getScriptProvider()
        for name, args in calls:
            try:
                s = sp.getScript("vnd.sun.star.script:VBAProject.%s?language=Basic&location=document" % name)
                print(name, "=>", repr(s.invoke(tuple(args), (), ())[0])[:1500])
            except Exception as e:
                print(name, "FEHLER", str(e)[:600])
        doc.close(True)
    finally:
        proc.terminate()
        shutil.rmtree(prof, ignore_errors=True)
main()
