"""Kalkulationsengine und Unternehmensrichtlinien."""
import pytest

from avtool import agreement, catalog, policy, pricing

from conftest import make_kunde, make_vorgang


def _feier():
    kid = make_kunde("B2C")
    vid = make_vorgang(kid, "Geburtstagsfeier", 30, 60)
    catalog.add_position(vid, 15)      # Buffet Regional 34 x 30, SK 15
    return vid


def test_kalkulation_kennzahlen():
    vid = _feier()
    c = pricing.calculate(vid)
    assert c["Umsatz"] == pytest.approx(1020)
    assert c["Wareneinsatz"] == pytest.approx(450)
    assert c["DB1"] == pytest.approx(570)
    assert c["ServiceKraefte"] == 2
    assert c["Personalkosten"] == pytest.approx(2 * 8 * 24 + 1 * 5 * 28)
    assert c["Reinigung"] == pytest.approx(80 + 45)
    assert c["Opportunitaet"] > 0
    assert c["Bewertung"] == "UNRENTABEL"
    assert c["Fehlbetrag"] > 0


def test_sieben_modelle_und_uebernahme():
    vid = _feier()
    s = pricing.suggestions(vid)
    assert len(s) == 7 and [x["Modell"] for x in s] == [1, 2, 3, 4, 5, 6, 7]
    m1 = s[0]
    assert m1["Raummiete"] > 0
    assert m1["DBQuote"] >= 25 - 0.5
    assert len(m1["Begruendung"]) > 50
    assert "Mindestdeckungsbeitrag" in policy.as_text(vid)
    pricing.apply_suggestion(vid, m1)
    assert pricing.calculate(vid)["Bewertung"] == "RENTABEL"
    assert "Mindestdeckungsbeitrag" not in policy.as_text(vid)
    assert agreement.get_vorgang(vid)["Abrechnungsmodell"] == 1


def test_richtlinien():
    vid = _feier()
    pricing.apply_suggestion(vid, pricing.suggestions(vid)[0])
    assert pricing.sonder_stunden("20:00", "02:00") == pytest.approx(3)
    v = agreement.get_vorgang(vid)
    v["Ende"] = "02:00"
    agreement.save_vorgang(v)
    assert "Sonderöffnungszeiten" in policy.as_text(vid)
    v.update(Ende="23:00", Exklusiv=1)
    agreement.save_vorgang(v)
    assert "Exklusive Raumnutzung" in policy.as_text(vid)
    v.update(Exklusiv=0, RabattProzent=10)
    agreement.save_vorgang(v)
    assert "Genehmigung" in policy.as_text(vid)
    assert catalog.totals(vid)["NettoFB"] == pytest.approx(918)
    policy.rabatt_genehmigen(vid)
    assert "erfordert die Genehmigung" not in policy.as_text(vid)


def test_empfehlungen_und_bericht():
    vid = _feier()
    e = pricing.empfehlungen(vid)
    assert len(e["VerlaengerungText"]) > 20
    assert e["AnzahlungProzent"] >= 30
    assert "INTERNE KALKULATION" in pricing.report(vid)


def test_stornostaffel():
    assert agreement.storno_prozent("B2C", 100) == pytest.approx(10)
    assert agreement.storno_prozent("B2C", 45) == pytest.approx(50)
    assert agreement.storno_prozent("B2C", 1) == pytest.approx(90)
    assert "89 bis 60 Tage" in agreement.storno_staffel_text("B2C")
