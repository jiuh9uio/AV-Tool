"""Juristische Testfaelle J01-J37 (Regelpruefung, Gegenpruefung, Rechtsdatenbank)."""
import datetime

import pytest

from avtool import adversarial, agreement, catalog, contract, db, legalcheck, legalkb, security
from avtool.util import AppError

from conftest import clause_row, finding_for, has_attack, make_kunde, make_vorgang, set_firma


@pytest.fixture
def firma():
    set_firma()


def _b2c():
    kid = make_kunde("B2C")
    vid = make_vorgang(kid, "Weihnachtsfeier", 40, 60)
    catalog.add_position(vid, 13)
    return vid, contract.create_draft(vid)


def _inject(cid, key, text, teil):
    r = clause_row(cid, key)
    assert r is not None, "Klausel %s fehlt im Vertrag" % key
    db.update("tblVertragsklauseln", r["ID"], {"Text": text})
    legalcheck.run(cid)
    return finding_for(cid, r["Nr"], teil)


def test_j01_bis_j04_b2b_kaufmann(firma):
    vid = make_vorgang(make_kunde("B2B", 1), "Tagung", 25, 45)
    catalog.add_position(vid, 10)
    txt = contract.virtual_text(vid)
    assert "zzgl. gesetzlicher USt" in txt                                        # J01
    assert "Dresden" in txt and "gerichtsstand" in txt.lower()                    # J02
    assert "Verbraucher seinen gewöhnlichen Aufenthalt" not in txt                # J03
    cid = contract.create_draft(vid)
    legalcheck.run(cid)
    assert legalcheck.rank(legalcheck.worst_level(cid)) < 4, legalcheck.report(cid, "VALIDIERUNG")   # J04


def test_j05_b2b_nichtkaufmann_ohne_gerichtsstand(firma):
    vid = make_vorgang(make_kunde("B2B", 0), "Seminar", 20, 45)
    catalog.add_position(vid, 9)
    assert "Gerichtsstand für alle Streitigkeiten" not in contract.virtual_text(vid)


