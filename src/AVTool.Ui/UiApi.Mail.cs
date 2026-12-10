using AVTool.Core;

namespace AVTool.Ui;

/// <summary>E-Mail einrichten: Anbieter antippen, Adresse und Passwort eintragen, Testmail senden. Das Passwort geht ausschließlich
/// in den Schlüsselspeicher des Betriebssystems (Mail.SetSmtpPassword) – nie in die Datenbank und nie zurück in die Oberfläche.</summary>
public static partial class UiApi
{
    private sealed record MailAnbieter(string Id, string Titel, string Host, int Port, string Hinweis);

    private const string PresetHinweis = "Übliche Einstellungen des Anbieters – bitte bei Fehlern dort nachsehen.";

    // Die Hinweise geben wieder, was die Anbieter üblicherweise verlangen; sie sind hier nicht nachprüfbar und entsprechend formuliert.
    private static readonly MailAnbieter[] Anbieter =
    {
        new("GMX", "GMX", "mail.gmx.net", 587,
            "Laut GMX erforderlich; bitte in den GMX-Einstellungen prüfen: Im GMX-Postfach muss unter Einstellungen › POP3/IMAP Abruf der Zugriff durch andere Programme eingeschaltet sein. Bei Anmeldung in zwei Schritten wird statt des normalen Passworts ein anwendungsspezifisches Passwort benötigt."),
        new("WEBDE", "WEB.DE", "smtp.web.de", 587,
            "Laut WEB.DE erforderlich; bitte in den Einstellungen des Postfachs prüfen: Der Abruf über POP3/IMAP durch andere Programme muss erlaubt sein. Bei Anmeldung in zwei Schritten wird ein anwendungsspezifisches Passwort benötigt."),
        new("GMAIL", "Gmail", "smtp.gmail.com", 587,
            "Laut Google erforderlich; bitte im Google-Konto prüfen: Für andere Programme wird ein App-Passwort benötigt (setzt die Bestätigung in zwei Schritten voraus). Das normale Passwort wird in der Regel abgelehnt."),
        new("MS", "Outlook.com / Microsoft", "smtp-mail.outlook.com", 587,
            "Bitte bei Microsoft prüfen: Microsoft schränkt die Anmeldung mit Passwort für andere Programme ein. Schlägt die Testmail fehl, verwenden Sie »Outlook auf diesem PC« oder einen anderen Anbieter."),
        new("SMTP", "Anderer Anbieter (SMTP)", "", 587, "Server und Port nennt Ihr E-Mail-Anbieter (meist Port 587 mit STARTTLS oder 465 mit SSL/TLS)."),
        new("OUTLOOK", "Outlook auf diesem PC", "", 0, "Die E-Mail wird an das auf diesem PC eingerichtete Outlook übergeben und von dort gesendet. Es wird kein Passwort gespeichert."),
    };

    private static string AktuellerAnbieter()
    {
        if (Db.Cfg("MAIL_WEG").ToUpperInvariant() != "SMTP") return Db.Cfg("MAIL_ANBIETER") == "OUTLOOK" ? "OUTLOOK" : "";
        var host = Db.Cfg("SMTP_HOST").ToLowerInvariant();
        if (host.Length == 0) return "";
        return Anbieter.FirstOrDefault(x => x.Host == host)?.Id ?? "SMTP";
    }

    private static object MailSetup() => new
    {
        anbieter = Anbieter.Select(x => new { id = x.Id, titel = x.Titel, host = x.Host, port = x.Port, hinweis = x.Hinweis, preset = x.Host.Length > 0 ? PresetHinweis : "" }).ToList(),
        aktuell = AktuellerAnbieter(),
        eingerichtet = Mail.Eingerichtet(),
        adresse = Db.Cfg("MAIL_ABSENDER").Length > 0 ? Db.Cfg("MAIL_ABSENDER") : Db.Cfg("SMTP_BENUTZER"),
        host = Db.Cfg("SMTP_HOST"),
        port = (int)Db.CfgN("SMTP_PORT"),
        benutzer = Db.Cfg("SMTP_BENUTZER"),
        kopie = Db.Cfg("MAIL_KOPIE_AN").Length > 0,
        passwortGesetzt = Mail.HasSmtpPassword(),
        outlookVerfuegbar = Mail.OutlookSender != null,
        passwortHinweis = "Das Passwort wird ausschließlich im Schlüsselspeicher des Betriebssystems abgelegt – nicht in der Datenbank.",
    };

