using System.Security.Cryptography;

namespace AVTool.Core;

/// <summary>Rollen- und Rechteverwaltung, Anmeldung, Kundenmodus.
/// Rollen: ADMIN (alles), GF (Geschäftsführung: Freigaben, Richtlinien), MA (Mitarbeiter).</summary>
public static class Security
{
    public static string UserName { get; private set; } = "";
    public static string UserRole { get; private set; } = "";
    public static bool Kundenmodus { get; private set; }

    public static void SetSession(string name, string role, bool kunde = false)
    {
        UserName = name ?? "";
        UserRole = role ?? "";
        Kundenmodus = kunde;
    }

    public static string PinHash(string salt, string pin) => Util.Sha256Text(salt + pin);

    private static Row? User(string name)
    {
        var rows = Db.Find("tblBenutzer", new Row { ["Name"] = name });
        return rows.Count > 0 ? rows[0] : null;
    }

    public static bool Login(string name, string pin)
    {
        var u = User(name);
        if (u == null || u.N("Aktiv") != 1) return false;
        if (PinHash(u.S("PinSalt"), pin) != u.S("PinHash"))
        {
            Audit.LogEvent("ANMELDUNG_FEHLGESCHLAGEN", "Benutzer", name, "", name);
            return false;
        }
        SetSession(name, u.S("Rolle"), false);
        Audit.LogEvent("ANMELDUNG", "Benutzer", name);
        return true;
    }

    public static bool CheckPin(string name, string pin)
    {
        var u = User(name);
        return u != null && PinHash(u.S("PinSalt"), pin) == u.S("PinHash");
    }

    public static void SetPin(string name, string pin)
    {
        var u = User(name);
        if (u == null) throw new AppError("Benutzer nicht gefunden");
        if ((pin ?? "").Length < 4) throw new AppError("Die PIN muss mindestens 4 Zeichen haben");
        string salt = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        Db.Update("tblBenutzer", u["ID"], new Row { ["PinSalt"] = salt, ["PinHash"] = PinHash(salt, pin!) });
        Audit.LogEvent("PIN_GEAENDERT", "Benutzer", name);
    }

    public static bool IsDefaultPin(string name) => CheckPin(name, "0000");

    public static bool Can(string recht)
    {
        string r = (recht ?? "").ToUpperInvariant();
        bool angemeldet = UserName.Length > 0;
        switch (r)
        {
            case "INTERN_SEHEN":
                return !Kundenmodus && angemeldet;
            case "VORGANG_BEARBEITEN":
            case "VERTRAG_ERSTELLEN":
            case "VERSAND":
                return angemeldet;
            case "FREIGABE_STANDARD":
                return angemeldet && !Kundenmodus;
            case "FREIGABE_RISIKO":
            case "RABATT_GENEHMIGEN":
            case "RICHTLINIEN":
            case "KATALOG_PFLEGEN":
            case "KLAUSELN_PFLEGEN":
            case "RECHT_PFLEGEN":
                return (UserRole == "ADMIN" || UserRole == "GF") && !Kundenmodus;
            case "BENUTZER":
            case "LOESCHEN":
            case "FREIGABE_ROT":
                return UserRole == "ADMIN" && !Kundenmodus;
        }
        return false;
    }

    public static void Require(string recht)
    {
        if (!Can(recht)) throw new AppError($"Keine Berechtigung für diese Aktion ({recht}).");
    }
}
