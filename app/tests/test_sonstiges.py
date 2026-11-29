"""Katalog, Versandwarteschlange, Stornierung, Dashboard, Loeschkonzept, Ordnerstruktur."""
import datetime
import os

import pytest

from avtool import agreement, audit, catalog, contract, db, legalcheck, mail, paths, signature
from avtool.util import AppError

from conftest import STROKES, make_kunde, make_vorgang, set_firma


def test_katalog_erweiterbar_und_mindestmarge():
    w = catalog.save_item({"Kategorie": "Speisen", "Bezeichnung": "Testleistung Flying Buffet", "NettoVK": 20, "Selbstkosten": 15,
                           "UStSatz": 7, "Einheit": "Person", "Mindestmarge": 50})
    assert "Mindestmarge" in w
    assert db.find("tblKatalog", Bezeichnung="Testleistung Flying Buffet")[0]["BruttoVK"] == pytest.approx(21.4)
    assert len(catalog.catalog_rows("", "flying")) == 1
    assert len(catalog.catalog_rows("", "", True)) >= 5
    with pytest.raises(AppError):
        catalog.save_item({"Kategorie": "Gibt es nicht", "Bezeichnung": "X"})


def test_mail_vorlage_und_warteschlange(monkeypatch):
    set_firma()
    vid = make_vorgang(make_kunde("B2C"), "Geburtstagsfeier", 40, 20)
    catalog.add_position(vid, 15)
    txt = mail.render_template("VERTRAG_ENTWURF", vid, 0, False)
    assert "Sehr geehrte Frau Mustermann" in txt and "{{" not in txt
    mid = mail.enqueue(vid, 0, "kunde@example.org", "", "Betreff", "Text", "")
    assert db.get("tblVersand", mid)["Status"] == "WARTEND"
    with pytest.raises(AppError):
        mail.enqueue(vid, 0, "keine-adresse", "", "B", "T", "")
    # ohne Netz / ohne Konfiguration: Fehler, bleibt in der Warteschlange
    monkeypatch.setattr(mail, "_transport", lambda row: "Keine Internetverbindung")
    assert not mail.send_one(mid)
    r = db.get("tblVersand", mid)
    assert r["Status"] == "FEHLER" and "Internetverbindung" in r["Fehler"] and r["Versuche"] == 1
    assert mail.queue_count() == 1
    # erneuter Versand erfolgreich
    monkeypatch.setattr(mail, "_transport", lambda row: "")
    assert mail.send_queued().startswith("1 gesendet, 0 fehlgeschlagen")
    r = db.get("tblVersand", mid)
    assert r["Status"] == "GESENDET" and r["GesendetAm"] and r["Versuche"] == 2
    assert mail.queue_count() == 0
    assert any(j["Typ"] == "E-Mail" for j in db.find("tblJournal", VorgangID=vid))
    assert os.path.isfile(os.path.join(paths.bereichs_ordner("Versandprotokolle"), "Versand_%s.log" % datetime.date.today().strftime("%Y-%m")))


def test_mail_ohne_konfiguration_scheitert_verstaendlich():
    vid = make_vorgang(make_kunde("B2C"), "Geburtstagsfeier", 40, 20)
    db.set_cfg("MAIL_WEG", "SMTP")
    mid = mail.enqueue(vid, 0, "kunde@example.org", "", "Betreff", "Text", "")
    assert not mail.send_one(mid)
    assert "SMTP-Server ist nicht konfiguriert" in db.get("tblVersand", mid)["Fehler"]
    mid2 = mail.enqueue(vid, 0, "kunde@example.org", "", "Betreff", "Text", "/gibt/es/nicht.pdf")
    assert not mail.send_one(mid2)
    assert "Anhang nicht gefunden" in db.get("tblVersand", mid2)["Fehler"]


def test_versand_setzt_vertragsstatus(monkeypatch):
    set_firma()
    vid = make_vorgang(make_kunde("B2C"), "Geburtstagsfeier", 40, 60)
    catalog.add_position(vid, 15)
    cid = contract.create_draft(vid)
    legalcheck.run(cid)
    contract.approve(cid, "Freigabe für Test dokumentiert")
    monkeypatch.setattr(mail, "_transport", lambda row: "")
    assert mail.send_one(mail.enqueue(vid, cid, "kunde@example.org", "", "B", "T", ""))
    assert contract.get_contract(cid)["Status"] == "Versendet"
    assert agreement.get_vorgang(vid)["Status"] == "Versendet"


