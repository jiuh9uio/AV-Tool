"""E-Mail-Anbindung mit lokaler Warteschlange (tblVersand).

Versandwege: SMTP (smtplib; Port 465 = SSL/TLS, sonst STARTTLS; Benutzer/Passwort) und OUTLOOK (lokal installiertes
klassisches Outlook ueber COM; nur unter Windows mit pywin32).
NICHT implementiert: OAuth 2.0 fuer SMTP. Passwoerter liegen ausschliesslich im Schluesselspeicher des
Betriebssystems (keyring; unter Windows: Anmeldeinformationsverwaltung), nie in der Datenbank.
"""
import datetime
import mimetypes
import os
import smtplib
import ssl
from email.message import EmailMessage

from . import audit, db
from .util import AppError, fmt_date, fmt_euro, in_list, iso_stamp, nz

CRED_SERVICE = "AVTool-SMTP"


def _keyring():
    try:
        import keyring
        return keyring
    except Exception:
        return None


def set_smtp_password(pw):
    kr = _keyring()
    if kr is None:
        raise AppError("Der Schlüsselspeicher des Betriebssystems ist nicht verfügbar (Modul keyring fehlt).")
    try:
        kr.set_password(CRED_SERVICE, db.cfg("SMTP_BENUTZER"), pw)
    except Exception as e:
        raise AppError("Das Passwort konnte nicht gespeichert werden: %s" % e)
    audit.log_event("SMTP_PASSWORT_GESETZT", "System", db.cfg("SMTP_BENUTZER"))


def _get_password():
    kr = _keyring()
    if kr is None:
        return ""
    try:
        return kr.get_password(CRED_SERVICE, db.cfg("SMTP_BENUTZER")) or ""
    except Exception:
        return ""


def has_smtp_password():
    return bool(_get_password())


def render_template(schluessel, vid, cid, als_betreff):
    from . import agreement, contract
    tpl = db.get("tblVorlagen", schluessel)
    if tpl is None:
        raise AppError("E-Mail-Vorlage nicht gefunden: " + schluessel)
    t = tpl["Betreff" if als_betreff else "Text"]
    ctx = contract.build_context(vid)
    k = agreement.kunde_of(vid)
    v = agreement.get_vorgang(vid)
    ctx["P_ANREDE"] = agreement.anrede(k)
    ctx["P_FIRMA_BANK"] = db.cfg("FIRMA_BANK")
    ctx["P_VERSION"] = ""
    ctx["P_PDF_HASH"] = ""
    ctx["P_DATUM"] = fmt_date(v["Datum"])
    if cid and cid > 0:
        c = contract.get_contract(cid)
        ctx["P_VERSION"] = str(int(c["Version"]))
        ctx["P_PDF_HASH"] = nz(c["PdfHash"], "(noch nicht abgeschlossen)")
    anz = ""
    if ctx["ANZAHLUNG_BETRAG_NUM"] > 0:
        anz = ("Bitte überweisen Sie die vereinbarte Anzahlung von %s bis zum %s unter Angabe der Vorgangsnummer %s.\n\n"
               % (fmt_euro(ctx["ANZAHLUNG_BETRAG_NUM"]), fmt_date(v["AnzahlungFaellig"]), vid))
    ctx["P_ANZAHLUNG_TEXT"] = anz
    ctx["P_ANZAHLUNG_BETRAG"] = fmt_euro(ctx["ANZAHLUNG_BETRAG_NUM"])
    return contract.fill_text(t, ctx)


def enqueue(vid, cid, an, kopie, betreff, text, anhang):
    """Stellt eine E-Mail in die lokale Warteschlange. Rueckgabe: ID des Versandauftrags."""
    if "@" not in nz(an):
        raise AppError("Keine gültige Empfängeradresse hinterlegt.")
    mid = db.insert("tblVersand", dict(VorgangID=vid, VertragID=cid or 0, An=an, Kopie=kopie, Betreff=betreff, Text=text, Anhang=anhang,
                                       Status="WARTEND", ErstelltAm=iso_stamp(), Versuche=0, Weg=db.cfg("MAIL_WEG")))
    audit.log_event("VERSAND_EINGEREIHT", "Vertrag", int(cid or 0), "%s | %s" % (an, betreff))
    return mid


def _message(row):
    m = EmailMessage()
    m["From"] = db.cfg("MAIL_ABSENDER") or db.cfg("SMTP_BENUTZER")
    m["To"] = row["An"]
    if row["Kopie"]:
        m["Bcc"] = row["Kopie"]
    m["Subject"] = row["Betreff"]
    m.set_content(row["Text"])
    if row["Anhang"]:
        ctype = mimetypes.guess_type(row["Anhang"])[0] or "application/octet-stream"
        haupt, sub = ctype.split("/", 1)
        with open(row["Anhang"], "rb") as f:
            m.add_attachment(f.read(), maintype=haupt, subtype=sub, filename=os.path.basename(row["Anhang"]))
    return m


