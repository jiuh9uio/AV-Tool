using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AVTool.Core;

namespace AVTool.App.Dialogs;

/// <summary>Gemeinsamer Rahmen aller Dialoge: abgerundete Karte mit Schatten, Titel, Inhalt, Schaltflaechenzeile.</summary>
public class DialogBase : Window
{
    protected readonly DockPanel Root = new();
    protected readonly StackPanel Buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, -8, 0) };

    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => Leistung.Schnellmodus ? new LeerPeer(this) : base.OnCreateAutomationPeer();

    public DialogBase(string titel, double width, double height = double.NaN)
    {
        // Kein transparentes Fenster: transparente Fenster zeichnet Windows ohne Grafikbeschleunigung (ruckelt, v. a. beim Unterschreiben).
        WindowStyle = WindowStyle.None;
        Background = Ui.Brush("Surface");
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        Width = width + 58;
        if (double.IsNaN(height)) SizeToContent = SizeToContent.Height; else Height = height + 50;
        FontFamily = Ui.Res<FontFamily>("Ui");
        var main = Application.Current.MainWindow;
        if (main != null && main.IsVisible && main != this) { Owner = main; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Ui.TouchTuning(this);
        SourceInitialized += (_, _) => RoundCorners();
        var card = new Border { Background = Ui.Brush("Surface"), BorderBrush = Ui.Brush("LineStrong"), BorderThickness = new Thickness(1), Padding = new Thickness(28, 24, 28, 24) };
        var t = Ui.Text(titel, "H1");
        t.FontSize = 24;
        t.Margin = new Thickness(0, 0, 0, 14);
        t.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        DockPanel.SetDock(t, Dock.Top);
        DockPanel.SetDock(Buttons, Dock.Bottom);
        Root.Children.Add(t);
        Root.Children.Add(Buttons);
        card.Child = Root;
        Content = card;
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { DialogResult = false; } };
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>Abgerundete Ecken und Schatten zeichnet Windows 11 selbst (grafikbeschleunigt).</summary>
    private void RoundCorners()
    {
        try
        {
            var h = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var rund = 2;   // DWMWCP_ROUND
            DwmSetWindowAttribute(h, 33, ref rund, sizeof(int));
        }
        catch { /* aeltere Windows-Versionen: eckiges Fenster */ }
    }

    protected void SetBody(UIElement body) => Root.Children.Add(body);
    protected void Ok() => DialogResult = true;
    protected void Cancel() => DialogResult = false;
}

public class MessageDialog : DialogBase
{
    public MessageDialog(string titel, string text, bool frage, bool warnung = false) : base(titel, 560)
    {
        var tb = Ui.Text(text);
        tb.FontSize = 16;
        SetBody(new ScrollViewer { Content = tb, MaxHeight = 460, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        if (frage)
        {
            Buttons.Children.Add(Ui.Btn("Nein", Cancel, null, 130));
            Buttons.Children.Add(Ui.Btn("Ja", Ok, "BtnPrimary", 150));
        }
        else Buttons.Children.Add(Ui.Btn("OK", Ok, warnung ? "BtnDark" : "BtnPrimary", 150));
    }
}

public class InputDialog : DialogBase
{
    private readonly TextBox? _text;
    private readonly PasswordBox? _pw;
    public string Value => (_pw != null ? _pw.Password : _text!.Text).Trim();

    public InputDialog(string titel, string frage, bool einzeilig, bool passwort) : base(titel, 600)
    {
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(frage, "Hint"));
        if (passwort) { _pw = new PasswordBox { Margin = new Thickness(0, 10, 0, 0) }; sp.Children.Add(_pw); }
        else
        {
            _text = new TextBox { Margin = new Thickness(0, 10, 0, 0) };
            if (!einzeilig) { _text.Style = Ui.Style("Area"); _text.MinHeight = 130; }
            sp.Children.Add(_text);
        }
        SetBody(sp);
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, null, 130));
        Buttons.Children.Add(Ui.Btn("OK", Ok, "BtnPrimary", 150));
        Loaded += (_, _) => { if (_pw != null) _pw.Focus(); else _text!.Focus(); };
    }
}

public class TextDialog : DialogBase
{
    public TextDialog(string titel, string text) : base(titel, 900, 640)
    {
        SetBody(new TextBox { Text = text, IsReadOnly = true, Style = Ui.Style("Area"), FontSize = 14.5 });
        Buttons.Children.Add(Ui.Btn("Schließen", Ok, "BtnPrimary", 160));
    }
}

