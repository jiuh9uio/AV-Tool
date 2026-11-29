"""Kernprozess B2C, Versionierung/Nachtrag, Unveraenderlichkeit unterzeichneter Versionen."""
import sqlite3

import pytest

from avtool import adversarial, agreement, catalog, contract, db, legalcheck, security, signature, util
from avtool.util import AppError

from conftest import STROKES, clause_row, has_attack, heute, make_kunde, make_vorgang, set_firma


def _b2c_hochzeit():
    set_firma()
    kid = make_kunde("B2C")
    vid = make_vorgang(kid, "Hochzeit", 80, 200)
    catalog.add_position(vid, 1)       # Raummiete Saal 600
    catalog.add_position(vid, 14)      # 4-Gang-Menue 52 x 80
    catalog.add_position(vid, 20)      # Getraenke 7h 38 x 80
    return kid, vid


def _abschliessen(vid, pdf="", pdf_hash=""):
    cid = contract.create_draft(vid)
    legalcheck.run(cid)
    contract.approve(cid, "Testfreigabe durch Geschäftsführung dokumentiert")
    contract.set_bestaetigt(cid, True)
    signature.save_signature(cid, "KUNDE", "Erika Mustermann", STROKES, 300, 100)
    signature.save_signature(cid, "FIRMA", "Anna Test", STROKES, 300, 100)
    contract.mark_signed(cid, pdf, pdf_hash)
    return cid


def test_vorgang_anlegen():
    kid, vid = _b2c_hochzeit()
    assert kid > 0 and vid.startswith("V-")
    assert agreement.get_vorgang(vid)["Vertragstyp"] == "Vertrag über eine Hochzeitsfeier"
    assert db.get("tblKunden", kid)["PLZ"] == "01067"


def test_summen_und_regeln():
    _, vid = _b2c_hochzeit()
    t = catalog.totals(vid)
    assert t["Netto"] == pytest.approx(600 + 52 * 80 + 38 * 80)
    assert t["USt"] == pytest.approx(114 + 291.2 + 577.6)
    assert t["Brutto"] == pytest.approx(7800 + 982.8)
    with pytest.raises(AppError):
        catalog.add_position(vid, 19)                      # Ausschlussregel: zweite Getraenkepauschale
    assert "Kombinationsregel" not in catalog.add_position(vid, 23)
    catalog.remove_position(catalog.positions(vid)[-1]["ID"])
    catalog.add_position(vid, 7)
    assert agreement.get_vorgang(vid)["Mindestumsatz"] == pytest.approx(2500)
    assert len(catalog.positions(vid)) == 3


def test_live_vorschau():
    _, vid = _b2c_hochzeit()
    catalog.add_position(vid, 7)
    txt = contract.virtual_text(vid)
    assert "Erika Mustermann" in txt and "Testhotel Elbblick GmbH" in txt
    assert "{{" not in txt
    assert contract.FEHLT not in txt
    assert "Deckungsbeitrag" not in txt and "Selbstkosten" not in txt and "Wareneinsatz" not in txt
    assert "8.782,80 € inkl. USt" in txt
    assert "Gerichtsstand ist" not in txt
    assert "vertreten durch  (" not in txt
    assert "Mustermann, Hauptstraße 1, 01067 Dresden (nachfolgend" in txt
    assert "80 Personen" in txt and "80.0" not in txt and "70.0" not in txt


def test_entwurf_pruefung_freigabe_abschluss():
    _, vid = _b2c_hochzeit()
    catalog.add_position(vid, 7)
    cid = contract.create_draft(vid)
    assert cid > 0
    assert contract.create_draft(vid) == cid
    assert len(contract.get_contract(cid)["TextHash"]) == 64
    with pytest.raises(AppError):
        contract.approve(cid, "")                          # ohne Pruefung
    w = legalcheck.run(cid)
    assert legalcheck.rank(w) < 4, legalcheck.report(cid, "VALIDIERUNG")
    assert legalcheck.clause_level(cid, 1) == "GRAU"
    assert contract.get_contract(cid)["Status"] == "Geprüft"
    n = adversarial.run(cid)
    assert n >= 1
    assert has_attack(cid, "elektronische Unterschrift")
    with pytest.raises(AppError):
        contract.mark_signed(cid, "x.pdf", "abc")          # ohne Freigabe
    contract.approve(cid, "Testfreigabe durch Geschäftsführung dokumentiert")
    assert contract.get_contract(cid)["Status"] == "Freigegeben"
    with pytest.raises(AppError):
        contract.mark_signed(cid, "x.pdf", "abc")          # ohne Bestaetigung/Unterschriften
    contract.set_bestaetigt(cid, True)
    signature.save_signature(cid, "KUNDE", "Erika Mustermann", STROKES, 300, 100)
    signature.save_signature(cid, "KUNDE", "Erika Mustermann", STROKES, 300, 100)   # Wiederholen ersetzt
    assert len(db.find("tblSignaturen", VertragID=cid)) == 1
    signature.save_signature(cid, "FIRMA", "Anna Test", STROKES, 300, 100)
    sig = signature.get_signature(cid, "KUNDE")
    assert sig["Name"] == "Erika Mustermann" and len(sig["strokes"]) == 2 and sig["strokes"][0][1] == (50.0, 40.0)
    contract.mark_signed(cid, "", "")
    assert contract.is_locked(cid)
    assert agreement.get_vorgang(vid)["Status"] == "Unterzeichnet"
    with pytest.raises(AppError):
        legalcheck.run(cid)
    with pytest.raises(AppError):
        contract.set_bestaetigt(cid, True)
    with pytest.raises(AppError):
        signature.save_signature(cid, "KUNDE", "Test", STROKES, 100, 50)
    assert "unverändert" in contract.verify_integrity(cid)
    assert len(agreement.kpi_list("ANZAHLUNG_OFFEN")) == 1
    assert db.all_rows("tblZahlungen")[0]["Betrag"] == pytest.approx(2634.84)


