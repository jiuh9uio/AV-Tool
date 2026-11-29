"""Document Engine: Vertragsdokument als HTML (Live-Vorschau) und PDF (Qt), Unterschriften einbetten,
SHA-256-Pruefwert der finalen Datei, Export der Vorgangsakte.

Vorschau und PDF werden aus demselben HTML erzeugt. Interne Kalkulationsdaten sind nicht Bestandteil.
"""
import html
import os
import stat

from PySide6.QtCore import QMarginsF, QPointF, QRectF, QSizeF, Qt, QUrl
from PySide6.QtGui import (QColor, QDesktopServices, QFont, QImage, QPageLayout, QPageSize, QPainter, QPainterPath, QPdfWriter, QPen,
                           QTextDocument)

from . import agreement, audit, contract, db, paths, signature
from .util import AppError, file_stamp, fmt_date, iso_stamp, nz, safe_name, sha256_file

CSS = """
body { font-family: 'Segoe UI', 'Calibri', 'DejaVu Sans', sans-serif; font-size: 10pt; color: #111; }
p.t1 { font-size: 15pt; font-weight: bold; text-align: center; margin: 14px 0 2px 0; }
p.t2 { font-size: 11pt; font-weight: bold; margin: 12px 0 3px 0; }
p.t3 { font-size: 13pt; font-weight: bold; margin: 0 0 3px 0; }
p { margin: 0 0 5px 0; }
.firma { font-size: 16pt; font-weight: bold; }
.klein { font-size: 8pt; color: #333; }
.mitte { text-align: center; }
.entwurf { text-align: right; font-weight: bold; font-size: 9pt; color: #a02020; }
table.lv { border-collapse: collapse; width: 100%; }
table.lv td, table.lv th { border-bottom: 1px solid #888; padding: 4px 3px; font-size: 9.5pt; }
table.lv th { text-align: left; border-bottom: 2px solid #222; }
td.r, th.r { text-align: right; }
"""


def _e(s):
    return html.escape(str(s or ""))


def _para(text):
    return "".join(f"<p>{_e(z)}</p>" for z in str(text).split("\n") if z.strip())


def signature_image(sig, breite=520, hoehe=150):
    """Zeichnet eine gespeicherte Unterschrift (Strichfolgen) als Bild."""
    img = QImage(breite, hoehe, QImage.Format_ARGB32)
    img.fill(QColor(255, 255, 255, 0))
    if not sig or not sig.get("strokes"):
        return img
    w = float(sig.get("Breite") or 1) or 1.0
    h = float(sig.get("Hoehe") or 1) or 1.0
    f = min(breite / w, hoehe / h)
    p = QPainter(img)
    p.setRenderHint(QPainter.Antialiasing, True)
    pen = QPen(QColor(20, 20, 90))
    pen.setWidthF(max(1.6, 2.2 * f))
    pen.setCapStyle(Qt.RoundCap)
    pen.setJoinStyle(Qt.RoundJoin)
    p.setPen(pen)
    for stroke in sig["strokes"]:
        if not stroke:
            continue
        path = QPainterPath(QPointF(stroke[0][0] * f, stroke[0][1] * f))
        if len(stroke) == 1:
            path.lineTo(stroke[0][0] * f + 0.8, stroke[0][1] * f + 0.8)
        for x, y in stroke[1:]:
            path.lineTo(x * f, y * f)
        p.drawPath(path)
    p.end()
    return img


def _leistungsverzeichnis(text):
    zeilen = text.split("\n")
    out = ['<table class="lv" cellspacing="0">']
    for i, z in enumerate(zeilen):
        t = z.split("\t")
        while len(t) < 5:
            t.append("")
        tag = "th" if i == 0 else "td"
        fett = (i > 0 and not t[1] and t[4])
        zellen = [f"<{tag}>{'<b>' if fett else ''}{_e(t[0])}{'</b>' if fett else ''}</{tag}>"]
        for j in range(1, 5):
            zellen.append(f'<{tag} class="r">{_e(t[j])}</{tag}>')
        out.append("<tr>" + "".join(zellen) + "</tr>")
    out.append("</table>")
    return "".join(out)


