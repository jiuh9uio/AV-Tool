// Entwicklungswerkzeug – NICHT Teil des ausgelieferten Programms.
// Liefert die Oberfläche (src/AVTool.Ui/wwwroot) von der Platte aus und leitet POST /api an UiApi.Call weiter,
// damit die echte Oberfläche unter Linux/macOS im Browser gegen den echten Kern getestet werden kann.
// Aufruf: dotnet run --project tools/DevBridge -- [--port 5177] [--db pfad.db] [--www ordner] [--beispiele] [--eingebettet]
using System.Net;
using System.Text;
using System.Text.Json;
using AVTool.Core;
using AVTool.Ui;

string Arg(string name, string def) { var i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : def; }
var port = int.Parse(Arg("--port", "5177"));
var dir = Path.Combine(Path.GetTempPath(), "avtool_dev_" + Guid.NewGuid().ToString("N")[..8]);
var dbPfad = Arg("--db", Path.Combine(dir, "avtool.db"));
Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dbPfad))!);
var www = Arg("--www", "");
if (www.Length == 0)
{
    var d = new DirectoryInfo(AppContext.BaseDirectory);
    while (d != null && !Directory.Exists(Path.Combine(d.FullName, "src", "AVTool.Ui", "wwwroot"))) d = d.Parent;
    www = d != null ? Path.Combine(d.FullName, "src", "AVTool.Ui", "wwwroot") : "";
}
var eingebettet = args.Contains("--eingebettet") || www.Length == 0;

var neu = !File.Exists(dbPfad);
Db.OpenDb(dbPfad);
Paths.EnsureFolders();
if (neu && !args.Contains("--beispiele")) Setup.BeispieleEntfernen(true);      // wie eine Neuinstallation: ohne Beispielwerte
try { LegalKb.SyncFromData(); } catch (Exception e) { Console.Error.WriteLine("Rechtsdatenbank: " + e.Message); }
var host = new DevHost { DataDir = Path.GetDirectoryName(Path.GetFullPath(dbPfad))! };
host.FolderAnswer = Path.Combine(host.DataDir, "extern");
Directory.CreateDirectory(host.FolderAnswer);
UiApi.Host = host;
// E-Mails werden in der Entwicklung NICHT wirklich gesendet: simulierter Versand; Empfänger mit »fehler« im Namen liefern einen Anmeldefehler.
Mail.Transport = row => { Console.WriteLine("Mail (simuliert): " + row.S("An") + " | " + row.S("Betreff")); return row.S("An").Contains("fehler") ? "535: Authentication credentials invalid" : ""; };
if (args.Contains("--lan"))
{   // Den echten Netzwerkzugriff (wie im Programm) zusätzlich starten, um ihn im Browser zu prüfen
    var lan = new AVTool.Lan.LanHost(host);
    UiApi.Host = lan;
    Db.SetCfg("LAN_PORT", port + 1);
    Db.SetCfg("SYS_OHNE_ANMELDUNG", "1");
    Security.SetSession("Administrator", "ADMIN", false);
    var st = lan.Lan(true);
    Security.SetSession("", "");
    Console.WriteLine("LAN: " + st["url"]);
}

var listener = new HttpListener();
listener.Prefixes.Add($"http://127.0.0.1:{port}/");
listener.Start();
Console.WriteLine($"DevBridge (nur Entwicklung): http://127.0.0.1:{port}/  ·  Datenbank {dbPfad}  ·  Oberfläche {(eingebettet ? "eingebettet" : www)}");

while (true)
{
    var ctx = await listener.GetContextAsync();
    try
    {
        var pfad = ctx.Request.Url!.AbsolutePath;
        byte[] body; string typ; var status = 200;
        if (pfad == "/api" && ctx.Request.HttpMethod == "POST")
        {
            using var sr = new StreamReader(ctx.Request.InputStream, Encoding.UTF8);
            using var doc = JsonDocument.Parse(await sr.ReadToEndAsync());
            var method = doc.RootElement.GetProperty("method").GetString() ?? "";
            var a = doc.RootElement.TryGetProperty("args", out var x) ? x.GetRawText() : "{}";
            body = Encoding.UTF8.GetBytes(UiApi.Call(method, a));
            typ = "application/json; charset=utf-8";
        }
        else if (pfad == "/dev/state")
        {
            body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { opened = host.Opened, printed = host.Printed, quit = host.QuitCalled, dataDir = host.DataDir, db = Db.Path }));
            typ = "application/json; charset=utf-8";
        }
        else if (pfad == "/dev/quit") { ctx.Response.Close(); break; }
        else
        {
            var rel = pfad.TrimStart('/');
            if (rel.Length == 0) rel = "index.html";
            var asset = eingebettet ? UiAssets.Get(rel) : null;
            var datei = eingebettet || rel.Contains("..") ? "" : Path.Combine(www, rel.Replace('/', Path.DirectorySeparatorChar));
            if (asset != null) (body, typ) = asset.Value;
            else if (datei.Length > 0 && File.Exists(datei)) { body = await File.ReadAllBytesAsync(datei); typ = UiAssets.ContentType(rel); }
            else { body = Encoding.UTF8.GetBytes("Nicht gefunden"); typ = "text/plain; charset=utf-8"; status = 404; }
        }
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = typ;
        ctx.Response.Headers["Cache-Control"] = "no-store";
        ctx.Response.ContentLength64 = body.Length;
        await ctx.Response.OutputStream.WriteAsync(body);
        ctx.Response.Close();
    }
    catch (Exception e)
    {
        Console.Error.WriteLine(e.Message);
        try { ctx.Response.Abort(); } catch { /* Verbindung bereits beendet */ }
    }
}
Db.CloseDb();

sealed class DevHost : NullHost
{
    public override void OpenFile(string path) { base.OpenFile(path); Console.WriteLine("OpenFile: " + path); }
    public override void PrintFile(string path) { base.PrintFile(path); Console.WriteLine("PrintFile: " + path); }
}