def test_gesperrte_version_ist_in_der_datenbank_unveraenderlich():
    _, vid = _b2c_hochzeit()
    cid = _abschliessen(vid)
    row = clause_row(cid, "HAFTUNG")
    with pytest.raises(AppError):
        db.update("tblVertragsklauseln", row["ID"], {"Text": "manipuliert"})
    with pytest.raises(sqlite3.IntegrityError):
        db.con().execute("UPDATE tblVertragsklauseln SET Text = 'manipuliert' WHERE VertragID = ?", (cid,))
    with pytest.raises(AppError):
        db.delete("tblVertragsklauseln", row["ID"])
    with pytest.raises(AppError):
        db.update("tblVertraege", cid, {"Gesperrt": 0})
    with pytest.raises(AppError):
        db.delete("tblVertraege", cid)
    with pytest.raises(sqlite3.IntegrityError):
        db.insert("tblVertragsklauseln", dict(VertragID=cid, Nr=99, KlauselKey="X", Titel="X", Text="X"))
    with pytest.raises(sqlite3.IntegrityError):
        db.con().execute("DELETE FROM tblSignaturen WHERE VertragID = ?", (cid,))
    assert clause_row(cid, "HAFTUNG")["Text"] == row["Text"]
    assert "unverändert" in contract.verify_integrity(cid)


def test_integritaet_der_pdf_datei(tmp_path):
    _, vid = _b2c_hochzeit()
    pdf = tmp_path / "vertrag.pdf"
    pdf.write_bytes(b"%PDF-1.4 Testinhalt")
    cid = _abschliessen(vid, str(pdf), util.sha256_file(str(pdf)))
    s = contract.verify_integrity(cid)
    assert "PDF-Datei: unverändert" in s and "ACHTUNG" not in s
    pdf.write_bytes(b"%PDF-1.4 veraendert")
    assert "ACHTUNG: Die PDF-Datei wurde nach Vertragsabschluss verändert" in contract.verify_integrity(cid)
    pdf.unlink()
    assert "PDF-Datei nicht gefunden" in contract.verify_integrity(cid)


def test_nachtrag_statt_ueberschreiben():
    set_firma()
    kid = make_kunde("B2B", 1)
    vid = make_vorgang(kid, "Firmenveranstaltung", 60, 90)
    catalog.add_position(vid, 11)
    cid = contract.create_draft(vid)
    legalcheck.run(cid)
    contract.approve(cid, "Freigabe für Test dokumentiert")
    contract.set_bestaetigt(cid, True)
    signature.save_signature(cid, "KUNDE", "Max Beispiel", STROKES, 300, 100)
    signature.save_signature(cid, "FIRMA", "Anna Test", STROKES, 300, 100)
    contract.mark_signed(cid, "", "")
    alt = contract.contract_text(cid)
    with pytest.raises(AppError):
        contract.create_draft(vid)                         # ohne Aenderung kein Nachtrag
    v = agreement.get_vorgang(vid)
    v.update(Personen=75, MindestPersonen=65)
    assert len(agreement.save_vorgang(v)) == 2
    catalog.sync_personen(vid, 75)
    assert "Leistungsverzeichnis" in contract.change_impact_text(vid)
    cid2 = contract.create_draft(vid)
    assert cid2 != cid
    c2 = contract.get_contract(cid2)
    assert c2["Art"] == "Nachtrag" and c2["Version"] == 2
    assert contract.contract_text(cid) == alt
    txt = contract.contract_text(cid2)
    assert "NACHTRAG" in txt and "Im Übrigen bleibt der Vertrag unverändert" in txt
    assert "wird wie folgt neu gefasst" in txt
    assert "GEÄNDERT" in contract.diff_as_text(contract.diff_versions(cid, cid2))
    assert contract.is_locked(cid) and not contract.is_locked(cid2)
    assert any(j["Typ"] == "Änderung" and j["Vertragsrelevant"] == 1 for j in db.find("tblJournal", VorgangID=vid))


def test_klausel_neue_version_statt_ueberschreiben():
    alt = db.find("tblKlauseln", KlauselKey="HAUSRECHT")[0]
    d = dict(alt)
    d["Text"] = alt["Text"] + "\n(9) Testabsatz."
    nid = contract.new_clause_version(d)
    rows = db.find("tblKlauseln", order="Version", KlauselKey="HAUSRECHT")
    assert len(rows) == 2 and rows[0]["Aktiv"] == 0 and rows[0]["Text"] == alt["Text"]
    assert rows[1]["ID"] == nid and rows[1]["Version"] == 2 and rows[1]["Aktiv"] == 1
    security.set_session("Testlauf", "MA")
    with pytest.raises(AppError):
        contract.new_clause_version(d)


def test_bedingungsauswertung():
    ctx = {"KUNDENTYP": "B2B", "KAUFMANN": 1, "MINDESTUMSATZ": 2500.0, "EXKLUSIV": 0}
    assert contract.eval_cond("", ctx)
    assert contract.eval_cond("KUNDENTYP=B2B|OEFF;KAUFMANN=1", ctx)
    assert not contract.eval_cond("KUNDENTYP=B2C", ctx)
    assert contract.eval_cond("MINDESTUMSATZ>0;EXKLUSIV=0", ctx)
    assert not contract.eval_cond("MINDESTUMSATZ<=0", ctx)
    assert contract.eval_cond("KUNDENTYP<>B2C", ctx)
    assert contract.fill_text("a {{X}} b {{Y}}", {"P_X": "1"}) == "a 1 b {{Y}}"