/// <summary>Ziffernblock fuer Anmeldung und PIN-Abfragen.</summary>
public class PinDialog : DialogBase
{
    private readonly ComboBox _user;
    private readonly PasswordBox _pin = new();
    private readonly bool _login;

    public PinDialog(string titel, string? festerBenutzer = null, bool login = false) : base(login ? "Willkommen" : titel, login ? 800 : 400)
    {
        _login = login;
        var sp = new StackPanel();
        if (login)
        {
            var img = new Image { Source = Ui.Logo(), Width = 84, Height = 84, Margin = new Thickness(0, 0, 0, 10), HorizontalAlignment = HorizontalAlignment.Left };
            sp.Children.Add(img);
            sp.Children.Add(Ui.Text("Smart Contract & Agreement Management", "Hint"));
        }
        _user = Ui.Combo(Db.AllRows("tblBenutzer").Where(u => u.N("Aktiv") == 1).Select(u => u.S("Name")));
        if (festerBenutzer != null) { Ui.SetCombo(_user, festerBenutzer); _user.IsEnabled = false; } else _user.SelectedIndex = 0;
        sp.Children.Add(Ui.Field("Benutzer", _user));
        sp.Children.Add(Ui.Field("PIN", _pin));
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(-5, 0, 9, 0) };
        foreach (var z in new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9" })
            grid.Children.Add(Key(z, () => _pin.Password += z));
        grid.Children.Add(Key("⌫", () => { if (_pin.Password.Length > 0) _pin.Password = _pin.Password[..^1]; }));
        grid.Children.Add(Key("0", () => _pin.Password += "0"));
        var ok = Key("OK", Confirm);
        ok.Style = Ui.Style("BtnPrimary"); ok.MinHeight = 68; ok.Margin = new Thickness(5); ok.FontSize = 20;
        grid.Children.Add(ok);
        sp.Children.Add(grid);
        if (login)
        {
            // Startbild: Absprachen werden zum unterzeichneten Vertrag
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(372) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var bild = new Border
            {
                CornerRadius = new CornerRadius(16), MinHeight = 490,
                Background = new ImageBrush(Ui.Bild("start.png", 760)) { Stretch = Stretch.UniformToFill }
            };
            var claim = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(22, 0, 22, 20) };
            claim.Children.Add(new TextBlock { Text = "Von der Absprache zum Vertrag", Foreground = Brushes.White, FontSize = 19, FontWeight = FontWeights.SemiBold, FontFamily = Ui.Res<FontFamily>("UiDisplay") });
            claim.Children.Add(new TextBlock { Text = "Beraten, kalkulieren, prüfen, unterschreiben.", Foreground = new SolidColorBrush(Color.FromRgb(0xD7, 0xDE, 0xEA)), FontSize = 13.5, Margin = new Thickness(0, 2, 0, 0) });
            bild.Child = claim;
            g.Children.Add(bild);
            Grid.SetColumn(sp, 2);
            g.Children.Add(sp);
            SetBody(g);
        }
        else SetBody(sp);
        Buttons.Children.Add(Ui.Btn(login ? "Beenden" : "Abbrechen", Cancel, "BtnGhost", 130));
        _pin.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Ui.Guard(Confirm); };
    }

    private static Button Key(string t, Action a)
    {
        var b = Ui.Btn(t, a, "BtnKey");
        return b;
    }

    private void Confirm()
    {
        var name = Ui.ComboText(_user);
        var ok = _login ? Security.Login(name, _pin.Password) : Security.CheckPin(name, _pin.Password);
        if (ok) { Ok(); return; }
        _pin.Password = "";
        Ui.Warn(_login ? "Anmeldung fehlgeschlagen. Bitte Benutzer und PIN prüfen." : "PIN falsch.");
    }

    public static bool Confirm(string benutzer) => Ui.TestMode || new PinDialog("Kundenmodus verlassen", benutzer).ShowDialog() == true;
}

/// <summary>Unterschrift mit Finger oder Stift (WPF-Tinte, druckempfindlich).</summary>
public class SignatureDialog : DialogBase
{
    private readonly InkCanvas _ink = new() { Background = Brushes.White, MinHeight = 260 };
    private readonly TextBox _name = new();
    private readonly int _cid;
    private readonly string _rolle;

