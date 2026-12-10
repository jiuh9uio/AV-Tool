using System.Text.Json;
using AVTool.Core;
using AVTool.Ui;
using MailKit.Security;
using Xunit;

namespace AVTool.Tests;

/// <summary>E-Mail einrichten (GMX u. a.), Testmail, Drucken, Bereiche »Verträge« und »E-Mails«, Übersicht.</summary>
public class MailUndListenTests : TestBase
{
    private const string Png1x1 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";
    private readonly NullHost _host;

    public MailUndListenTests()
    {
        _host = new NullHost { DataDir = TmpPath };
        UiApi.Host = _host;
        Security.SetSession("", "");
        Ok("auth.login", new { name = "Administrator", pin = "0000" });
    }

    private static JsonElement Raw(string method, object? args = null)
    {
        using var doc = JsonDocument.Parse(UiApi.Call(method, args == null ? "{}" : JsonSerializer.Serialize(args)));
        return doc.RootElement.Clone();
    }
    private static JsonElement Ok(string method, object? args = null)
    {
        var r = Raw(method, args);
        Assert.True(r.GetProperty("ok").GetBoolean(), method + ": " + (r.TryGetProperty("error", out var e) ? e.GetString() : ""));
        return r.GetProperty("result");
    }
    private static string Fehler(string method, object? args = null)
    {
        var r = Raw(method, args);
        Assert.False(r.GetProperty("ok").GetBoolean(), method + " hätte fehlschlagen müssen");
        Assert.Equal("app", r.GetProperty("kind").GetString());
        return r.GetProperty("error").GetString()!;
    }

    /// <summary>Vorgang mit freigegebenem Vertrag; optional unterzeichnet und abgeschlossen.</summary>
    private static (string Vid, int Cid) Vertrag(bool abschliessen)
    {
        SetFirma();
        Db.SetCfg("POL_MIN_DB_PROZENT", "0");
        var vid = Agreement.NewVorgang(MakeKunde(), "Hochzeit");
        var v = Agreement.GetVorgang(vid);
        v["Datum"] = Heute(30); v["Beginn"] = "17:00"; v["Ende"] = "23:00"; v["Personen"] = 40; v["MindestPersonen"] = 35; v["RaumID"] = 2;
        Agreement.SaveVorgang(v);
        Catalog.AddPosition(vid, 1);
        var cid = Ok("vertrag.save", new { vid }).GetProperty("data").GetProperty("cid").GetInt32();
        Ok("vertrag.approve", new { vid, cid, hinweis = "Test: dokumentierte Freigabe" });
        if (abschliessen)
        {
            Ok("abschluss.bestaetigen", new { vid, wert = true });
            Ok("abschluss.sign", new { vid, rolle = "KUNDE", name = "Erika Mustermann", png = Png1x1 });
            Ok("abschluss.sign", new { vid, rolle = "FIRMA", name = "Administrator", png = Png1x1 });
            Ok("abschluss.final", new { vid });
        }
        return (vid, cid);
    }

    [Fact]
    public void Smtp_Port587StarttlsUnd465Tls()
    {
        Assert.Equal(SecureSocketOptions.StartTls, Mail.SocketOption(587));
        Assert.Equal(SecureSocketOptions.SslOnConnect, Mail.SocketOption(465));
        Assert.Equal(SecureSocketOptions.StartTls, Mail.SocketOption(25));      // nie unverschlüsselt
        Assert.Contains("Passwort prüfen", Mail.Hinweis("535: Authentication credentials invalid"));
        Assert.Contains("nicht erreichbar", Mail.Hinweis("No such host is known"));
        Assert.Contains("Meldung des Servers: 535", Mail.Hinweis("535: Authentication credentials invalid"));
    }