    private static void RegMail()
    {
        M["mail.setup.get"] = _ => { Security.Require("RICHTLINIEN"); return MailSetup(); };

        M["mail.setup.save"] = a =>
        {
            Security.Require("RICHTLINIEN");
            var p = Anbieter.FirstOrDefault(x => x.Id == a.S("anbieter")) ?? throw new AppError("Bitte zuerst einen Anbieter antippen.");
            var adresse = a.S("adresse").Trim();
            if (p.Id == "OUTLOOK")
            {
                if (Mail.OutlookSender == null) throw new AppError("Outlook ist auf diesem Gerät nicht verfügbar. Bitte einen anderen Anbieter wählen.");
                if (adresse.Length > 0 && !adresse.Contains('@')) throw new AppError("Bitte eine gültige E-Mail-Adresse eintragen.");
                Db.SetCfg("MAIL_WEG", "OUTLOOK");
                if (adresse.Length > 0) Db.SetCfg("MAIL_ABSENDER", adresse);
            }
            else
            {
                if (!adresse.Contains('@') || adresse.Contains(' ')) throw new AppError("Bitte Ihre vollständige E-Mail-Adresse eintragen (z. B. name@gmx.de).");
                var host = p.Host.Length > 0 ? p.Host : a.S("host").Trim().ToLowerInvariant();
                if (host.Length == 0) throw new AppError("Bitte den SMTP-Server Ihres Anbieters eintragen.");
                var port = p.Host.Length > 0 ? p.Port : a.I("port", 587);
                if (port <= 0 || port > 65535) throw new AppError("Bitte einen gültigen Port eintragen (meist 587 oder 465).");
                var benutzer = p.Host.Length > 0 || a.S("benutzer").Trim().Length == 0 ? adresse : a.S("benutzer").Trim();
                var pw = a.S("passwort");
                var alt = Db.Cfg("SMTP_BENUTZER");
                if (pw.Length == 0 && (alt != benutzer || !Mail.HasSmtpPassword())) throw new AppError("Bitte das Passwort des Postfachs eintragen.");
                Db.SetCfg("MAIL_WEG", "SMTP");
                Db.SetCfg("SMTP_HOST", host);
                Db.SetCfg("SMTP_PORT", port);
                Db.SetCfg("SMTP_BENUTZER", benutzer);
                Db.SetCfg("MAIL_ABSENDER", adresse);
                if (pw.Length > 0) Mail.SetSmtpPassword(pw);
            }
            Db.SetCfg("MAIL_ANBIETER", p.Id);
            Db.SetCfg("MAIL_KOPIE_AN", a.B("kopie") && adresse.Length > 0 ? adresse : "");
            Audit.LogEvent("EINSTELLUNG", "E-Mail", p.Id, $"{adresse} | Kopie an mich: {(a.B("kopie") ? "ja" : "nein")}");
            return MailSetup();
        };

        // Testmail an die eigene Adresse – über denselben Versandweg wie echte E-Mails; gemeldet wird das tatsächliche Ergebnis.
        M["mail.setup.test"] = _ =>
        {
            Security.Require("RICHTLINIEN");
            var an = Db.Cfg("MAIL_ABSENDER").Length > 0 ? Db.Cfg("MAIL_ABSENDER") : Db.Cfg("SMTP_BENUTZER");
            if (!Mail.Eingerichtet()) return new { ok = false, meldung = "Die E-Mail ist noch nicht vollständig eingerichtet. Bitte zuerst speichern." };
            if (!an.Contains('@')) return new { ok = false, meldung = "Bitte zuerst Ihre E-Mail-Adresse eintragen und speichern – dorthin geht die Testmail." };
            var fehler = Mail.SendTest(an);
            return fehler.Length == 0
                ? new { ok = true, meldung = $"Die Testmail wurde an {an} übergeben ({Db.Cfg("MAIL_WEG")}). Bitte im Postfach nachsehen, ob sie angekommen ist." }
                : new { ok = false, meldung = Mail.Hinweis(fehler) };
        };
    }
}