EURO = "€"
INJECT = [
    ("j06_schadenspauschale_ohne_gegenbeweis_b2c_rot", "STORNO_B2C",
     "(1) Bei Stornierung wird eine Pauschale von 80 % der Gesamtvergütung fällig.", "Nachweis", "ROT"),
    ("j07_stornopauschale_100_prozent_b2c_rot", "STORNO_B2C",
     "(1) Bei Stornierung wird eine Pauschale von 100 % fällig. Dem Auftraggeber bleibt der Nachweis eines geringeren Schadens gestattet; ersparte Aufwendungen sind berücksichtigt.",
     "übersteigt", "ROT"),
    ("j08_stornopauschale_ueber_schwellenwert_orange", "STORNO_B2C",
     "(1) Bei Stornierung wird eine Pauschale von 95 % fällig. Dem Auftraggeber bleibt der Nachweis eines geringeren Schadens gestattet; ersparte Aufwendungen sind berücksichtigt.",
     "Schwellenwert", "ORANGE"),
    ("j09_vertragsstrafe_gegenueber_verbraucher_rot", "STORNO_B2C",
     "(1) Bei Stornierung zahlt der Auftraggeber eine Vertragsstrafe von 500 " + EURO + ". Der Nachweis eines geringeren Schadens bleibt gestattet; ersparte Aufwendungen sind berücksichtigt.",
     "§ 309 Nr. 6", "ROT"),
    ("j10_pauschaler_haftungsausschluss_rot", "HAFTUNG", "(1) Die Haftung des Auftragnehmers ist ausgeschlossen.", "§ 309 Nr. 7", "ROT"),
    ("j11_gerichtsstand_gegenueber_verbraucher_rot", "SCHLUSS_B2C", "(1) Gerichtsstand ist Dresden.", "§ 38 ZPO", "ROT"),
    ("j12_ueberhoehter_verzugszins_b2c_rot", "ZAHLUNG_B2C",
     "(1) Bei Verzug werden Zinsen in Höhe von 12 Prozentpunkte über dem Basiszinssatz berechnet.", "§ 288", "ROT"),
    ("j13_doppelte_schriftformklausel_orange", "VERTRAGSAENDERUNGEN",
     "(1) Änderungen bedürfen der Schriftform. Dies gilt auch für die Aufhebung dieses Schriftformerfordernis selbst.", "§ 305b", "ORANGE"),
    ("j14_strengere_form_als_textform_b2c_rot", "VERTRAGSAENDERUNGEN",
     "(1) Kündigungen des Auftraggebers bedürfen der Schriftform per Einschreiben.", "§ 309 Nr. 13", "ROT"),
    ("j15_aufrechnungsverbot_ohne_ausnahmen_rot", "AUFRECHNUNG", "(1) Die Aufrechnung durch den Auftraggeber ist ausgeschlossen.", "§ 309 Nr. 3", "ROT"),
    ("j16_preiserhoehung_binnen_vier_monaten_b2c_rot", "PREISE_B2C", "(1) Der Auftragnehmer ist berechtigt, die Preise zu erhöhen.", "§ 309 Nr. 1", "ROT"),
    ("j17_ueberraschende_entgeltklausel_orange", "DATENSCHUTZ",
     "(1) Für die Datenverarbeitung wird eine Bearbeitungspauschale von 25 " + EURO + " erhoben.", "§ 305c", "ORANGE"),
    ("j18_fiktion_beweislast_b2c_orange", "HAUSRECHT",
     "(1) Die Rechnung gilt als anerkannt, wenn nicht binnen drei Tagen widersprochen wird.", "§ 309 Nr. 12", "ORANGE"),
    ("j19_grundloses_loesungsrecht_des_verwenders_orange", "RUECKTRITT_AUFTRAGNEHMER",
     "(1) Der Auftragnehmer kann jederzeit ohne Angabe von Gründen zurücktreten.", "§ 308 Nr. 3", "ORANGE"),
    ("j20_offener_platzhalter_rot", "HAFTUNG", "(1) Es gilt {{UNBEKANNT}}.", "Pflichtangaben", "ROT"),
]


@pytest.mark.parametrize("key,text,teil,erwartet", [x[1:] for x in INJECT], ids=[x[0] for x in INJECT])
def test_fehlerhafte_klausel(firma, key, text, teil, erwartet):
    _, cid = _b2c()
    assert _inject(cid, key, text, teil) == erwartet


def test_j21_j22_freigabesperre_bei_roten_feststellungen(firma):
    _, cid = _b2c()
    _inject(cid, "HAFTUNG", "(1) Die Haftung des Auftragnehmers ist ausgeschlossen.", "§ 309 Nr. 7")
    with pytest.raises(AppError):
        contract.approve(cid, "")                                  # J21 ohne Begruendung
    security.set_session("Testlauf", "GF")
    with pytest.raises(AppError):
        contract.approve(cid, "Begründung ausreichend lang")       # J22 GF darf rote Vertraege nicht freigeben
    security.set_session("Testlauf", "ADMIN")
    contract.approve(cid, "Anwaltliche Freigabe vom heutigen Tag dokumentiert")
    assert contract.get_contract(cid)["Status"] == "Freigegeben"


def test_j23_j24_individualvereinbarung(firma):
    vid, _ = _b2c()
    v = agreement.get_vorgang(vid)
    v["Nebenabsprachen"] = "Der Auftraggeber darf eine eigene Hochzeitstorte mitbringen."
    agreement.save_vorgang(v)
    cid = contract.create_draft(vid)
    legalcheck.run(cid)
    nr = clause_row(cid, "NEBENABSPRACHEN")["Nr"]
    assert finding_for(cid, nr, "bloße Bezeichnung") == "ORANGE"                                        # J23
    agreement.add_journal(vid, "Aushandlung", "Torte", "Kunde wünschte eigene Torte; Alternativen besprochen, Kunde lehnte ab.", 1)
    legalcheck.run(cid)
    assert finding_for(cid, nr, "Aushandlung ist in der Vorgangsakte dokumentiert") == "GELB"           # J24


