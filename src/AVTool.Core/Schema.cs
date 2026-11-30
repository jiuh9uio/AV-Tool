namespace AVTool.Core;

/// <summary>Datenmodell. Typen: T = Text, N = Zahl, D = Datum. Die erste Spalte ist immer der Primärschlüssel.
/// Fremdschlüssel sind per Namenskonvention erkennbar (KundeID, VorgangID, VertragID ...).</summary>
public static class Schema
{
    /// <summary>Tabellenname -> Spalten (Name, Typ) in Anlagereihenfolge.</summary>
    public static readonly Dictionary<string, List<(string Name, char Typ)>> Tables = new(StringComparer.Ordinal);

    private static void T(string name, string spalten)
    {
        var l = new List<(string, char)>();
        foreach (var teil in spalten.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var p = teil.Split(':');
            l.Add((p[0].Trim(), p[1].Trim()[0]));
        }
        Tables[name] = l;
    }

    static Schema()
    {
        T("tblConfig", "Schluessel:T, Wert:T, Gruppe:T, Beschreibung:T");
        T("tblBenutzer", "ID:N, Name:T, Rolle:T, PinSalt:T, PinHash:T, Aktiv:N");
        T("tblKunden", "ID:N, Typ:T, Kaufmann:N, Firma:T, Anrede:T, Vorname:T, Nachname:T, Vertreter:T, Strasse:T, PLZ:T, Ort:T, Email:T, "
                       + "Telefon:T, UStID:T, AngelegtAm:D, LetzteAktivitaet:D, Anonymisiert:N");
        T("tblVorgaenge", "ID:T, KundeID:N, Status:T, Veranstaltungsart:T, Vertragstyp:T, Datum:D, Beginn:T, Ende:T, Personen:N, MindestPersonen:N, "
                          + "RaumID:N, Exklusiv:N, Serviceform:T, AufbauAb:T, AbbauBis:T, Technik:T, Personalbedarf:T, Sonderwuensche:T, Dekoration:T, "
                          + "Nebenabsprachen:T, Budget:N, ZahlungszielTage:N, AnzahlungProzent:N, AnzahlungFaellig:D, Abrechnungsmodell:N, "
                          + "Mindestumsatz:N, Anrechnung:N, RabattProzent:N, RabattGenehmigtVon:T, Sonderoeffnung:N, Fremddienstleister:N, "
                          + "EigeneSpeisen:N, Musik:N, Abschlussort:T, AngebotGueltigBis:D, Ansprechpartner:T, RechnungName:T, RechnungStrasse:T, "
                          + "RechnungPLZ:T, RechnungOrt:T, AngelegtVon:T, AngelegtAm:D, GeaendertAm:D, "
                          // Standardfragen der Absprache
                          + "PersonenCirca:N, Vegetarier:N, Veganer:N, Allergien:T, Kinder:N, KinderAlter:T, HotelBenoetigt:N, HotelZimmer:N, "
                          + "HotelNaechte:N, NoShowGebuehrPP:N, "
                          // Speisen & Getränke: Begrüßungsgetränk (NEIN | ARTIKEL | EIGEN), Speisen des kleinen Menüs, Anmerkung zu den Speisen
                          + "BegruessungArt:T, BegruessungText:T, MenueText:T, SpeisenHinweis:T");
        T("tblPositionen", "ID:N, VorgangID:T, LeistungID:N, Kategorie:T, Bezeichnung:T, Menge:N, Einheit:T, EinzelNetto:N, UStSatz:N, "
                           + "SelbstkostenEinheit:N, Hinweis:T, UVPNetto:N");
        T("tblKatalog", "ID:N, Kategorie:T, Bezeichnung:T, Beschreibung:T, Einkaufskosten:N, Selbstkosten:N, NettoVK:N, UStSatz:N, BruttoVK:N, "
                        + "Einheit:T, Mindestmenge:N, Zeitabhaengig:N, Mindestmarge:N, Klauseln:T, Stornobedingungen:T, Kombinationsregeln:T, "
                        + "Ausschlussregeln:T, Bild:T, Schnellwahl:N, Aktiv:N, UVP:N, Gang:T, Kost:T");
        T("tblRaeume", "ID:N, Name:T, KapazitaetMax:N, AltUmsatzMoDo:N, AltUmsatzFrSa:N, AltUmsatzSo:N, GrundmieteStunde:N, Beschreibung:T, Aktiv:N");
        T("tblEventTypen", "Art:T, Vertragstyp:T, Serviceform:T, Gruppen:T, Hinweis:T");
        T("tblKlauseln", "ID:N, KlauselKey:T, Version:N, Thema:T, Titel:T, Text:T, Bedingung:T, Ausschluss:T, Zielgruppe:T, Rechtsgrundlagen:T, "
                         + "Sort:N, Pruefstatus:T, Erlaeuterung:T, GueltigAb:D, Aktiv:N, GeaendertVon:T");
        T("tblRecht", "ID:T, Gesetz:T, Paragraf:T, Absatz:T, Rechtsgebiet:T, Kurzinhalt:T, Anwendungsbereich:T, Quelle:T, Stand:T, "
                      + "LetztePruefung:D, Verifiziert:T, Rechtsprechung:T, GeprueftVon:T");
        T("tblRechtsprechung", "ID:N, Gericht:T, Datum:D, Aktenzeichen:T, Fundstelle:T, Leitsatz:T, Quelle:T, Verifiziert:T, RechtIDs:T");
        T("tblVertraege", "ID:N, VorgangID:T, Version:N, Art:T, Status:T, ErstelltAm:D, ErstelltVon:T, TextHash:T, PdfPfad:T, PdfHash:T, Gesperrt:N, "
                          + "FreigabeVon:T, FreigabeAm:D, FreigabeHinweis:T, Bestaetigt:N, SigKundeName:T, SigKundeAm:T, SigFirmaName:T, SigFirmaAm:T, "
                          + "Signaturart:T, AbgeschlossenAm:T, BasisVertragID:N, Kundentyp:T");
        T("tblVertragsklauseln", "ID:N, VertragID:N, Nr:N, KlauselKey:T, KlauselVersion:N, Thema:T, Titel:T, Text:T, Individuell:N, Rechtsgrundlagen:T");
        T("tblPruefung", "ID:N, VertragID:N, KlauselNr:N, Titel:T, Instanz:T, Stufe:T, Begruendung:T, Rechtsgrundlage:T, Angriffspunkte:T, "
                         + "Vorschlag:T, Alternative:T, Pruefdatum:D, Verifizierung:T");
        T("tblJournal", "ID:N, VorgangID:T, Zeit:T, Typ:T, Betreff:T, Inhalt:T, Benutzer:T, Vertragsrelevant:N");
        T("tblZahlungen", "ID:N, VorgangID:T, Art:T, Betrag:N, FaelligAm:D, ErhaltenAm:D, Status:T, Hinweis:T");
        T("tblVersand", "ID:N, VorgangID:T, VertragID:N, An:T, Kopie:T, Betreff:T, Text:T, Anhang:T, Status:T, ErstelltAm:T, GesendetAm:T, "
                        + "Fehler:T, Versuche:N, Weg:T");
        // Bild = PNG der Unterschrift (Base64), Tinte = Rohdaten der Tinte (Base64, optional)
        T("tblSignaturen", "ID:N, VertragID:N, Rolle:T, Name:T, Zeit:T, Benutzer:T, Bild:T, Tinte:T");
        T("tblVorlagen", "Schluessel:T, Betreff:T, Text:T, Beschreibung:T");
        T("tblAudit", "ID:N, Zeit:T, Benutzer:T, Aktion:T, Objekt:T, ObjektID:T, Details:T, VorHash:T, Hash:T");
        // Beratungsregeln: Art = PFLICHT | HINWEIS | SPERRE; Bedingung in der Syntax der Klauselbedingungen
        T("tblRegeln", "ID:N, Bereich:T, Titel:T, Bedingung:T, Art:T, Text:T, Aktiv:N, Sort:N");
    }
}
