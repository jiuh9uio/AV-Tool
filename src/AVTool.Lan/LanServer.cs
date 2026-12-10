using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AVTool.Core;
using AVTool.Ui;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using QRCoder;

namespace AVTool.Lan;

/// <summary>Zugriff im eigenen Netzwerk: Die Oberfläche wird zusätzlich über einen eingebauten Webserver angeboten,
/// damit sie auf einem iPad oder Handy im selben WLAN im Browser bedient werden kann. Standardmäßig aus.
/// Erreichbar nur mit dem Zugangscode aus dem QR-Code (wird als Cookie gemerkt). Die Verbindung ist unverschlüsselt (http) -
/// nur im eigenen, geschützten WLAN verwenden.</summary>
public sealed class LanServer : IAsyncDisposable
{
    private WebApplication? _app;
    public int Port { get; private set; }
    public string Code { get; }
    public bool Laeuft => _app != null;

    /// <summary>Dateien, die ein entfernter Aufruf »öffnen« wollte: Sie werden dem Gerät als Download angeboten.</summary>
    private readonly ConcurrentDictionary<string, (string Pfad, DateTime Bis)> _dateien = new();

    /// <summary>Kennzeichnet den laufenden Aufruf als Fernaufruf (vom iPad/Handy) und sammelt zu öffnende Dateien.</summary>
    [ThreadStatic] public static List<string>? Fern;

    public LanServer(string code) => Code = code;

    public static string NeuerCode() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public async Task StartAsync(int wunschPort)
    {
        Exception? letzter = null;
        for (int p = wunschPort; p < wunschPort + 10; p++)
        {
            try
            {
                var b = WebApplication.CreateSlimBuilder();
                b.Logging.ClearProviders();
                int port = p;
                b.WebHost.ConfigureKestrel(o => { o.ListenAnyIP(port); o.Limits.MaxRequestBodySize = 25 * 1024 * 1024; o.AddServerHeader = false; });
                var app = b.Build();
                app.Run(Bearbeiten);
                await app.StartAsync();
                _app = app; Port = p;
                return;
            }
            catch (Exception ex) { letzter = ex; }
        }
        throw new AppError("Der Zugriff im Netzwerk konnte nicht gestartet werden (kein freier Anschluss ab " + wunschPort + "): " + letzter?.Message);
    }