def test_j25_bis_j27_widerspruch_und_verbraucherschutz(firma):
    vid, _ = _b2c()
    v = agreement.get_vorgang(vid)
    v.update(MindestPersonen=60, Abschlussort="AUSSERHALB")
    agreement.save_vorgang(v)
    cid = contract.create_draft(vid)
    legalcheck.run(cid)
    assert finding_for(cid, 0, "Mindestpersonenzahl") == "ROT"                  # J25
    assert finding_for(cid, 0, "§§ 312b") != ""                                 # J26
    assert "Widerruf" in contract.contract_text(cid)                            # J27


def test_j28_bis_j33_rechtsdatenbank():
    assert legalkb.status("BGB-309-5") == "UNVERIFIZIERT"                       # J28
    with pytest.raises(AppError):
        legalkb.mark_verified("BGB-309-5", "")                                  # J29
    legalkb.mark_verified("BGB-309-5", "Testlauf")
    assert legalkb.status("BGB-309-5") == "OK"                                  # J30
    db.update("tblRecht", "BGB-309-5", {"LetztePruefung": datetime.date.today() - datetime.timedelta(days=400)})
    assert legalkb.status("BGB-309-5") == "VERALTET"                            # J31
    assert legalkb.status("GIBT-ES-NICHT") == "FEHLT"                           # J32
    assert db.all_rows("tblRechtsprechung") == []                               # J33
    security.set_session("Testlauf", "MA")
    with pytest.raises(AppError):
        legalkb.mark_verified("BGB-305", "x")


def test_gruen_erst_nach_verifizierung(firma):
    _, cid = _b2c()
    legalcheck.run(cid)
    r = clause_row(cid, "HAUSRECHT")
    assert legalcheck.clause_level(cid, r["Nr"]) == "GRAU"
    for rid in r["Rechtsgrundlagen"].split(";"):
        legalkb.mark_verified(rid, "Testlauf")
    legalcheck.run(cid)
    assert legalcheck.clause_level(cid, r["Nr"]) == "GRUEN"


def test_j34_bis_j37_gegenpruefung(firma):
    vid, cid = _b2c()
    agreement.add_journal(vid, "Telefonat", "DJ gewünscht", "Kunde bringt eigenen DJ mit, Aufbau ab 15 Uhr", 1)
    n = adversarial.run(cid)
    assert n == len(db.find("tblPruefung", VertragID=cid, Instanz="GEGENPRUEFUNG")) == len(db.find("tblPruefung", VertragID=cid, Instanz="VERBESSERUNG"))
    assert has_attack(cid, "Fremddienstleister")                                # J34
    assert has_attack(cid, "mündliche Absprache")                               # J35
    assert "Verbesserung:" in legalcheck.report(cid, "VERBESSERUNG")            # J36
    assert "keine anwaltliche Einzelfallprüfung" in legalcheck.report(cid, "VALIDIERUNG")   # J37


def test_csv_import_der_rechtsdatenbank(tmp_path):
    p = tmp_path / "recht.csv"
    p.write_text("ID;Gesetz;Paragraf;Absatz;Rechtsgebiet;Kurzinhalt;Anwendungsbereich;Quelle\n"
                 "TEST-1;Testgesetz;§ 1;;Test;Kurz;Alle;https://example.org/test\n"
                 "BGB-305;BGB;§ 305;;AGB-Recht;Aktualisiert;Alle;https://www.gesetze-im-internet.de/bgb/__305.html\n"
                 "OHNE-QUELLE;X;§ 2;;;;;\n", encoding="utf-8-sig")
    legalkb.mark_verified("BGB-305", "alt")
    assert legalkb.import_csv(str(p)) == 2
    assert legalkb.status("TEST-1") == "UNVERIFIZIERT"
    assert legalkb.status("BGB-305") == "UNVERIFIZIERT" and db.get("tblRecht", "BGB-305")["Kurzinhalt"] == "Aktualisiert"
    assert not legalkb.exists("OHNE-QUELLE")
    with pytest.raises(AppError):
        legalkb.import_csv(str(tmp_path / "fehlt.csv"))