    [Fact]
    public void Gmx_EinrichtenPasswortNurImSchluesselspeicherUndTestmail()
    {
        var d = Ok("mail.setup.get");
        Assert.False(d.GetProperty("eingerichtet").GetBoolean());
        var gmx = d.GetProperty("anbieter").EnumerateArray().First();
        Assert.Equal(("GMX", "mail.gmx.net", 587), (gmx.GetProperty("id").GetString(), gmx.GetProperty("host").GetString(), gmx.GetProperty("port").GetInt32()));
        Assert.Contains("bitte in den GMX-Einstellungen prüfen", gmx.GetProperty("hinweis").GetString());
        Assert.Contains("bitte bei Fehlern dort nachsehen", gmx.GetProperty("preset").GetString());
        Assert.False(Ok("mail.setup.test").GetProperty("ok").GetBoolean());                    // nichts eingerichtet ⇒ kein Erfolg

        Assert.Contains("vollständige E-Mail-Adresse", Fehler("mail.setup.save", new { anbieter = "GMX", adresse = "wirt", passwort = "x" }));
        Assert.Contains("Passwort", Fehler("mail.setup.save", new { anbieter = "GMX", adresse = "wirt@gmx.de" }));
        var s = Ok("mail.setup.save", new { anbieter = "GMX", adresse = "wirt@gmx.de", passwort = "ganz-geheim-4711", kopie = true });
        Assert.True(s.GetProperty("eingerichtet").GetBoolean());
        Assert.Equal("GMX", s.GetProperty("aktuell").GetString());
        Assert.Equal(("SMTP", "mail.gmx.net", "587", "wirt@gmx.de", "wirt@gmx.de", "wirt@gmx.de"),
            (Db.Cfg("MAIL_WEG"), Db.Cfg("SMTP_HOST"), Db.Cfg("SMTP_PORT"), Db.Cfg("SMTP_BENUTZER"), Db.Cfg("MAIL_ABSENDER"), Db.Cfg("MAIL_KOPIE_AN")));
        Assert.True(Mail.HasSmtpPassword());
        Assert.DoesNotContain(Db.AllRows("tblConfig"), r => r.S("Wert").Contains("ganz-geheim"));   // Passwort nicht in der Datenbank …
        Assert.DoesNotContain(Db.AllRows("tblAudit"), r => r.S("Details").Contains("ganz-geheim"));
        Assert.DoesNotContain("ganz-geheim", UiApi.Call("mail.setup.get", "{}"));                    // … und nie zurück in die Oberfläche
        Ok("mail.setup.save", new { anbieter = "GMX", adresse = "wirt@gmx.de", kopie = false });     // Passwort leer = behalten
        Assert.True(Mail.HasSmtpPassword());
        Assert.Equal("", Db.Cfg("MAIL_KOPIE_AN"));

        // Testmail: gemeldet wird das tatsächliche Ergebnis des Versandwegs
        Row? gesendet = null;
        Mail.Transport = row => { gesendet = row; return ""; };
        var t = Ok("mail.setup.test");
        Assert.True(t.GetProperty("ok").GetBoolean());
        Assert.Equal("wirt@gmx.de", gesendet!.S("An"));
        Mail.Transport = _ => "535: Authentication credentials invalid";
        t = Ok("mail.setup.test");
        Assert.False(t.GetProperty("ok").GetBoolean());
        Assert.Contains("Anmeldung am Postfach wurde abgelehnt", t.GetProperty("meldung").GetString());
        Assert.Contains("535", t.GetProperty("meldung").GetString());

        // anderer Anbieter: Server und Port frei; Outlook nur, wenn vorhanden
        Assert.Contains("SMTP-Server", Fehler("mail.setup.save", new { anbieter = "SMTP", adresse = "a@b.de", passwort = "x" }));
        Ok("mail.setup.save", new { anbieter = "SMTP", adresse = "a@b.de", passwort = "x", host = "smtp.b.de", port = 465, benutzer = "konto7" });
        Assert.Equal(("smtp.b.de", "465", "konto7"), (Db.Cfg("SMTP_HOST"), Db.Cfg("SMTP_PORT"), Db.Cfg("SMTP_BENUTZER")));
        Assert.Contains("nicht verfügbar", Fehler("mail.setup.save", new { anbieter = "OUTLOOK" }));
        Mail.OutlookSender = _ => "";
        Assert.Equal("OUTLOOK", Ok("mail.setup.save", new { anbieter = "OUTLOOK", adresse = "wirt@gmx.de" }).GetProperty("aktuell").GetString());
        Assert.Equal("OUTLOOK", Db.Cfg("MAIL_WEG"));
    }