def render_html(cid, final=False, vorschau_vid=None):
    """HTML des Vertrags. cid = gespeicherte Version; cid = 0 und vorschau_vid gesetzt = Live-Vorschau.
    Rueckgabe: (html, bilder) - bilder: dict name -> QImage (Unterschriften)."""
    bilder = {}
    if cid:
        c = contract.get_contract(cid)
        vid = c["VorgangID"]
        klauseln = contract.stored_clauses(cid)
        version = int(c["Version"])
        art = c["Art"]
    else:
        c = {"SigKundeName": "", "SigFirmaName": "", "SigKundeAm": "", "SigFirmaAm": "", "TextHash": ""}
        vid = vorschau_vid
        klauseln = contract.generate_virtual(vid)
        version = 0
        art = "Vertrag"
    v = agreement.get_vorgang(vid)
    typ = nz(v.get("Vertragstyp"), "Veranstaltungsvertrag")
    kontakt = " | ".join(x for x in [db.cfg("FIRMA_ANSCHRIFT"), ("Tel. " + db.cfg("FIRMA_TELEFON")) if db.cfg("FIRMA_TELEFON") else "",
                                      db.cfg("FIRMA_EMAIL")] if x)
    logo = db.cfg("FIRMA_LOGO")
    h = [f"<html><head><style>{CSS}</style></head><body>"]
    h.append('<table width="100%"><tr><td>')
    h.append(f'<div class="firma">{_e(nz(db.cfg("FIRMA_NAME"), "[Firmenname]"))}</div><div class="klein">{_e(kontakt)}</div></td>')
    if logo and os.path.exists(logo):
        img = QImage(logo)
        if not img.isNull():
            bilder["logo"] = img.scaledToHeight(64, Qt.SmoothTransformation)
            h.append('<td align="right"><img src="logo"/></td>')
    h.append("</tr></table><hr/>")
    if not final:
        h.append('<div class="entwurf">' + ("LIVE-VORSCHAU - nicht gespeichert" if not cid else f"ENTWURF - nicht unterzeichnet - Version {version}") + "</div>")

    if art == "Nachtrag":
        zeilen = contract.contract_text(cid).split("\n")
        h.append(f'<p class="t1">{_e(zeilen[0])}</p>')
        for z in zeilen[1:]:
            if z.strip():
                fett = z[:1].isdigit() and ". Die Regelung" in z[:20]
                h.append(f"<p>{'<b>' if fett else ''}{_e(z)}{'</b>' if fett else ''}</p>")
    else:
        h.append(f'<p class="t1">{_e(typ.upper())}</p>')
        h.append(f'<p class="mitte klein">Vorgangsnummer {_e(vid)}' + (f" - Version {version}" if cid else "") + "</p>")
        for k in klauseln:
            if k["KlauselKey"] != "ANLAGE_1":
                h.append(f'<p class="t2">§ {int(k["Nr"])}&nbsp;&nbsp;{_e(k["Titel"])}</p>{_para(k["Text"])}')

    # Unterschriftsblock
    ort = nz(db.cfg("FIRMA_ANSCHRIFT").split(" ")[-1] if db.cfg("FIRMA_ANSCHRIFT") else "", "Ort")
    h.append(f'<p>&nbsp;</p><p>{_e(ort)}, den {fmt_date(__import__("datetime").date.today()) if final else "____________"}</p>')
    zk = zf = "<p>&nbsp;</p><p>&nbsp;</p><p>&nbsp;</p>"
    if final and cid:
        for rolle, name in (("KUNDE", "sig_kunde"), ("FIRMA", "sig_firma")):
            sig = signature.get_signature(cid, rolle)
            if sig:
                bilder[name] = signature_image(sig, 520, 150)
        if "sig_kunde" in bilder:
            zk = '<img src="sig_kunde" width="230" height="66"/>'
        if "sig_firma" in bilder:
            zf = '<img src="sig_firma" width="230" height="66"/>'
    h.append('<table width="100%" cellspacing="0"><tr>'
             f'<td width="46%" style="border-bottom:1px solid #000">{zk}</td><td width="8%"></td>'
             f'<td width="46%" style="border-bottom:1px solid #000">{zf}</td></tr>'
             f'<tr><td class="klein">Auftraggeber: {_e(c["SigKundeName"])}</td><td></td>'
             f'<td class="klein">Auftragnehmer: {_e(c["SigFirmaName"])}</td></tr></table>')
    if final and cid:
        h.append('<p class="klein"><br/>Signaturprotokoll: Vertragsversion ' + str(version) + f' ({_e(art)}) zu Vorgang {_e(vid)}. '
                 'Der Auftraggeber hat den Vertragsinhalt vor Unterzeichnung ausdrücklich bestätigt. '
                 f'Unterzeichnet auf einem elektronischen Eingabegerät: Auftraggeber {_e(c["SigKundeName"])} am {_e(c["SigKundeAm"])}; '
                 f'Auftragnehmer {_e(c["SigFirmaName"])} am {_e(c["SigFirmaAm"])}. '
                 'Es handelt sich um einfache elektronische Signaturen; sie sind keine qualifizierten elektronischen Signaturen und ersetzen '
                 f'nicht die gesetzliche Schriftform. Prüfwert des Vertragstextes (SHA-256): {_e(c["TextHash"])}</p>')

    if art != "Nachtrag":
        for k in klauseln:
            if k["KlauselKey"] == "ANLAGE_1":
                h.append('<div style="page-break-before: always"></div>')
                h.append(f'<p class="t3">Anlage 1 - Leistungsverzeichnis</p><p class="klein">zum {_e(typ)}, Vorgangsnummer {_e(vid)}'
                         + (f", Version {version}" if cid else "") + "</p>")
                h.append(_leistungsverzeichnis(k["Text"]))
    h.append("</body></html>")
    return "".join(h), bilder