    public SignatureDialog(int cid, string rolle) : base("Unterschrift " + (rolle == "KUNDE" ? "Auftraggeber" : "Unternehmensvertreter"), 900)
    {
        _cid = cid; _rolle = rolle;
        var c = Contract.GetContract(cid);
        var k = Agreement.KundeOf(c.S("VorgangID"));
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text($"{c.S("Art")} Version {c.I("Version")} zu Vorgang {c.S("VorgangID")}. Mit der Unterschrift wird der Vertrag in der angezeigten Fassung angenommen. Bitte mit Finger oder Stift im weißen Feld unterschreiben.", "Hint"));
        if (rolle == "KUNDE")
        {
            var n = (k.S("Vorname") + " " + k.S("Nachname")).Trim();
            if (k.S("Firma").Length > 0 && n.Length > 0) n += $" (für {k.S("Firma")})";
            _name.Text = n;
        }
        else _name.Text = Security.UserName;
        var f = Ui.Field("Name des Unterzeichnenden", _name);
        f.Margin = new Thickness(0, 12, 0, 12);
        sp.Children.Add(f);
        _ink.DefaultDrawingAttributes = new DrawingAttributes { Color = Color.FromRgb(20, 20, 90), Width = 3, Height = 3, FitToCurve = true, IgnorePressure = false };
        var frame = new Border { BorderBrush = Ui.Brush("LineStrong"), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(14), ClipToBounds = true };
        var g = new Grid();
        g.Children.Add(_ink);
        g.Children.Add(new Border { Height = 1, Background = Ui.Brush("LineStrong"), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(40, 0, 40, 60), IsHitTestVisible = false });
        g.Children.Add(new TextBlock { Text = "✕", Foreground = Ui.Brush("InkMuted"), FontSize = 18, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(44, 0, 0, 66), IsHitTestVisible = false });
        frame.Child = g;
        sp.Children.Add(frame);
        SetBody(sp);
        var clear = Ui.Btn("Löschen und wiederholen", () => _ink.Strokes.Clear(), null, 220);
        Buttons.Children.Add(clear);
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 130));
        Buttons.Children.Add(Ui.Btn("Unterschrift übernehmen", Accept, "BtnPrimary", 250));
    }

    /// <summary>Fuer den Selbsttest: fuegt einen Strich hinzu.</summary>
    public void AddStroke(IEnumerable<Point> pts) => _ink.Strokes.Add(new Stroke(new StylusPointCollection(pts.Select(p => new StylusPoint(p.X, p.Y))), _ink.DefaultDrawingAttributes));

    public void Accept()
    {
        if (_ink.Strokes.Count == 0) throw new AppError("Die Unterschrift ist leer.");
        SignatureStore.Save(_cid, _rolle, _name.Text.Trim(), RenderPng(_ink.Strokes), InkBytes(_ink.Strokes));
        if (IsVisible && System.Windows.Interop.ComponentDispatcher.IsThreadModal) Ok();
    }

    public static byte[] InkBytes(StrokeCollection strokes)
    {
        using var ms = new MemoryStream();
        strokes.Save(ms);
        return ms.ToArray();
    }

    /// <summary>Rendert die Striche freigestellt (transparenter Hintergrund) als PNG.</summary>
    public static byte[] RenderPng(StrokeCollection strokes)
    {
        var b = strokes.GetBounds();
        const double pad = 8, scale = 2;
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-b.X + pad, -b.Y + pad));
            strokes.Draw(dc);
        }
        var rtb = new RenderTargetBitmap((int)Math.Ceiling((b.Width + 2 * pad) * scale), (int)Math.Ceiling((b.Height + 2 * pad) * scale), 96, 96, PixelFormats.Pbgra32);
        rtb.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}

public class MailDialog : DialogBase
{
    private readonly TextBox _an = new(), _cc = new(), _betreff = new(), _text = new();
    private readonly string _vid, _anhang;
    private readonly int _cid;

    public MailDialog(string vid, int cid, string vorlage, string anhang) : base("E-Mail an den Kunden", 820)
    {
        _vid = vid; _cid = cid; _anhang = anhang;
        _an.Text = Agreement.KundeOf(vid).S("Email");
        _cc.Text = Db.Cfg("MAIL_KOPIE_AN");
        _betreff.Text = Mail.RenderTemplate(vorlage, vid, cid, true);
        _text.Style = Ui.Style("Area");
        _text.MinHeight = 250;
        _text.Text = Mail.RenderTemplate(vorlage, vid, cid, false);
        var sp = new StackPanel();
        sp.Children.Add(Ui.Field("An", _an));
        sp.Children.Add(Ui.Field("Blindkopie an das Unternehmen", _cc));
        sp.Children.Add(Ui.Field("Betreff", _betreff));
        sp.Children.Add(Ui.Field("Nachricht", _text));
        sp.Children.Add(Ui.Text($"Anhang: {(anhang.Length > 0 ? Path.GetFileName(anhang) : "(keiner)")}     Versandweg: {Db.Cfg("MAIL_WEG")}", "Hint"));
        SetBody(sp);
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 130));
        Buttons.Children.Add(Ui.Btn("In Warteschlange legen", () => Send(false), null, 220));
        Buttons.Children.Add(Ui.Btn("Jetzt senden", () => Send(true), "BtnPrimary", 190));
    }

    private void Send(bool sofort)
    {
        var id = Mail.Enqueue(_vid, _cid, _an.Text.Trim(), _cc.Text.Trim(), _betreff.Text, _text.Text.Replace("\r\n", "\n"), _anhang);
        if (!sofort) Ui.Info("E-Mail in die Warteschlange gelegt.");
        else if (Mail.SendOne(id)) Ui.Info($"E-Mail wurde übergeben ({Db.Cfg("MAIL_WEG")}). Versandzeitpunkt und Status sind in der Vorgangsakte dokumentiert.");
        else Ui.Info("Der Versand ist fehlgeschlagen. Die E-Mail bleibt in der lokalen Warteschlange und kann später erneut gesendet werden.\n\n" + Db.Get("tblVersand", id)!.S("Fehler"));
        Ok();
    }
}

