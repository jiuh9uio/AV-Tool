namespace AVTool.Core;

/// <summary>Ordnerstruktur der lokalen Dokumentenablage.</summary>
public static class Paths
{
    public static readonly string[] Bereiche =
    {
        "Kunden", "Absprachen", "Angebote", "Vertragsentwürfe", "Unterzeichnete Verträge", "Vertragsnachträge",
        "Stornierungen", "Rechtsdatenbank", "Vorlagen", "Versandprotokolle", "Datensicherungen",
    };

    private static string? _tmp;

    public static string BasePath()
    {
        string p = Db.Cfg("PFAD_BASIS");
        if (p.Length == 0)
        {
            if (Db.Path == null || Db.Path == ":memory:")
            {
                if (_tmp == null)
                {
                    _tmp = Path.Combine(Path.GetTempPath(), "avtool_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                    Directory.CreateDirectory(_tmp);
                }
                p = _tmp;
            }
            else
            {
                p = Path.GetDirectoryName(Path.GetFullPath(Db.Path)) ?? "";
            }
        }
        string q = p.TrimEnd('/', '\\');
        if (q.Length > 0) p = q;
        return Path.Combine(p, "Vertragsmanagement");
    }

    /// <summary>Legt die Ordnerstruktur an (idempotent).</summary>
    public static void EnsureFolders()
    {
        string b = BasePath();
        if (b.ToLowerInvariant().StartsWith("http"))
            throw new AppError("Der Basisordner liegt in einem Cloud-Ordner. Bitte unter Einstellungen > Pfade einen lokalen Basisordner (PFAD_BASIS) eintragen.");
        Directory.CreateDirectory(b);
        foreach (var x in Bereiche) Directory.CreateDirectory(Path.Combine(b, x));
    }

    public static string BereichsOrdner(string bereich)
    {
        EnsureFolders();
        return Path.Combine(BasePath(), bereich);
    }

    public static string VorgangsOrdnerName(string vid, string bereich) => Path.Combine(BasePath(), bereich, Util.SafeName(vid));

    public static string VorgangsOrdner(string vid, string bereich)
    {
        EnsureFolders();
        string p = VorgangsOrdnerName(vid, bereich);
        Directory.CreateDirectory(p);
        return p;
    }

    /// <summary>Alle Dateien eines Vorgangs über alle Bereiche: Liste vollständiger Pfade.</summary>
    public static List<string> ListFiles(string vid, string suche = "")
    {
        var res = new List<string>();
        foreach (var b in Bereiche)
        {
            string p = VorgangsOrdnerName(vid, b);
            if (!Directory.Exists(p)) continue;
            foreach (var full in Directory.GetFiles(p).OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal))
            {
                string f = Path.GetFileName(full);
                if (string.IsNullOrEmpty(suche) || f.ToLowerInvariant().Contains(suche.ToLowerInvariant())) res.Add(full);
            }
        }
        return res;
    }
}
