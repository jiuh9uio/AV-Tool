using System.IO;
using System.Text.Json;
using System.Windows;
using AVTool.Core;
using AVTool.Ui;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace AVTool.App;

/// <summary>Programmfenster: zeigt die Bedienoberfläche (HTML) über die in Windows eingebaute Chromium-Engine (WebView2).
/// Kein Webserver, kein localhost: Die Dateien der Oberfläche kommen aus dem Programm selbst (eingebettete Ressourcen),
/// die Verbindung zum Rechenkern läuft über Nachrichten innerhalb des Prozesses.</summary>
public class WebFenster : Window
{
    public const string Ursprung = "https://avtool.app";
    private readonly WebView2 _web = new();
    private readonly bool _selbsttest;
    private readonly TaskCompletionSource<string> _testErgebnis = new();
    public Task<string> TestErgebnis => _testErgebnis.Task;
    public string BilderOrdner = "";

    /// <summary>Arbeitsspeicher der Anzeigeprozesse (Chromium) dieses Programms in MB.</summary>
    public double AnzeigeSpeicherMb()
    {
        double mb = 0;
        try
        {
            foreach (var pi in _web.CoreWebView2.Environment.GetProcessInfos())
                try { using var p = System.Diagnostics.Process.GetProcessById(pi.ProcessId); mb += p.WorkingSet64 / 1048576.0; } catch { /* beendet */ }
        }
        catch { /* nicht verfügbar */ }
        return mb;
    }

    public WebFenster(bool selbsttest = false)
    {
        _selbsttest = selbsttest;
        Title = "Smart Contract & Agreement Management";
        Width = 1366; Height = 800; MinWidth = 1024; MinHeight = 640;
        WindowState = selbsttest ? WindowState.Normal : WindowState.Maximized;
        Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x0F, 0x1B, 0x2D));
        try { Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/app.ico")); } catch { /* ohne Symbol */ }
        Content = _web;
        Loaded += async (_, _) => await Starten();
        // Die Oberfläche ist für 1280 Punkte Breite gestaltet; auf schmaleren Fenstern/Skalierungen wird sie passend verkleinert.
        SizeChanged += (_, _) => Anpassen();
        _web.CoreWebView2InitializationCompleted += (_, _) => Anpassen();
    }

    private void Anpassen()
    {
        try { if (_web.CoreWebView2 != null && _web.ActualWidth > 0) _web.ZoomFactor = Math.Clamp(_web.ActualWidth / 1280.0, 0.6, 1.0); } catch { /* Anzeige noch nicht bereit */ }
    }

    private async Task Starten()
    {
        try
        {
            var ordner = Path.Combine(App.DataDir(), "webansicht");
            Directory.CreateDirectory(ordner);
            var env = await CoreWebView2Environment.CreateAsync(null, ordner);
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex)
        {
            if (_selbsttest) { _testErgebnis.TrySetResult(JsonSerializer.Serialize(new { ok = false, error = "WebView2 nicht verfügbar: " + ex.Message })); return; }
            MessageBox.Show("Die Anzeigekomponente von Windows (Microsoft Edge WebView2) ist auf diesem Gerät nicht verfügbar.\n\n" +
                            "Unter Windows 11 ist sie normalerweise vorhanden. Bitte »WebView2 Runtime« von Microsoft installieren und das Programm neu starten.\n\n" + ex.Message,
                            Title, MessageBoxButton.OK, MessageBoxImage.Error);
            Close();
            return;
        }
        var core = _web.CoreWebView2;
        var s = core.Settings;
        s.AreDefaultContextMenusEnabled = false;
        s.AreDevToolsEnabled = Environment.GetEnvironmentVariable("AVTOOL_DEVTOOLS") == "1";
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsPinchZoomEnabled = false;
        s.IsSwipeNavigationEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsBuiltInErrorPageEnabled = false;

        core.AddWebResourceRequestedFilter(Ursprung + "/*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += (_, e) =>
        {
            var pfad = Uri.UnescapeDataString(new Uri(e.Request.Uri).AbsolutePath);
            if (pfad.Length <= 1) pfad = "/index.html";
            var datei = UiAssets.Get(pfad) ?? UiAssets.Get(pfad.TrimStart('/'));
            e.Response = datei is { } d
                ? core.Environment.CreateWebResourceResponse(new MemoryStream(d.Data), 200, "OK", $"Content-Type: {d.ContentType}\r\nCache-Control: no-store")
                : core.Environment.CreateWebResourceResponse(null, 404, "Not Found", "");
        };
        // Nur die eigene Oberfläche: keine fremden Seiten, keine neuen Fenster
        core.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith(Ursprung, StringComparison.OrdinalIgnoreCase)) e.Cancel = true; };
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.WebMessageReceived += async (_, e) => await Nachricht(e.WebMessageAsJson);
        core.ProcessFailed += (_, e) =>
        {
            try { Audit.LogEvent("FEHLER", "Anzeige", "", e.ProcessFailedKind.ToString()); } catch { /* ohne Protokoll */ }
            if (_selbsttest) _testErgebnis.TrySetResult(JsonSerializer.Serialize(new { ok = false, error = "Anzeigeprozess beendet: " + e.ProcessFailedKind }));
            else core.Reload();
        };
        core.Navigate(Ursprung + "/index.html" + (_selbsttest ? "?selftest=1&auto=1" : ""));
    }

    private async Task Nachricht(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return;
            if (r.TryGetProperty("selftestShot", out var shot))
            {
                var name = shot.GetString() ?? "bild";
                if (BilderOrdner.Length > 0)
                {
                    await Task.Delay(120);      // Zeichnen abwarten
                    using var f = File.Create(Path.Combine(BilderOrdner, name + ".png"));
                    await _web.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, f);
                }
                _web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { selftestShotDone = name }));
                return;
            }
            if (r.TryGetProperty("selftestResult", out var erg)) { _testErgebnis.TrySetResult(erg.GetRawText()); return; }
            var antwort = UiApi.HandleMessage(json);
            if (antwort != null) _web.CoreWebView2.PostWebMessageAsJson(antwort);
        }
        catch (Exception ex)
        {
            try { Audit.LogEvent("FEHLER", "UI", "", ex.ToString()); } catch { /* ohne Protokoll */ }
        }
    }
}