    public async ValueTask DisposeAsync()
    {
        var a = _app; _app = null;
        if (a != null) { try { using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2)); await a.StopAsync(cts.Token); } catch { /* beim Beenden */ } await a.DisposeAsync(); }
    }

    private bool CodeOk(string? c)
    {
        if (string.IsNullOrEmpty(c)) return false;
        var a = Encoding.UTF8.GetBytes(c); var b = Encoding.UTF8.GetBytes(Code);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    private const string Gesperrt = "<!doctype html><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>Zugang</title>"
        + "<body style=\"font-family:system-ui,sans-serif;margin:12vh 8vw;color:#16233f\"><h2>Kein Zugang</h2><p>Bitte den QR-Code im Programm scannen: "
        + "<b>Einstellungen &gt; Zugriff vom iPad oder Handy</b>.</p></body>";

    private async Task Bearbeiten(HttpContext ctx)
    {
        var req = ctx.Request; var res = ctx.Response;
        res.Headers["X-Content-Type-Options"] = "nosniff";
        res.Headers["Referrer-Policy"] = "no-referrer";
        res.Headers["Cache-Control"] = "no-store";
        var pfad = req.Path.Value ?? "/";

        // Anmeldung über den Link aus dem QR-Code: Code als Cookie merken, dann ohne Code in der Adresse weiter
        if (req.Query.TryGetValue("k", out var k))
        {
            if (!CodeOk(k)) { await Task.Delay(400); res.StatusCode = 403; res.ContentType = "text/html; charset=utf-8"; await res.WriteAsync(Gesperrt); return; }
            res.Cookies.Append("avk", Code, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict, MaxAge = TimeSpan.FromDays(365), Path = "/" });
            res.Redirect("/");
            return;
        }
        // Das Symbol für »Zum Home-Bildschirm« ruft iOS teils ohne Cookie ab; es enthält nichts Vertrauliches.
        bool symbol = HttpMethods.IsGet(req.Method) && pfad == "/img/icon-180.png";
        if (!symbol && !CodeOk(req.Cookies["avk"]))
        {
            res.StatusCode = 403;
            if (pfad == "/api") { res.ContentType = "application/json; charset=utf-8"; await res.WriteAsync("{\"ok\":false,\"kind\":\"auth\",\"error\":\"Kein Zugang mehr. Bitte den QR-Code im Programm neu scannen.\"}"); }
            else { res.ContentType = "text/html; charset=utf-8"; await res.WriteAsync(Gesperrt); }
            return;
        }

        if (pfad == "/api")
        {
            if (!HttpMethods.IsPost(req.Method)) { res.StatusCode = 405; return; }
            // Nur Aufrufe der eigenen Seite (kein fremdes Formular einer anderen Webseite)
            var origin = req.Headers.Origin.ToString();
            if (origin.Length > 0 && !string.Equals(origin, $"{req.Scheme}://{req.Host}", StringComparison.OrdinalIgnoreCase)) { res.StatusCode = 403; return; }
            string body;
            using (var r = new StreamReader(req.Body, Encoding.UTF8)) body = await r.ReadToEndAsync();
            string antwort;
            var geoeffnet = new List<string>();
            try
            {
                using var doc = JsonDocument.Parse(body);
                var method = doc.RootElement.GetProperty("method").GetString() ?? "";
                var args = doc.RootElement.TryGetProperty("args", out var a) ? a.GetRawText() : "{}";
                Fern = geoeffnet;
                try { antwort = UiApi.Call(method, args); }
                finally { Fern = null; }
            }
            catch (Exception ex) { antwort = JsonSerializer.Serialize(new { ok = false, kind = "bug", error = "Ungültige Anfrage: " + ex.Message }); }
            if (geoeffnet.Count > 0)
            {
                var links = new List<object>();
                foreach (var f in geoeffnet.Where(File.Exists))
                {
                    var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
                    _dateien[id] = (f, DateTime.UtcNow.AddMinutes(15));
                    links.Add(new { url = "/dl/" + id + "/" + Uri.EscapeDataString(Path.GetFileName(f)), name = Path.GetFileName(f) });
                }
                foreach (var alt in _dateien.Where(x => x.Value.Bis < DateTime.UtcNow).Select(x => x.Key).ToList()) _dateien.TryRemove(alt, out _);
                var t = antwort.TrimEnd();
                if (links.Count > 0 && t.EndsWith('}')) antwort = t[..^1] + ",\"open\":" + JsonSerializer.Serialize(links) + "}";
            }
            res.ContentType = "application/json; charset=utf-8";
            await res.WriteAsync(antwort);
            return;
        }

        if (pfad.StartsWith("/dl/"))
        {
            var id = pfad.Split('/', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) ?? "";
            if (!_dateien.TryGetValue(id, out var d) || d.Bis < DateTime.UtcNow || !File.Exists(d.Pfad)) { res.StatusCode = 404; return; }
            res.ContentType = Path.GetExtension(d.Pfad).ToLowerInvariant() switch { ".pdf" => "application/pdf", ".txt" => "text/plain; charset=utf-8", ".zip" => "application/zip", _ => "application/octet-stream" };
            res.Headers["Content-Disposition"] = "inline; filename*=UTF-8''" + Uri.EscapeDataString(Path.GetFileName(d.Pfad));
            await res.SendFileAsync(d.Pfad);
            return;
        }

        if (!HttpMethods.IsGet(req.Method)) { res.StatusCode = 405; return; }
        if (pfad.Length <= 1) pfad = "/index.html";
        var datei = UiAssets.Get(pfad) ?? UiAssets.Get(pfad.TrimStart('/'));
        if (datei is not { } inhalt) { res.StatusCode = 404; return; }
        var daten = inhalt.Data;
        if (pfad == "/index.html")
        {   // Auf iPad/Handy die für 1280 Punkte gestaltete Oberfläche passend einpassen
            var html = Encoding.UTF8.GetString(daten).Replace("width=device-width, initial-scale=1, user-scalable=no", "width=1280");
            daten = Encoding.UTF8.GetBytes(html);
        }
        res.ContentType = inhalt.ContentType;
        await res.Body.WriteAsync(daten);
    }

    /// <summary>IPv4-Adressen dieses Geräts im lokalen Netz (private Bereiche zuerst).</summary>
    public static List<string> Adressen()
    {
        var res = new List<string>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                    if (ua.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ua.Address) && !ua.Address.ToString().StartsWith("169.254."))
                        res.Add(ua.Address.ToString());
            }
        }
        catch { /* ohne Netzwerk */ }
        int rang(string a) => a.StartsWith("192.168.") ? 0 : a.StartsWith("10.") ? 1 : a.StartsWith("172.") ? 2 : 3;
        return res.Distinct().OrderBy(rang).ToList();
    }

    public static string QrSvg(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        return new SvgQRCode(data).GetGraphic(8);
    }
}

