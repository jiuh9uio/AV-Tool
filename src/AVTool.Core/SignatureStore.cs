using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Unterschriften: speichert die auf dem Touchscreen erfassten Unterschriften versionsgebunden als PNG-Bild
/// (Base64 in tblSignaturen.Bild) und optional die Rohdaten der Tinte (Base64 in tblSignaturen.Tinte).
///
/// Rechtliche Einordnung: einfache elektronische Signatur (Art. 3 Nr. 10 eIDAS-VO) - KEINE fortgeschrittene oder
/// qualifizierte elektronische Signatur; ersetzt nicht die Schriftform.</summary>
public static class SignatureStore
{
    private static readonly byte[] PngKopf = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private static bool IstPng(byte[] b)
    {
        if (b.Length < PngKopf.Length) return false;
        for (int i = 0; i < PngKopf.Length; i++)
            if (b[i] != PngKopf[i]) return false;
        return true;
    }

    /// <summary>Speichert die Unterschrift einer Rolle (KUNDE | FIRMA); eine vorhandene Unterschrift derselben Rolle wird ersetzt.
    /// png = von der Oberfläche gerendertes Bild, inkDaten = optionale Rohdaten der Tinte. Rückgabe: ID der Signatur.</summary>
    public static int Save(int cid, string rolle, string name, byte[] png, byte[]? inkDaten = null)
    {
        Contract.AssertEditable(cid);
        var c = Contract.GetContract(cid);
        if (!InList(c.S("Status"), "Freigegeben|Versendet"))
            throw new AppError("Nur freigegebene Vertragsversionen können unterzeichnet werden.");
        if ((name ?? "").Trim().Length == 0)
            throw new AppError("Bitte den Namen des Unterzeichnenden angeben.");
        if (png == null || png.Length == 0)
            throw new AppError("Die Unterschrift ist leer.");
        if (!IstPng(png))
            throw new AppError("Die Unterschrift liegt nicht als PNG-Bild vor.");
        rolle = (rolle ?? "").ToUpperInvariant();
        if (rolle != "KUNDE" && rolle != "FIRMA") throw new AppError("Unbekannte Rolle");
        foreach (var s in Db.Find("tblSignaturen", new Row { ["VertragID"] = cid, ["Rolle"] = rolle }))      // Wiederholen: vorhandene ersetzen
            Db.Delete("tblSignaturen", s["ID"]);
        string zeit = IsoStamp();
        int sigId = Db.InsertId("tblSignaturen", new Row
        {
            ["VertragID"] = cid, ["Rolle"] = rolle, ["Name"] = name, ["Zeit"] = zeit, ["Benutzer"] = Security.UserName,
            ["Bild"] = Convert.ToBase64String(png), ["Tinte"] = inkDaten != null && inkDaten.Length > 0 ? Convert.ToBase64String(inkDaten) : "",
        });
        if (rolle == "KUNDE")
            Db.Update("tblVertraege", cid, new Row { ["SigKundeName"] = name, ["SigKundeAm"] = zeit });
        else
            Db.Update("tblVertraege", cid, new Row { ["SigFirmaName"] = name, ["SigFirmaAm"] = zeit });
        Audit.LogEvent("UNTERSCHRIFT_ERFASST", "Vertrag", cid,
            $"{rolle}: {name} (PNG {png.Length} Bytes, SHA-256 {Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png)).ToLowerInvariant()}), Version {c.I("Version")}");
        return sigId;
    }

    /// <summary>ID der gespeicherten Unterschrift einer Rolle; 0 wenn keine vorhanden ist.</summary>
    public static int Id(int cid, string rolle)
    {
        var rows = Db.Find("tblSignaturen", new Row { ["VertragID"] = cid, ["Rolle"] = (rolle ?? "").ToUpperInvariant() });
        return rows.Count > 0 ? rows[^1].I("ID") : 0;
    }

    /// <summary>Datensatz der Unterschrift (ID, VertragID, Rolle, Name, Zeit, Benutzer, Bild, Tinte) oder null.
    /// Das Bild liefert <see cref="Png"/>, die Tinte <see cref="Ink"/>.</summary>
    public static Row? Get(int cid, string rolle)
    {
        int sid = Id(cid, rolle);
        return sid == 0 ? null : Db.Get("tblSignaturen", sid);
    }

    private static byte[] Dekodiere(string b64)
    {
        if (string.IsNullOrEmpty(b64)) return Array.Empty<byte>();
        try { return Convert.FromBase64String(b64); }
        catch (FormatException) { return Array.Empty<byte>(); }
    }

    /// <summary>PNG-Bild der Unterschrift (leer, wenn keines gespeichert ist).</summary>
    public static byte[] Png(Row? row) => row == null ? Array.Empty<byte>() : Dekodiere(row.S("Bild"));

    /// <summary>Rohdaten der Tinte (leer, wenn keine gespeichert sind).</summary>
    public static byte[] Ink(Row? row) => row == null ? Array.Empty<byte>() : Dekodiere(row.S("Tinte"));
}