public class NoteDialog : DialogBase
{
    private readonly TextBox _betreff = new(), _inhalt = new();
    private readonly CheckBox _rel = new() { Content = "Vertragsrelevante Absprache" };
    private readonly string _vid, _typ;

    public NoteDialog(string vid, string typ) : base(typ + " dokumentieren", 680)
    {
        _vid = vid; _typ = typ;
        _inhalt.Style = Ui.Style("Area");
        _inhalt.MinHeight = 190;
        _rel.IsChecked = typ is "Telefonat" or "Aushandlung" or "Gesprächsnotiz";
        var sp = new StackPanel();
        sp.Children.Add(Ui.Field("Betreff", _betreff));
        sp.Children.Add(Ui.Field(typ == "Aushandlung" ? "Verhandlungsverlauf (Wunsch des Kunden, besprochene Alternativen, Ergebnis)" : "Inhalt", _inhalt));
        sp.Children.Add(_rel);
        SetBody(sp);
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 130));
        Buttons.Children.Add(Ui.Btn("Speichern", Save, "BtnPrimary", 180));
    }

    private void Save()
    {
        if (_betreff.Text.Trim().Length == 0) throw new AppError("Bitte einen Betreff angeben.");
        Agreement.AddJournal(_vid, _typ, _betreff.Text.Trim(), _inhalt.Text.Replace("\r\n", "\n"), _rel.IsChecked == true ? 1 : 0);
        Ok();
    }
}

/// <summary>Individueller Preis einer Position mit Anzeige der unverbindlichen Preisempfehlung.</summary>
public class PriceDialog : DialogBase
{
    private readonly TextBox _preis = new() { FontSize = 24, TextAlignment = TextAlignment.Right };
    public double Netto => Util.ToNum(_preis.Text);

    public PriceDialog(Row pos, bool b2c) : base("Preis anpassen", 460)
    {
        var info = Catalog.PreisInfo(pos);
        var f = b2c ? 1 + pos.N("UStSatz") / 100 : 1;
        var sp = new StackPanel();
        sp.Children.Add(Ui.Text(pos.S("Bezeichnung"), "H2"));
        sp.Children.Add(Ui.Text($"Unverbindliche Preisempfehlung: {Util.FmtEuro(info.N("UVP") * f)} {(b2c ? "inkl. USt" : "netto")} je {pos.S("Einheit")}", "Hint"));
        if (Security.Can("INTERN_SEHEN"))
            sp.Children.Add(Ui.Text($"Intern: Selbstkosten {Util.FmtEuro(pos.N("SelbstkostenEinheit"))} netto, aktuelle Marge {Util.FmtPct(info.N("Marge"))}", "Hint"));
        _preis.Text = Util.FmtNum(pos.N("EinzelNetto") * f, 2);
        var fld = Ui.Field(b2c ? "Vereinbarter Preis inkl. USt" : "Vereinbarter Preis netto", _preis);
        fld.Margin = new Thickness(0, 14, 0, 0);
        sp.Children.Add(fld);
        _factor = f;
        SetBody(sp);
        Buttons.Children.Add(Ui.Btn("Empfehlung übernehmen", () => { _preis.Text = Util.FmtNum(info.N("UVP") * f, 2); }, null));
        Buttons.Children.Add(Ui.Btn("Abbrechen", Cancel, "BtnGhost", 120));
        Buttons.Children.Add(Ui.Btn("Übernehmen", Ok, "BtnPrimary", 150));
    }

    private readonly double _factor;
    public double NettoWert => Util.Round2(Util.ToNum(_preis.Text) / _factor);
}
