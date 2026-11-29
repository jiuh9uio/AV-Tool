using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AVTool.App.Dialogs;
using AVTool.Core;

namespace AVTool.App;

/// <summary>Auswahlfeld zum Antippen: sieht aus wie ein Eingabefeld, oeffnet aber eine Touch-Auswahl statt der Tastatur.</summary>
public abstract class PickField : Button
{
    public event Action? Changed;
    protected PickField()
    {
        Style = Ui.Style("BtnPick");
        Click += (_, _) => Ui.Guard(() => { if (Pick()) { Show(); Changed?.Invoke(); } });
    }
    protected abstract bool Pick();
    protected abstract void Show();
    protected void SetText(string text, string leer)
    {
        Content = text.Length > 0 ? text : leer;
        Foreground = text.Length > 0 ? Ui.Brush("Ink") : Ui.Brush("InkMuted");
    }
}

public class TimeField : PickField
{
    private string _v = "";
    public string Value { get => _v; set { _v = value ?? ""; Show(); } }
    public TimeField() { Show(); }
    protected override void Show() => SetText(_v.Length > 0 ? _v + " Uhr" : "", "Uhrzeit wählen");
    protected override bool Pick() { var d = new TimeDialog(_v); if (d.ShowDialog() != true) return false; _v = d.Value; return true; }
}

public class DateField : PickField
{
    private DateTime? _v;
    public DateTime? Value { get => _v; set { _v = value; Show(); } }
    public DateField() { Show(); }
    protected override void Show() => SetText(_v.HasValue ? _v.Value.ToString("ddd, dd.MM.yyyy", new System.Globalization.CultureInfo("de-DE")) : "", "Datum wählen");
    protected override bool Pick() { var d = new DateDialog(_v); if (d.ShowDialog() != true) return false; _v = d.Value; return true; }
}

/// <summary>Zahl (z. B. Preis) ueber einen Ziffernblock.</summary>
public class NumField : PickField
{
    private double _v;
    public string Titel = "Zahl eingeben";
    public string Einheit = "";
    public int Dezimal = 2;
    public double Value { get => _v; set { _v = value; Show(); } }
    public NumField() { Show(); }
    protected override void Show() => SetText(_v != 0 ? Util.FmtNum(_v, Dezimal) + (Einheit.Length > 0 ? " " + Einheit : "") : "", "antippen");
    protected override bool Pick() { var d = new NumDialog(Titel, _v, Dezimal > 0); if (d.ShowDialog() != true) return false; _v = d.Value; return true; }
}

/// <summary>Zahlenfeld mit grossen Minus-/Plus-Schaltflaechen; Antippen der Zahl oeffnet den Ziffernblock.</summary>
public class Stepper : Grid
{
    private readonly Button _box = new() { MinWidth = 70 };
    private int _v;
    public int Step { get; set; } = 1;
    public int Max { get; set; } = 100000;
    public string Titel = "Anzahl";
    public event Action? Changed;

    public Stepper()
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var minus = new Button { Content = "–", MinWidth = 52, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(0), FontSize = 22 };
        var plus = new Button { Content = "+", MinWidth = 52, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(0), FontSize = 22 };
        minus.Click += (_, _) => { Value = Math.Max(0, Value - Step); Changed?.Invoke(); };
        plus.Click += (_, _) => { Value = Math.Min(Max, Value + Step); Changed?.Invoke(); };
        _box.Style = Ui.Style("BtnPick");
        _box.HorizontalContentAlignment = HorizontalAlignment.Center;
        _box.Margin = new Thickness(0);
        _box.Click += (_, _) => Ui.Guard(() =>
        {
            var d = new NumDialog(Titel, _v, false);
            if (d.ShowDialog() == true) { Value = (int)Math.Min(Max, Math.Max(0, Math.Round(d.Value))); Changed?.Invoke(); }
        });
        SetColumn(minus, 0); SetColumn(_box, 1); SetColumn(plus, 2);
        Children.Add(minus); Children.Add(_box); Children.Add(plus);
        Value = 0;
    }

    public int Value { get => _v; set { _v = value; _box.Content = value.ToString(); } }
}