/// <summary>Umhüllt den Host des Fensterprogramms: Aufrufe vom iPad/Handy öffnen keine Fenster auf dem Hauptgerät, sondern
/// bekommen Dateien als Download; Datei-/Ordnerdialoge und »Beenden« gibt es nur am Hauptgerät. Verwaltet außerdem den Server.</summary>
public sealed class LanHost : IUiHost
{
    private readonly IUiHost _innen;
    private LanServer? _server;
    public LanHost(IUiHost innen) => _innen = innen;

    private static bool IstFern => LanServer.Fern != null;
    private const string NurHier = "Das geht nur direkt an dem Gerät, auf dem das Programm läuft.";

    public string DataDir => _innen.DataDir;
    public void OpenFile(string path) { if (IstFern) LanServer.Fern!.Add(path); else _innen.OpenFile(path); }
    public void PrintFile(string path) { if (IstFern) LanServer.Fern!.Add(path); else _innen.PrintFile(path); }
    public string? PickFolder(string title) => IstFern ? throw new AppError(NurHier) : _innen.PickFolder(title);
    public string? PickFile(string title, string filter) => IstFern ? throw new AppError(NurHier) : _innen.PickFile(title, filter);
    public void Quit() { if (IstFern) throw new AppError("Beendet wird das Programm an dem Gerät, auf dem es läuft. Dieses Browserfenster können Sie einfach schließen."); _innen.Quit(); }
    public string RestartRequiredNote => _innen.RestartRequiredNote;
    public IDictionary<string, string> Diagnose() => _innen.Diagnose();
    public string StartFresh() => IstFern ? throw new AppError(NurHier) : _innen.StartFresh();
    public IReadOnlyList<UiBefund> Befunde(bool schnell) => _innen.Befunde(schnell);
    public string ApplyFix(string fix) => IstFern ? throw new AppError(NurHier) : _innen.ApplyFix(fix);
    public string Version => _innen.Version;

    /// <summary>Beim Programmstart: Server starten, wenn der Zugriff eingeschaltet ist.</summary>
    public void StartenFallsEingeschaltet()
    {
        if (Db.Cfg("LAN_ZUGRIFF") != "1") return;
        try { Starten(); } catch (Exception ex) { try { Audit.LogEvent("FEHLER", "Netzwerkzugriff", "", ex.Message); } catch { /* ohne Protokoll */ } }
    }

    private void Starten()
    {
        if (_server != null) return;
        var code = Db.Cfg("LAN_CODE");
        if (code.Length < 32) { code = LanServer.NeuerCode(); Db.SetCfg("LAN_CODE", code); }
        int port = (int)Db.CfgN("LAN_PORT"); if (port < 1024 || port > 65000) port = 8080;
        var s = new LanServer(code);
        s.StartAsync(port).GetAwaiter().GetResult();
        _server = s;
    }

    public void Stoppen()
    {
        var s = _server; _server = null;
        if (s != null) s.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    public IDictionary<string, object?> Lan(bool? an = null, bool neuerCode = false)
    {
        if (an.HasValue || neuerCode)
        {
            if (IstFern && an == false) throw new AppError("Ausgeschaltet wird der Zugriff an dem Gerät, auf dem das Programm läuft.");
            if (neuerCode) { Stoppen(); Db.SetCfg("LAN_CODE", LanServer.NeuerCode()); }
            bool soll = an ?? Db.Cfg("LAN_ZUGRIFF") == "1";
            if (soll) Starten(); else Stoppen();
            Db.SetCfg("LAN_ZUGRIFF", soll ? "1" : "0");
            Audit.LogEvent("NETZWERKZUGRIFF", "System", "", soll ? (neuerCode ? "eingeschaltet, neuer Zugangscode" : "eingeschaltet") : "ausgeschaltet");
        }
        bool laeuft = _server?.Laeuft == true;
        var adressen = laeuft ? LanServer.Adressen() : new List<string>();
        string url = laeuft && adressen.Count > 0 ? $"http://{adressen[0]}:{_server!.Port}/?k={_server.Code}" : "";
        return new Dictionary<string, object?>
        {
            ["verfuegbar"] = true, ["an"] = laeuft,
            ["url"] = url,
            ["adresse"] = laeuft && adressen.Count > 0 ? $"http://{adressen[0]}:{_server!.Port}" : "",
            ["weitere"] = laeuft ? adressen.Skip(1).Select(a => $"http://{a}:{_server!.Port}").ToList() : new List<string>(),
            ["qr"] = url.Length > 0 ? LanServer.QrSvg(url) : "",
            ["hinweis"] = laeuft && adressen.Count == 0 ? "Dieses Gerät hat gerade keine Netzwerkverbindung (WLAN einschalten)." : "",
        };
    }
}