    [Fact]
    public void Drucken_EntwurfUndUnterzeichneterVertrag()
    {
        var (vid, cid) = Vertrag(false);
        Assert.False(Ok("mail.prepare", new { vid, vorlage = "VERTRAG" }).GetProperty("eingerichtet").GetBoolean());   // führt in der Oberfläche zur Einrichtung
        Assert.True(Ok("abschluss.drucken", new { vid }).GetProperty("entwurf").GetBoolean());
        var entwurf = Assert.Single(_host.Printed);
        Assert.True(File.Exists(entwurf));
        Assert.Empty(_host.Opened);
        Ok("abschluss.bestaetigen", new { vid, wert = true });
        Ok("abschluss.sign", new { vid, rolle = "KUNDE", name = "Erika Mustermann", png = Png1x1 });
        Ok("abschluss.sign", new { vid, rolle = "FIRMA", name = "Administrator", png = Png1x1 });
        var pdf = Ok("abschluss.final", new { vid }).GetProperty("pfad").GetString()!;
        Assert.False(Ok("abschluss.drucken", new { vid, cid }).GetProperty("entwurf").GetBoolean());
        Assert.Equal(pdf, _host.Printed.Last());
        Ok("akte.drucken", new { vid, pfad = pdf });
        Assert.Equal(3, _host.Printed.Count);
        Fehler("akte.drucken", new { vid, pfad = Path.Combine(TmpPath, "fremd.pdf") });
        var (anderer, _) = Vertrag(false);
        Fehler("abschluss.drucken", new { vid = anderer, cid });                                       // fremde Vertragsversion
        IUiHost standard = new NurOeffnen();
        standard.PrintFile("x.pdf");                                                                    // Standard: Drucken = Öffnen
        Assert.Equal("x.pdf", ((NurOeffnen)standard).Geoeffnet);
    }

    private sealed class NurOeffnen : IUiHost
    {
        public string Geoeffnet = "";
        public string DataDir => "";
        public void OpenFile(string path) => Geoeffnet = path;
        public string? PickFolder(string title) => null;
        public string? PickFile(string title, string filter) => null;
        public void Quit() { }
        public string RestartRequiredNote => "";
        public IDictionary<string, string> Diagnose() => new Dictionary<string, string>();
        public string StartFresh() => "";
    }

    [Fact]
    public void Bereiche_VertraegeUndEmailsJeVorgang()
    {
        Assert.Empty(Ok("vertraege.list").GetProperty("gruppen").EnumerateArray());
        Assert.Contains("Noch keine Verträge", Ok("vertraege.list").GetProperty("leer").GetString());
        Assert.Contains("Noch keine E-Mails", Ok("emails.list").GetProperty("leer").GetString());
        var (fertig, cidFertig) = Vertrag(true);
        var (offen, _) = Vertrag(false);
        Ok("vorgang.save", new { vid = fertig, view = "gaeste", werte = new Dictionary<string, object> { ["v.Personen"] = 44 } });
        Ok("vertrag.save", new { vid = fertig });                                                       // Nachtrag

        var g = Ok("vertraege.list").GetProperty("gruppen");
        Assert.Equal(2, g.GetArrayLength());
        Assert.Equal(fertig, g[0].GetProperty("vid").GetString());                                      // jüngste Änderung zuerst
        Assert.Equal("Erika Mustermann", g[0].GetProperty("kunde").GetString());
        Assert.StartsWith("Hochzeit ", g[0].GetProperty("titel").GetString());
        var items = g[0].GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        Assert.StartsWith("Nachtrag", items[0].GetProperty("titel").GetString());
        Assert.True(items[0].GetProperty("mail").GetBoolean());
        Assert.Equal(("Unterzeichnet", "gruen", cidFertig), (items[1].GetProperty("status").GetString(), items[1].GetProperty("farbe").GetString(), items[1].GetProperty("cid").GetInt32()));
        Assert.Contains("unterzeichnet von Erika Mustermann und Administrator", items[1].GetProperty("von").GetString());
        Assert.True(g[0].GetProperty("unterzeichnet").GetBoolean() && g[0].GetProperty("offen").GetBoolean());
        Assert.False(g[1].GetProperty("unterzeichnet").GetBoolean());
        Assert.Equal("Freigegeben", g[1].GetProperty("items")[0].GetProperty("status").GetString());

        // E-Mails: wartend → Fehler → gesendet; »gesendet« nur nach tatsächlichem Erfolg; gesendete bleiben als Protokoll erhalten
        var m = Ok("mail.prepare", new { vid = offen, vorlage = "VERTRAG" });
        Ok("mail.send", new { vid = offen, vorlage = "VERTRAG", an = "kunde@example.org", cc = "", betreff = m.GetProperty("betreff").GetString(), text = "Hallo", sofort = false });
        Mail.Enqueue("", 0, "info@example.org", "", "Allgemeine Nachricht", "Text", "");
        var e = Ok("emails.list");
        Assert.Equal(2, e.GetProperty("wartend").GetInt32());
        Assert.Equal("Ohne Vorgang", e.GetProperty("gruppen")[0].GetProperty("kopf").GetString());
        var gruppe = e.GetProperty("gruppen")[1];
        Assert.Equal(offen, gruppe.GetProperty("vid").GetString());
        var mail = gruppe.GetProperty("items")[0];
        Assert.Equal(("WARTEND", "Wartet", "kunde@example.org"), (mail.GetProperty("status").GetString(), mail.GetProperty("statusText").GetString(), mail.GetProperty("an").GetString()));
        Assert.EndsWith(".pdf", mail.GetProperty("anhang").GetString());
        var id = mail.GetProperty("id").GetInt32();
        Mail.Transport = _ => "535: Authentication credentials invalid";
        var r = Ok("emails.senden", new { id });
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Contains("abgelehnt", r.GetProperty("meldung").GetString());
        var fehl = r.GetProperty("data").GetProperty("gruppen")[1].GetProperty("items")[0];
        Assert.Equal(("FEHLER", "rot"), (fehl.GetProperty("status").GetString(), fehl.GetProperty("farbe").GetString()));
        Assert.Contains("535", fehl.GetProperty("fehler").GetString());
        Mail.Transport = _ => "";
        r = Ok("emails.senden", new { id });
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal("Gesendet", r.GetProperty("data").GetProperty("gruppen").EnumerateArray().First(x => x.GetProperty("vid").GetString() == offen).GetProperty("items")[0].GetProperty("statusText").GetString());
        Fehler("emails.senden", new { id });                                                            // nicht doppelt
        Assert.Contains("1 gesendet", Ok("emails.alleSenden").GetProperty("meldung").GetString());
        Assert.Equal(0, Ok("emails.list").GetProperty("wartend").GetInt32());
        Assert.Equal(2, Db.AllRows("tblVersand").Count(x => x.S("Status") == "GESENDET"));

        // Kundenmodus: beide Bereiche gesperrt
        Ok("auth.kundenmodus", new { an = true, vid = offen });
        Fehler("vertraege.list"); Fehler("emails.list"); Fehler("mail.setup.get"); Fehler("emails.alleSenden");
        Ok("auth.kundenmodus", new { an = false, pin = "0000" });
    }