def test_stornierung_ohne_und_mit_vertrag():
    set_firma()
    vid = make_vorgang(make_kunde("B2C"), "Geburtstagsfeier", 40, 20)
    catalog.add_position(vid, 15)
    w = agreement.stornieren(vid, "Krankheit", datetime.date.today())
    assert "kein unterzeichneter Vertrag" in w
    assert agreement.get_vorgang(vid)["Status"] == "Storniert"
    vid2 = make_vorgang(make_kunde("B2C"), "Geburtstagsfeier", 40, 45)
    catalog.add_position(vid2, 15)
    catalog.add_position(vid2, 1)
    cid = contract.create_draft(vid2)
    legalcheck.run(cid)
    contract.approve(cid, "Freigabe für Test dokumentiert")
    contract.set_bestaetigt(cid, True)
    signature.save_signature(cid, "KUNDE", "Erika Mustermann", STROKES, 300, 100)
    signature.save_signature(cid, "FIRMA", "Anna Test", STROKES, 300, 100)
    contract.mark_signed(cid, "", "")
    w = agreement.stornieren(vid2, "", datetime.date.today())
    assert "50 %" in w and "45 Tage" in w


def test_dashboard_kennzahlen():
    set_firma()
    vid = make_vorgang(make_kunde("B2C"), "Geburtstagsfeier", 40, 20)
    catalog.add_position(vid, 15)
    assert [x[0] for x in agreement.kpi_list("OFFENE_ABSPRACHEN")] == [vid]
    assert len(agreement.kpi_list("UNRENTABEL")) == 1
    assert len(agreement.kpi_list("RECHT_WARNUNG")) >= 1
    assert len(agreement.kpi_list("RISIKO")) == 1
    assert agreement.kpi_list("UMSATZ")[0][0] == vid
    assert agreement.erwarteter_umsatz() == pytest.approx(34 * 40)
    for code in ("UNBESTAETIGT", "UNTERSCHRIFT_OFFEN", "ANSTEHEND", "ANZAHLUNG_OFFEN", "ANGEBOT_LAEUFT_AB"):
        assert agreement.kpi_list(code) == []


def test_loeschkonzept():
    kid = make_kunde("B2C")
    vid = make_vorgang(kid, "Geburtstagsfeier", 40, 20)
    assert agreement.anonymisiere_abgelaufene(False) == 0
    db.update("tblKunden", kid, {"LetzteAktivitaet": datetime.date(2010, 1, 1)})
    db.update("tblVorgaenge", vid, {"Datum": datetime.date(2010, 1, 1)})
    assert agreement.anonymisiere_abgelaufene(True) == 1
    k = db.get("tblKunden", kid)
    assert k["Email"] == "" and k["Nachname"] == "[anonymisiert]" and k["Anonymisiert"] == 1
    assert agreement.anonymisiere_abgelaufene(True) == 0
    assert audit.verify_chain() == 0


def test_ordnerstruktur(tmp_path):
    paths.ensure_folders()
    basis = os.path.join(str(tmp_path), "Vertragsmanagement")
    assert paths.base_path() == basis
    for b in paths.BEREICHE:
        assert os.path.isdir(os.path.join(basis, b))
    assert len(paths.BEREICHE) == 11
    p = paths.vorgangs_ordner("V-2026-0001", "Vertragsentwürfe")
    assert p.endswith(os.path.join("Vertragsentwürfe", "V-2026-0001")) and os.path.isdir(p)
    open(os.path.join(p, "Entwurf_v1.pdf"), "w").close()
    open(os.path.join(paths.vorgangs_ordner("V-2026-0001", "Absprachen"), "Akte.txt"), "w").close()
    assert len(paths.list_files("V-2026-0001")) == 2
    assert len(paths.list_files("V-2026-0001", "entwurf")) == 1


def test_zahlung_und_journal():
    vid = make_vorgang(make_kunde("B2C"), "Geburtstagsfeier", 40, 20)
    zid = agreement.add_zahlung(vid, "Anzahlung", 500, datetime.date.today())
    agreement.zahlung_erhalten(zid, datetime.date.today())
    assert db.get("tblZahlungen", zid)["Status"] == "ERHALTEN"
    assert any(j["Typ"] == "Zahlung" for j in db.find("tblJournal", VorgangID=vid))
