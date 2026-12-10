using System.IO;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace AVTool.App;

/// <summary>Zeigt eine PDF-Datei im Programm an und öffnet den Druckdialog (Druckerauswahl, Kopien, Seiten).
/// Genutzt wird die PDF-Anzeige der Chromium-Engine von Windows; es ist kein eigenes PDF-Programm nötig.</summary>
public class DruckFenster : Window
{
    private readonly WebView2 _web = new();
    private readonly string _pfad;

    public DruckFenster(string pfad, Window? besitzer)
    {
        _pfad = pfad;
        Title = "Drucken – " + Path.GetFileName(pfad);
        Width = 1000; Height = 760;
        if (besitzer != null && besitzer.IsVisible) { Owner = besitzer; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _web;
        Loaded += async (_, _) => await Starten();
    }

    private async Task Starten()
    {
        try
        {
            var ordner = Path.Combine(App.DataDir(), "webansicht");
            var env = await CoreWebView2Environment.CreateAsync(null, ordner);
            await _web.EnsureCoreWebView2Async(env);
            var core = _web.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsStatusBarEnabled = false;
            bool gezeigt = false;
            core.NavigationCompleted += async (_, e) =>
            {
                if (gezeigt || !e.IsSuccess) return;
                gezeigt = true;
                await Task.Delay(700);      // PDF-Anzeige fertig aufbauen lassen
                try { core.ShowPrintUI(CoreWebView2PrintDialogKind.Browser); } catch { /* dann über das Druckersymbol der Anzeige drucken */ }
            };
            core.Navigate(new Uri(_pfad).AbsoluteUri);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Die Datei konnte nicht zum Drucken angezeigt werden:\n" + ex.Message + "\n\nSie wird stattdessen mit dem Standardprogramm geöffnet.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_pfad) { UseShellExecute = true }); } catch { /* kein PDF-Programm */ }
            Close();
        }
    }
}
