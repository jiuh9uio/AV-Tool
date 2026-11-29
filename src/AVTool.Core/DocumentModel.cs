namespace AVTool.Core;

/// <summary>Abschnitt des Vertragsdokuments: Überschrift (z. B. "§ 3  Leistungen des Auftragnehmers"; kann leer sein) und Absätze.</summary>
public sealed class DocumentSection
{
    public string Ueberschrift { get; set; } = "";
    public List<string> Absaetze { get; set; } = new();
}

/// <summary>Daten des Unterschriftsblocks.</summary>
public sealed class SignatureBlock
{
    /// <summary>Zeile über den Unterschriften, z. B. "Dresden, den 24.12.2026" (Entwurf: "Dresden, den ____________").</summary>
    public string OrtDatum { get; set; } = "";
    public string KundeName { get; set; } = "";
    public string FirmaName { get; set; } = "";
    /// <summary>Zeitpunkt der Unterschrift (Text "JJJJ-MM-TT hh:mm:ss") oder "".</summary>
    public string KundeZeit { get; set; } = "";
    public string FirmaZeit { get; set; } = "";
    /// <summary>PNG der Unterschrift; nur bei final = true und vorhandener Unterschrift gesetzt, sonst null.</summary>
    public byte[]? KundePng { get; set; }
    public byte[]? FirmaPng { get; set; }
    /// <summary>Beschriftung unter der linken bzw. rechten Unterschriftslinie.</summary>
    public string KundeZeile => "Auftraggeber: " + KundeName;
    public string FirmaZeile => "Auftragnehmer: " + FirmaName;
}

/// <summary>Darstellungsneutrales Modell des Vertragsdokuments. Es wird sowohl vom PDF-Export als auch von der
/// Vorschau der Oberfläche verwendet. Interne Kalkulationsdaten sind nicht Bestandteil.</summary>
public sealed class DocumentModel
{
    public string VorgangID { get; set; } = "";
    /// <summary>ID der Vertragsversion; 0 bei der Live-Vorschau.</summary>
    public int VertragID { get; set; }
    public int Version { get; set; }
    /// <summary>"Vertrag" oder "Nachtrag".</summary>
    public string Art { get; set; } = "Vertrag";
    public bool IstNachtrag { get; set; }
    public bool Final { get; set; }
    public bool IstVorschau { get; set; }

    // ---- Briefkopf
    public string FirmaName { get; set; } = "";
    /// <summary>Anschrift | Tel. | E-Mail</summary>
    public string Kontaktzeile { get; set; } = "";
    /// <summary>Pfad der Logo-Datei (Config FIRMA_LOGO), "" wenn nicht vorhanden.</summary>
    public string LogoPfad { get; set; } = "";
    /// <summary>"" bei finalen Dokumenten; sonst z. B. "ENTWURF - nicht unterzeichnet - Version 1" oder "LIVE-VORSCHAU - nicht gespeichert".</summary>
    public string Entwurfsvermerk { get; set; } = "";

    // ---- Inhalt
    /// <summary>Titel in Großbuchstaben (Vertragstyp bzw. erste Zeile des Nachtrags).</summary>
    public string Titel { get; set; } = "";
    /// <summary>Zeilen unter dem Titel (zentriert, klein), z. B. "Vorgangsnummer V-2026-0001 - Version 1"; beim Nachtrag zusätzlich der Einleitungssatz.</summary>
    public List<string> Kopfzeilen { get; set; } = new();
    public List<DocumentSection> Abschnitte { get; set; } = new();
    public SignatureBlock Signatur { get; set; } = new();
    /// <summary>Signaturprotokoll (nur bei finalen Dokumenten, sonst "").</summary>
    public string Protokolltext { get; set; } = "";

    // ---- Anlage 1
    public string AnlageTitel { get; set; } = "";
    public string AnlageUntertitel { get; set; } = "";
    /// <summary>Zeilen des Leistungsverzeichnisses mit je 5 Spalten (Leistung, Menge, Einheit, Einzelpreis, Gesamt). Zeile 0 ist die Kopfzeile;
    /// Summenzeilen haben leere Spalten 1 bis 3. Leer beim Nachtrag.</summary>
    public List<string[]> Leistungsverzeichnis { get; set; } = new();

    // ---- Seitenrahmen
    /// <summary>Kopfvermerk je Seite (rechts oben), z. B. "Vorgang V-2026-0001 - Version 1 - ENTWURF".</summary>
    public string Seitenkopf { get; set; } = "";
    /// <summary>Fußzeilen mit Firmendaten (Name | Anschrift, Register | USt-IdNr., Bankverbindung).</summary>
    public List<string> Fusszeilen { get; set; } = new();

    /// <summary>Ist die Zeile i des Leistungsverzeichnisses eine Summenzeile (fett darzustellen)?</summary>
    public bool IstSummenzeile(int i)
        => i > 0 && i < Leistungsverzeichnis.Count && Leistungsverzeichnis[i][1].Length == 0 && Leistungsverzeichnis[i][4].Length > 0;
}
