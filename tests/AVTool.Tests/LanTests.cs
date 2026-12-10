using System.Net;
using System.Text;
using System.Text.Json;
using AVTool.Core;
using AVTool.Lan;
using AVTool.Ui;
using Xunit;

namespace AVTool.Tests;

/// <summary>Zugriff im Netzwerk: nur mit Zugangscode, Oberfläche und Kernaufrufe über HTTP, Dateien als Download.</summary>
public class LanTests : TestBase
{
    private static HttpClient Client(CookieContainer jar) => new(new HttpClientHandler { CookieContainer = jar, AllowAutoRedirect = false });

    [Fact]
    public async Task Zugriff_NurMitCode_OberflaecheKernUndDownload()
    {
        var innen = new NullHost { DataDir = TmpPath };
        var host = new LanHost(innen);
        UiApi.Host = host;
        try
        {
            Db.SetCfg("LAN_PORT", 18000 + Random.Shared.Next(1000));
            Assert.False((bool)host.Lan()["an"]!);
            var st = host.Lan(true);
            Assert.True((bool)st["an"]!);
            Assert.Equal("1", Db.Cfg("LAN_ZUGRIFF"));
            var code = Db.Cfg("LAN_CODE");
            Assert.Equal(32, code.Length);
            var port = Db.CfgN("LAN_PORT");
            var basis = $"http://127.0.0.1:{((string)st["adresse"]!).Split(':').Last()}";
            Assert.Contains("<svg", (string)st["qr"]!);
            Assert.EndsWith("?k=" + code, (string)st["url"]!);

            // ohne Code: gesperrt (Seite und Kern)
            var jar = new CookieContainer();
            using var c = Client(jar);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(basis + "/")).StatusCode);
            var r = await c.PostAsync(basis + "/api", new StringContent("{\"method\":\"app.start\",\"args\":{}}", Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(basis + "/?k=falsch")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(basis + "/js/app.js")).StatusCode);

            // mit Code: Cookie, Weiterleitung ohne Code in der Adresse, Oberfläche
            r = await c.GetAsync(basis + "/?k=" + code);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.Equal("/", r.Headers.Location!.ToString());
            var html = await (await c.GetAsync(basis + "/")).Content.ReadAsStringAsync();
            Assert.Contains("width=1280", html);
            Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(basis + "/js/app.js")).StatusCode);

            // Kernaufruf; Datei »öffnen« wird zum Download statt zu einem Fenster am Hauptgerät
            async Task<JsonElement> Api(string method)
            {
                var a = await c.PostAsync(basis + "/api", new StringContent("{\"method\":\"" + method + "\",\"args\":{}}", Encoding.UTF8, "application/json"));
                return JsonDocument.Parse(await a.Content.ReadAsStringAsync()).RootElement.Clone();
            }
            Assert.True((await Api("app.start")).GetProperty("ok").GetBoolean());
            var p = await Api("settings.pruefliste");
            Assert.True(p.GetProperty("ok").GetBoolean());
            var url = p.GetProperty("open")[0].GetProperty("url").GetString()!;
            Assert.Empty(innen.Opened);
            var pdf = await c.GetAsync(basis + url);
            Assert.Equal("application/pdf", pdf.Content.Headers.ContentType!.MediaType);
            Assert.True((await pdf.Content.ReadAsByteArrayAsync()).Length > 5000);
            // Dialoge und Beenden gibt es nur am Hauptgerät
            Assert.False((await Api("app.quit")).GetProperty("ok").GetBoolean());
            Assert.False(innen.QuitCalled);

            // neuer Code sperrt verbundene Geräte aus; Ausschalten beendet den Server
            host.Lan(true, true);
            Assert.NotEqual(code, Db.Cfg("LAN_CODE"));
            Assert.Equal(HttpStatusCode.Forbidden, (await c.GetAsync(basis + "/")).StatusCode);
            host.Lan(false);
            Assert.Equal("0", Db.Cfg("LAN_ZUGRIFF"));
            await Assert.ThrowsAnyAsync<Exception>(() => c.GetAsync(basis + "/"));
        }
        finally { host.Stoppen(); UiApi.Host = new NullHost(); }
    }
}