def _send_smtp(row):
    host = db.cfg("SMTP_HOST")
    if not host:
        return "SMTP-Server ist nicht konfiguriert."
    pw = _get_password()
    if not pw:
        return "Kein SMTP-Passwort im Schlüsselspeicher des Betriebssystems hinterlegt (Einstellungen > E-Mail)."
    port = int(db.cfgn("SMTP_PORT")) or 465
    try:
        msg = _message(row)
        ctx = ssl.create_default_context()
        if port == 465:
            with smtplib.SMTP_SSL(host, port, timeout=30, context=ctx) as s:
                s.login(db.cfg("SMTP_BENUTZER"), pw)
                s.send_message(msg)
        else:
            with smtplib.SMTP(host, port, timeout=30) as s:
                s.starttls(context=ctx)
                s.login(db.cfg("SMTP_BENUTZER"), pw)
                s.send_message(msg)
        return ""
    except Exception as e:
        return "SMTP: %s (Internetverbindung, Serverdaten und Passwort prüfen)" % e


def _send_outlook(row):
    try:
        import win32com.client
    except Exception:
        return "Outlook-Anbindung auf diesem System nicht verfügbar"
    try:
        ol = win32com.client.Dispatch("Outlook.Application")
        m = ol.CreateItem(0)
        m.To = row["An"]
        if row["Kopie"]:
            m.BCC = row["Kopie"]
        m.Subject = row["Betreff"]
        m.Body = row["Text"].replace("\n", "\r\n")
        if row["Anhang"]:
            m.Attachments.Add(os.path.abspath(row["Anhang"]))
        m.Send()
        return ""
    except Exception as e:
        return "Outlook: %s" % e


def _transport(row):
    """Uebergibt die E-Mail an den konfigurierten Versandweg. Rueckgabe: Fehlertext ('' = Erfolg)."""
    if db.cfg("MAIL_WEG").upper() == "SMTP":
        return _send_smtp(row)
    return _send_outlook(row)


def _mark_versendet(cid):
    from . import agreement
    c = db.get("tblVertraege", cid)
    if c and c["Status"] == "Freigegeben":
        db.update("tblVertraege", cid, {"Status": "Versendet"})
        agreement.set_status(c["VorgangID"], "Versendet")


def _write_protokoll(row):
    from . import paths
    try:
        pfad = os.path.join(paths.bereichs_ordner("Versandprotokolle"), "Versand_%s.log" % datetime.date.today().strftime("%Y-%m"))
        with open(pfad, "a", encoding="utf-8") as f:
            f.write("\t".join([iso_stamp(), row["VorgangID"], row["Status"], row["An"], row["Betreff"], row["Anhang"], row["Fehler"]]) + "\n")
    except Exception:
        pass


def send_one(mid):
    """Sendet einen Auftrag. True bei erfolgreicher Uebergabe an Outlook bzw. den SMTP-Server.

    'GESENDET' dokumentiert die Uebergabe, nicht den Zugang beim Empfaenger.
    """
    from . import agreement
    row = db.get("tblVersand", mid)
    if row is None:
        return False
    if row["Status"] == "GESENDET":
        return True
    weg = db.cfg("MAIL_WEG").upper()
    db.update("tblVersand", mid, {"Versuche": row["Versuche"] + 1, "Weg": weg})
    fehler = ""
    if row["Anhang"] and not os.path.isfile(row["Anhang"]):
        fehler = "Anhang nicht gefunden: " + row["Anhang"]
    if not fehler:
        try:
            fehler = _transport(row) or ""
        except Exception as e:
            fehler = str(e) or "Unbekannter Fehler"
    if not fehler:
        db.update("tblVersand", mid, {"Status": "GESENDET", "GesendetAm": iso_stamp(), "Fehler": ""})
        agreement.add_journal(row["VorgangID"], "E-Mail", "Versendet: " + row["Betreff"],
                              "An: %s\nWeg: %s\nAnhang: %s" % (row["An"], weg, row["Anhang"]), 0)
        if int(row["VertragID"]) > 0:
            _mark_versendet(int(row["VertragID"]))
    else:
        db.update("tblVersand", mid, {"Status": "FEHLER", "Fehler": fehler[:500]})
        audit.log_event("VERSAND_FEHLER", "Versand", mid, fehler)
    _write_protokoll(db.get("tblVersand", mid))
    return not fehler


def send_queued():
    """Sendet alle wartenden und fehlgeschlagenen Auftraege erneut. Rueckgabe: Zusammenfassung."""
    ok = fehl = 0
    for r in db.all_rows("tblVersand", order="ID"):
        if in_list(r["Status"], "WARTEND|FEHLER"):
            if send_one(r["ID"]):
                ok += 1
            else:
                fehl += 1
    return "%d gesendet, %d fehlgeschlagen (verbleiben in der Warteschlange)." % (ok, fehl)


def queue_count():
    return sum(1 for r in db.all_rows("tblVersand") if in_list(r["Status"], "WARTEND|FEHLER"))