def _fusszeile():
    z1 = " | ".join(x for x in [db.cfg("FIRMA_NAME"), db.cfg("FIRMA_ANSCHRIFT")] if x)
    z2 = " | ".join(x for x in [db.cfg("FIRMA_REGISTER"), db.cfg("FIRMA_UST_ID")] if x)
    return [x for x in [z1, z2, db.cfg("FIRMA_BANK")] if x]


def write_pdf(pfad, html_text, bilder, kopf=""):
    """Schreibt HTML als A4-PDF mit Kopfzeile, Firmenfusszeile und Seitenzahlen."""
    writer = QPdfWriter(pfad)
    writer.setPageSize(QPageSize(QPageSize.A4))
    writer.setPageMargins(QMarginsF(22, 18, 16, 16), QPageLayout.Millimeter)
    writer.setResolution(150)
    writer.setTitle(kopf)
    painter = QPainter(writer)
    seite = QRectF(0, 0, writer.width(), writer.height())
    fuss = _fusszeile()
    fuss_h = (len(fuss) + 1) * 15 + 14
    doc = QTextDocument()
    doc.documentLayout().setPaintDevice(writer)
    doc.setDefaultFont(QFont("Segoe UI", 10))
    for name, img in bilder.items():
        doc.addResource(QTextDocument.ImageResource, QUrl(name), img)
    doc.setHtml(html_text)
    inhalt_h = seite.height() - fuss_h - 26
    doc.setPageSize(QSizeF(seite.width(), inhalt_h))
    n = doc.pageCount()
    klein = QFont("Segoe UI", 7)
    for i in range(n):
        if i > 0:
            writer.newPage()
        painter.save()
        painter.translate(0, 26 - i * inhalt_h)
        doc.drawContents(painter, QRectF(0, i * inhalt_h, seite.width(), inhalt_h))
        painter.restore()
        painter.setFont(klein)
        painter.setPen(QColor(70, 70, 70))
        painter.drawText(QRectF(0, 0, seite.width(), 20), Qt.AlignRight | Qt.AlignTop, kopf)
        y = seite.height() - fuss_h + 10
        painter.drawLine(QPointF(0, y - 4), QPointF(seite.width(), y - 4))
        for z in fuss:
            painter.drawText(QRectF(0, y, seite.width(), 15), Qt.AlignHCenter | Qt.AlignTop, z)
            y += 15
        painter.drawText(QRectF(0, y, seite.width(), 15), Qt.AlignRight | Qt.AlignTop, f"Seite {i + 1} von {n}")
    painter.end()
    return n


