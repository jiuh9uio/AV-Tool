namespace AVTool.Core;

/// <summary>Audit Engine: Änderungsprotokoll mit Hash-Verkettung (nur anfügbar; Änderungen verhindert ein DB-Trigger).</summary>
public static class Audit
{
    private static string Hash(string vor, int id, string zeit, string benutzer, string aktion, string objekt, string objektId, string details)
        => Util.Sha256Text(string.Join("|", vor, Util.Str(id), zeit, benutzer, aktion, objekt, objektId, details));

    public static void LogEvent(string aktion, string objekt, object? objektId, object? details = null, string? benutzer = null)
    {
        benutzer ??= Security.UserName;
        string det = Util.Str(details);
        if (det.Length > 2000) det = det.Substring(0, 2000) + " [...]";
        string vor = Util.Str(Db.Scalar("SELECT Hash FROM tblAudit ORDER BY ID DESC LIMIT 1"));
        int id = Db.NextId("tblAudit");
        string zeit = Util.IsoStamp();
        string oid = Util.Str(objektId);
        Db.Insert("tblAudit", new Row
        {
            ["ID"] = id, ["Zeit"] = zeit, ["Benutzer"] = benutzer, ["Aktion"] = aktion, ["Objekt"] = objekt, ["ObjektID"] = oid,
            ["Details"] = det, ["VorHash"] = vor, ["Hash"] = Hash(vor, id, zeit, benutzer, aktion, objekt, oid, det),
        });
    }

    /// <summary>Liefert 0, wenn die Kette unversehrt ist, sonst die ID des ersten fehlerhaften Eintrags.</summary>
    public static int VerifyChain()
    {
        string vor = "";
        foreach (var r in Db.AllRows("tblAudit", "ID"))
        {
            if (r.S("VorHash") != vor) return r.I("ID");
            string h = Hash(vor, r.I("ID"), r.S("Zeit"), r.S("Benutzer"), r.S("Aktion"), r.S("Objekt"), r.S("ObjektID"), r.S("Details"));
            if (h != r.S("Hash")) return r.I("ID");
            vor = h;
        }
        return 0;
    }
}
