using System.Reflection;

namespace AVTool.Ui;

/// <summary>Liefert die eingebetteten Dateien der Oberfläche (wwwroot) aus dem Arbeitsspeicher.</summary>
public static class UiAssets
{
    private static readonly Lazy<Dictionary<string, string>> Namen = new(() =>
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in typeof(UiAssets).Assembly.GetManifestResourceNames())
        {
            var k = n.Replace('\\', '/');
            if (k.StartsWith("wwwroot/", StringComparison.OrdinalIgnoreCase)) d[k["wwwroot/".Length..]] = n;
        }
        return d;
    });
    private static readonly Dictionary<string, byte[]> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static IEnumerable<string> Paths => Namen.Value.Keys;

    public static string ContentType(string path) => System.IO.Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" or ".mjs" => "text/javascript; charset=utf-8",
        ".json" => "application/json; charset=utf-8",
        ".svg" => "image/svg+xml",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".ico" => "image/x-icon",
        _ => "application/octet-stream",
    };

    /// <summary>Datei der Oberfläche. path relativ zu wwwroot ("" oder "/" = index.html); Abfrageteil (?…) wird ignoriert.
    /// null = nicht vorhanden.</summary>
    public static (byte[] Data, string ContentType)? Get(string path)
    {
        path = (path ?? "").Replace('\\', '/');
        var q = path.IndexOfAny(new[] { '?', '#' });
        if (q >= 0) path = path[..q];
        path = path.TrimStart('/');
        if (path.Length == 0) path = "index.html";
        if (path.Contains("..")) return null;
        lock (Cache)
        {
            if (!Cache.TryGetValue(path, out var data))
            {
                if (!Namen.Value.TryGetValue(path, out var name)) return null;
                using var s = typeof(UiAssets).Assembly.GetManifestResourceStream(name);
                if (s == null) return null;
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                Cache[path] = data = ms.ToArray();
            }
            return (data, ContentType(path));
        }
    }
}
