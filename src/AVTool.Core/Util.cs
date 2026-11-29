using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace AVTool.Core;

/// <summary>Fachlicher Fehler mit verständlicher Meldung für den Benutzer.</summary>
public class AppError : Exception
{
    public AppError(string meldung) : base(meldung) { }
}

/// <summary>Hilfsfunktionen. Formatierungen sind unabhängig von Systemeinstellungen (deterministische Vertragstexte).</summary>
public static class Util
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    public static readonly string[] Wochentage = { "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag" };

    /// <summary>Textdarstellung eines Werts (Zahlen kulturunabhängig, ganzzahlige Zahlen ohne Nachkommastellen, Datum ISO).</summary>
    public static string Str(object? v)
    {
        switch (v)
        {
            case null: return "";
            case string s: return s;
            case double d:
                if (Math.Abs(d - Math.Round(d)) < 1e-9 && Math.Abs(d) < 1e15) return ((long)Math.Round(d)).ToString(Inv);
                return d.ToString("R", Inv);
            case float f: return Str((double)f);
            case decimal m: return Str((double)m);
            case DateTime dt: return dt.ToString("yyyy-MM-dd", Inv);
            case bool b: return b ? "1" : "0";
            case IFormattable fo: return fo.ToString(null, Inv);
            default: return v.ToString() ?? "";
        }
    }

    public static double ToNum(object? v)
    {
        switch (v)
        {
            case null: return 0.0;
            case bool b: return b ? 1.0 : 0.0;
            case double d: return d;
            case float f: return f;
            case int i: return i;
            case long l: return l;
            case short sh: return sh;
            case byte by: return by;
            case decimal m: return (double)m;
        }
        string s = v.ToString() ?? "";
        if (s.Length == 0) return 0.0;
        s = s.Trim().Replace("€", "").Replace("%", "").Replace(" ", "");
        if (s.Contains(',')) s = s.Replace(".", "").Replace(",", ".");
        var m2 = Regex.Match(s, @"^-?[0-9]+(\.[0-9]+)?");
        return m2.Success ? double.Parse(m2.Value, NumberStyles.Float, Inv) : 0.0;
    }

    /// <summary>Liefert das Datum oder null. Akzeptiert DateTime, ISO-Text, TT.MM.JJJJ.</summary>
    public static DateTime? ToDate(object? v)
    {
        switch (v)
        {
            case null: return null;
            case DateTime dt: return dt.Date;
            case DateOnly d: return d.ToDateTime(TimeOnly.MinValue);
        }
        string s = (v.ToString() ?? "").Trim();
        if (s.Length == 0) return null;
        s = s.Split(' ')[0];
        try
        {
            if (s.Contains('.'))
            {
                var p = s.Split('.');
                if (p.Length != 3) return null;
                int d = int.Parse(p[0].Trim(), Inv), m = int.Parse(p[1].Trim(), Inv), y = int.Parse(p[2].Trim(), Inv);
                if (y < 100) y += 2000;
                return new DateTime(y, m, d);
            }
            if (s.Contains('-'))
            {
                var p = s.Split('-');
                if (p.Length != 3) return null;
                int y = int.Parse(p[0].Trim(), Inv), m = int.Parse(p[1].Trim(), Inv), d = int.Parse(p[2].Trim(), Inv);
                return new DateTime(y, m, d);
            }
        }
        catch (Exception e) when (e is FormatException or ArgumentOutOfRangeException or OverflowException)
        {
            return null;
        }
        return null;
    }

    public static string FmtDate(object? v)
    {
        var d = ToDate(v);
        return d.HasValue ? d.Value.ToString("dd.MM.yyyy", Inv) : "";
    }

    public static string IsoStamp(DateTime? dt = null) => (dt ?? DateTime.Now).ToString("yyyy-MM-dd HH:mm:ss", Inv);

    public static string FileStamp(DateTime? dt = null) => (dt ?? DateTime.Now).ToString("yyyyMMdd_HHmmss", Inv);

    public static double Round2(double x) => Math.Floor(x * 100 + 0.5 + 1e-7) / 100;

    public static string FmtNum(double d, int dec = 2)
    {
        bool neg = d < 0;
        d = Math.Abs(d);
        long f = 1;
        for (int i = 0; i < dec; i++) f *= 10;
        long n = (long)Math.Floor(d * f + 0.5 + 1e-7);
        long ip = n / f, fp = n % f;
        string s = ip.ToString("#,0", Inv).Replace(",", ".");
        if (dec > 0) s += "," + fp.ToString(Inv).PadLeft(dec, '0');
        return (neg && n > 0 ? "-" : "") + s;
    }

    public static string FmtEuro(double d) => FmtNum(d, 2) + " €";

    public static string FmtPct(double d)
    {
        if (Math.Abs(d - Math.Round(d)) < 0.005) return ((long)Math.Round(d)).ToString(Inv) + " %";
        return FmtNum(d, 1) + " %";
    }

    public static int Ceil(double x) => Math.Max(0, (int)Math.Ceiling(x - 1e-7));

    public static double RoundUp(double x, double schritt)
    {
        if (x <= 0) return 0.0;
        return Math.Ceiling((x - 1e-7) / schritt) * schritt;
    }

    /// <summary>'18:30' -> Minuten seit Mitternacht; -1 wenn ungültig.</summary>
    public static int TimeMin(object? zeit)
    {
        string s = Str(zeit).Trim().Replace(".", ":");
        if (s.Length == 0) return -1;
        if (!s.Contains(':')) s += ":00";
        var p = s.Split(':');
        if (!int.TryParse(p[0].Trim(), NumberStyles.Integer, Inv, out int h) || !int.TryParse(p[1].Trim(), NumberStyles.Integer, Inv, out int m)) return -1;
        if (h > 24 || m > 59) return -1;
        return h * 60 + m;
    }

    public static double DauerStd(object? von, object? bis)
    {
        int a = TimeMin(von), b = TimeMin(bis);
        if (a < 0 || b < 0) return 0.0;
        if (b <= a) b += 1440;
        return (b - a) / 60.0;
    }

    public static bool InList(object? wert, string? liste, char sep = '|')
    {
        if (string.IsNullOrEmpty(liste)) return false;
        string w = Str(wert).Trim().ToLowerInvariant();
        foreach (var x in liste.Split(sep))
            if (x.Trim().ToLowerInvariant() == w) return true;
        return false;
    }

    public static bool HasAny(string text, string begriffe)
    {
        string t = text.ToLowerInvariant();
        foreach (var b in begriffe.Split('|'))
            if (b.Length > 0 && t.Contains(b.ToLowerInvariant(), StringComparison.Ordinal)) return true;
        return false;
    }

    public static bool HasAll(string text, string begriffe)
    {
        string t = text.ToLowerInvariant();
        foreach (var b in begriffe.Split('|'))
            if (!t.Contains(b.ToLowerInvariant(), StringComparison.Ordinal)) return false;
        return true;
    }

    /// <summary>Größte Zahl, die unmittelbar vor einem Prozentzeichen steht.</summary>
    public static double MaxPercent(string text)
    {
        double best = 0.0;
        foreach (Match m in Regex.Matches(text, @"([0-9]+(?:,[0-9]+)?)[  ]*%"))
            best = Math.Max(best, ToNum(m.Groups[1].Value));
        return best;
    }

    /// <summary>Deutscher Name des Wochentags.</summary>
    public static string Wochentag(DateTime d) => Wochentage[WochentagNr(d) - 1];

    /// <summary>1 = Montag ... 7 = Sonntag.</summary>
    public static int WochentagNr(DateTime d) => ((int)d.DayOfWeek + 6) % 7 + 1;

    public static string SafeName(object? s) => Regex.Replace(Str(s), "[\\\\/:*?\"<>|]", "_").Trim();

    public static string Sha256Text(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    public static string Sha256File(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(f)).ToLowerInvariant();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return "";
        }
    }

    public static string Nz(object? v, string ersatz = "")
    {
        if (v == null) return ersatz;
        string s = Str(v);
        return s.Length == 0 ? ersatz : s;
    }

    /// <summary>Zahl als Text: ganzzahlig ohne Nachkommastellen, sonst deutsches Dezimalformat.</summary>
    public static string NStr(object? x)
    {
        double d = ToNum(x);
        if (Math.Abs(d - Math.Round(d)) < 1e-9) return ((long)Math.Round(d)).ToString(Inv);
        return FmtNum(d, 2).TrimEnd('0').TrimEnd(',');
    }
}
