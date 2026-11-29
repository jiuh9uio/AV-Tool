using System.Globalization;

namespace AVTool.Core;

/// <summary>Datensatz: Feldname -> Wert (Zahlen als double, Datum als DateTime, Text als string). Schlüssel ohne Beachtung der Groß-/Kleinschreibung.</summary>
public class Row : Dictionary<string, object?>
{
    public Row() : base(StringComparer.OrdinalIgnoreCase) { }

    public Row(IEnumerable<KeyValuePair<string, object?>> quelle) : base(StringComparer.OrdinalIgnoreCase)
    {
        foreach (var kv in quelle) this[kv.Key] = kv.Value;
    }

    /// <summary>Wert oder null, wenn das Feld fehlt (entspricht dict.get).</summary>
    public object? Get(string key) => TryGetValue(key, out var v) ? v : null;

    /// <summary>Text des Feldes; "" wenn es fehlt oder leer ist.</summary>
    public string S(string key)
    {
        var v = Get(key);
        return v switch
        {
            null => "",
            string s => s,
            DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => Util.Str(v),
        };
    }

    /// <summary>Zahl des Feldes; 0 wenn es fehlt.</summary>
    public double N(string key) => Util.ToNum(Get(key));

    /// <summary>Ganzzahl des Feldes (Nachkommastellen werden abgeschnitten).</summary>
    public int I(string key) => (int)Math.Truncate(N(key) + (N(key) >= 0 ? 1e-9 : -1e-9));

    /// <summary>Datum des Feldes (nur Datumsanteil) oder null.</summary>
    public DateTime? D(string key) => Util.ToDate(Get(key));

    /// <summary>Wahrheitswert wie in der Vorlage: nicht leer und nicht 0.</summary>
    public bool B(string key)
    {
        var v = Get(key);
        return v switch
        {
            null => false,
            string s => s.Length > 0,
            bool b => b,
            DateTime => true,
            _ => Util.ToNum(v) != 0,
        };
    }

    public Row Clone() => new Row(this);
}