    [Fact]
    public void Uebersicht_BegruessungNaechsteVeranstaltungenUndWichtiges()
    {
        var d = Ok("dashboard.get");
        Assert.StartsWith("Guten ", d.GetProperty("gruss").GetString());
        Assert.Empty(d.GetProperty("naechste").EnumerateArray());
        var (vid, _) = Vertrag(false);
        var heute = Agreement.NewVorgang(MakeKunde(), "Geburtstagsfeier");
        var v = Agreement.GetVorgang(heute); v["Datum"] = Heute(); v["Personen"] = 12; Agreement.SaveVorgang(v);
        var alt = Agreement.NewVorgang(MakeKunde(), "Tagung");
        v = Agreement.GetVorgang(alt); v["Datum"] = Heute(-3); Agreement.SaveVorgang(v);
        d = Ok("dashboard.get");
        var n = d.GetProperty("naechste");
        Assert.Equal(2, n.GetArrayLength());                                                            // vergangene erscheinen nicht
        Assert.Equal((heute, "heute", "12 Personen"), (n[0].GetProperty("vid").GetString(), n[0].GetProperty("in").GetString(), n[0].GetProperty("personen").GetString()));
        Assert.Equal((vid, "in 30 Tagen", false), (n[1].GetProperty("vid").GetString(), n[1].GetProperty("in").GetString(), n[1].GetProperty("bald").GetBoolean()));
        Assert.Contains(d.GetProperty("wichtig").EnumerateArray(), w => w.GetProperty("code").GetString() == "UNTERSCHRIFT_OFFEN" && w.GetProperty("text").GetString()!.Contains("wartet auf die Unterschrift"));
        Assert.Equal(10, d.GetProperty("kpis").GetArrayLength());
        Assert.Equal("Testhotel Elbblick GmbH", Ok("vorgang.open", new { vid, view = "kunde" }).GetProperty("head").GetProperty("firma").GetString());
    }
}