def _pdf_name(c, final):
    if final:
        bereich = "Vertragsnachträge" if c["Art"] == "Nachtrag" else "Unterzeichnete Verträge"
    else:
        bereich = "Vertragsentwürfe"
    name = "%s_%s_v%d%s.pdf" % (safe_name(c["VorgangID"]), "Nachtrag" if c["Art"] == "Nachtrag" else "Vertrag", int(c["Version"]),
                                "_unterzeichnet" if final else "_Entwurf_" + file_stamp())
    return os.path.join(paths.vorgangs_ordner(c["VorgangID"], bereich), name)


def export_pdf(cid, final=False):
    """Exportiert die Version als PDF. Rueckgabe: Dateipfad."""
    c = contract.get_contract(cid)
    pfad = _pdf_name(c, final)
    if final and os.path.exists(pfad):
        raise AppError("Das unterzeichnete Dokument existiert bereits und wird nicht überschrieben: " + pfad)
    html_text, bilder = render_html(cid, final)
    try:
        write_pdf(pfad, html_text, bilder, "Vorgang %s - Version %d%s" % (c["VorgangID"], int(c["Version"]), "" if final else " - ENTWURF"))
    except OSError as e:
        raise AppError("PDF-Export fehlgeschlagen: " + str(e))
    audit.log_event("PDF_EXPORT", "Vertrag", cid, pfad)
    return pfad


def finalize_signed(cid):
    """Finalisiert eine unterzeichnete Version: finale PDF mit Unterschriften, SHA-256, Sperre. Rueckgabe: Pfad."""
    contract.assert_editable(cid)
    c = contract.get_contract(cid)
    if c["Status"] not in ("Freigegeben", "Versendet"):
        raise AppError("Nur freigegebene Vertragsversionen können unterzeichnet werden.")
    if c["Bestaetigt"] != 1:
        raise AppError("Die ausdrückliche Bestätigung des Vertragsinhalts fehlt.")
    if not c["SigKundeAm"] or not c["SigFirmaAm"]:
        raise AppError("Es fehlen Unterschriften (Auftraggeber und Unternehmensvertreter erforderlich).")
    pfad = export_pdf(cid, True)
    h = sha256_file(pfad)
    if len(h) != 64:
        raise AppError("Der Prüfwert der PDF-Datei konnte nicht berechnet werden.")
    contract.mark_signed(cid, pfad, h)
    try:
        with open(pfad + ".sha256.txt", "w", encoding="utf-8") as f:
            f.write("%s  %s\n" % (h, os.path.basename(pfad)))
            f.write("Erstellt: %s | Vorgang %s | Version %d\n" % (iso_stamp(), c["VorgangID"], int(c["Version"])))
        os.chmod(pfad, stat.S_IREAD | stat.S_IRGRP | stat.S_IROTH)
    except OSError:
        pass
    return pfad


def export_akte(vid):
    """Exportiert die Vorgangsakte (Journal) als Textdatei in den Ordner Absprachen."""
    pfad = os.path.join(paths.vorgangs_ordner(vid, "Absprachen"), "%s_Akte_%s.txt" % (safe_name(vid), file_stamp()))
    with open(pfad, "w", encoding="utf-8") as f:
        f.write("Vorgangsakte %s - exportiert %s\n" % (vid, iso_stamp()))
        for j in db.find("tblJournal", VorgangID=vid):
            f.write("-" * 70 + "\n")
            f.write("%s | %s | %s%s\n" % (j["Zeit"], j["Typ"], j["Benutzer"], " | VERTRAGSRELEVANT" if j["Vertragsrelevant"] == 1 else ""))
            f.write(j["Betreff"] + "\n" + j["Inhalt"] + "\n")
    return pfad


def open_file(pfad):
    if not pfad or not os.path.exists(pfad):
        raise AppError("Datei nicht gefunden: " + str(pfad))
    QDesktopServices.openUrl(QUrl.fromLocalFile(pfad))
