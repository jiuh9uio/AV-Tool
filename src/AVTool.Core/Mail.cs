using System.Globalization;
using System.Text;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;
using static AVTool.Core.Util;

namespace AVTool.Core;

/// <summary>Speicher für Geheimnisse (SMTP-Passwort). Die Oberfläche setzt unter Windows eine Implementierung auf Basis der
/// Anmeldeinformationsverwaltung; Passwörter liegen nie in der Datenbank.</summary>
public interface ISecretStore
{
    string? Get(string service, string user);
    void Set(string service, string user, string secret);
}

/// <summary>Standard: Geheimnisse nur im Arbeitsspeicher (gehen mit dem Programmende verloren).</summary>
public sealed class MemorySecretStore : ISecretStore
{
    private readonly Dictionary<string, string> _werte = new();
    public string? Get(string service, string user) => _werte.TryGetValue(service + "\n" + user, out var v) ? v : null;
    public void Set(string service, string user, string secret) => _werte[service + "\n" + user] = secret;
}

/// <summary>E-Mail-Anbindung mit lokaler Warteschlange (tblVersand).
///
/// Versandwege: SMTP (MailKit; Port 465 = SSL/TLS, sonst STARTTLS; Benutzer/Passwort) und OUTLOOK (über <see cref="OutlookSender"/>,
/// den die Oberfläche unter Windows bereitstellt).
/// NICHT implementiert: OAuth 2.0 für SMTP. Passwörter liegen ausschließlich im <see cref="ISecretStore"/>, nie in der Datenbank.</summary>
public static class Mail
{
    public const string CredService = "AVTool-SMTP";

    /// <summary>Speicher für das SMTP-Passwort (Standard: nur Arbeitsspeicher).</summary>
    public static ISecretStore Secrets { get; set; } = new MemorySecretStore();

    /// <summary>Optionaler Versand über Outlook: liefert Fehlertext oder "" bei Erfolg. Standard: null (nicht verfügbar).</summary>
    public static Func<Row, string>? OutlookSender { get; set; }

    /// <summary>Übergibt die E-Mail an den konfigurierten Versandweg. Rückgabe: Fehlertext ("" = Erfolg). Für Tests austauschbar.</summary>
    public static Func<Row, string> Transport { get; set; } = DefaultTransport;

    public static void SetSmtpPassword(string pw)
    {
        try
        {
            Secrets.Set(CredService, Db.Cfg("SMTP_BENUTZER"), pw);
        }
        catch (Exception e)
        {
            throw new AppError($"Das Passwort konnte nicht gespeichert werden: {e.Message}");
        }
        Audit.LogEvent("SMTP_PASSWORT_GESETZT", "System", Db.Cfg("SMTP_BENUTZER"));
    }

    private static string GetPassword()
    {
        try
        {
            return Secrets.Get(CredService, Db.Cfg("SMTP_BENUTZER")) ?? "";
        }
        catch (Exception)
        {
            return "";
        }
    }

    public static bool HasSmtpPassword() => GetPassword().Length > 0;

    public static string RenderTemplate(string schluessel, string vid, int cid, bool alsBetreff)
    {
        var tpl = Db.Get("tblVorlagen", schluessel);
        if (tpl == null) throw new AppError("E-Mail-Vorlage nicht gefunden: " + schluessel);
        string t = tpl.S(alsBetreff ? "Betreff" : "Text");
        var ctx = Contract.BuildContext(vid);
        var k = Agreement.KundeOf(vid);
        var v = Agreement.GetVorgang(vid);
        ctx["P_ANREDE"] = Agreement.Anrede(k);
        ctx["P_FIRMA_BANK"] = Db.Cfg("FIRMA_BANK");
        ctx["P_VERSION"] = "";
        ctx["P_PDF_HASH"] = "";
        ctx["P_DATUM"] = FmtDate(v.D("Datum"));
        if (cid > 0)
        {
            var c = Contract.GetContract(cid);
            ctx["P_VERSION"] = Str(c.I("Version"));
            ctx["P_PDF_HASH"] = Nz(c.S("PdfHash"), "(noch nicht abgeschlossen)");
        }
        string anz = "";
        if (ctx.N("ANZAHLUNG_BETRAG_NUM") > 0)
            anz = $"Bitte überweisen Sie die vereinbarte Anzahlung von {FmtEuro(ctx.N("ANZAHLUNG_BETRAG_NUM"))} bis zum {FmtDate(v.D("AnzahlungFaellig"))} unter Angabe der Vorgangsnummer {vid}.\n\n";
        ctx["P_ANZAHLUNG_TEXT"] = anz;
        ctx["P_ANZAHLUNG_BETRAG"] = FmtEuro(ctx.N("ANZAHLUNG_BETRAG_NUM"));
        return Contract.FillText(t, ctx);
    }

    /// <summary>Stellt eine E-Mail in die lokale Warteschlange. Rückgabe: ID des Versandauftrags.</summary>
    public static int Enqueue(string vid, int cid, string an, string kopie, string betreff, string text, string anhang)
    {
        if (!Nz(an).Contains('@')) throw new AppError("Keine gültige Empfängeradresse hinterlegt.");
        int mid = Db.InsertId("tblVersand", new Row
        {
            ["VorgangID"] = vid, ["VertragID"] = cid, ["An"] = an, ["Kopie"] = kopie ?? "", ["Betreff"] = betreff ?? "", ["Text"] = text ?? "",
            ["Anhang"] = anhang ?? "", ["Status"] = "WARTEND", ["ErstelltAm"] = IsoStamp(), ["Versuche"] = 0, ["Weg"] = Db.Cfg("MAIL_WEG"),
        });
        Audit.LogEvent("VERSAND_EINGEREIHT", "Vertrag", cid, $"{an} | {betreff}");
        return mid;
    }

    private static MimeMessage Message(Row row)
    {
        var m = new MimeMessage();
        string von = Db.Cfg("MAIL_ABSENDER");
        if (von.Length == 0) von = Db.Cfg("SMTP_BENUTZER");
        m.From.Add(MailboxAddress.Parse(von));
        foreach (var a in row.S("An").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            m.To.Add(MailboxAddress.Parse(a));
        foreach (var a in row.S("Kopie").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            m.Bcc.Add(MailboxAddress.Parse(a));
        m.Subject = row.S("Betreff");
        var b = new BodyBuilder { TextBody = row.S("Text") };
        if (row.B("Anhang")) b.Attachments.Add(row.S("Anhang"));
        m.Body = b.ToMessageBody();
        return m;
    }

    private static string SendSmtp(Row row)
    {
        string host = Db.Cfg("SMTP_HOST");
        if (host.Length == 0) return "SMTP-Server ist nicht konfiguriert.";
        string pw = GetPassword();
        if (pw.Length == 0) return "Kein SMTP-Passwort im Schlüsselspeicher des Betriebssystems hinterlegt (Einstellungen > E-Mail).";
        int port = (int)Db.CfgN("SMTP_PORT");
        if (port == 0) port = 465;
        try
        {
            var msg = Message(row);
            using var s = new SmtpClient { Timeout = 30000 };
            s.Connect(host, port, SocketOption(port));
            s.Authenticate(Db.Cfg("SMTP_BENUTZER"), pw);
            s.Send(msg);
            s.Disconnect(true);
            return "";
        }
        catch (Exception e)
        {
            return $"SMTP: {e.Message} (Internetverbindung, Serverdaten und Passwort prüfen)";
        }
    }

    /// <summary>Verschlüsselung je Port: 465 = TLS von Beginn an (implizit); 587, 25 und alle anderen = STARTTLS (wird erzwungen,
    /// unverschlüsselt wird nie gesendet).</summary>
    public static SecureSocketOptions SocketOption(int port) => port == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;

    /// <summary>Ist ein Versandweg vollständig eingerichtet (SMTP: Server, Benutzer und Passwort; Outlook: Anbindung vorhanden)?</summary>
    public static bool Eingerichtet() => Db.Cfg("MAIL_WEG").ToUpperInvariant() == "SMTP"
        ? Db.Cfg("SMTP_HOST").Length > 0 && Db.Cfg("SMTP_BENUTZER").Length > 0 && HasSmtpPassword()
        : OutlookSender != null;

    /// <summary>Sendet eine Testnachricht über den eingerichteten Versandweg (derselbe Weg wie echte E-Mails). Rückgabe: Fehlertext ("" = Erfolg).</summary>
    public static string SendTest(string an)
    {
        if (!Nz(an).Contains('@')) return "Bitte zuerst eine gültige E-Mail-Adresse eintragen.";
        var row = new Row
        {
            ["An"] = an, ["Kopie"] = "", ["Anhang"] = "", ["VorgangID"] = "", ["Betreff"] = "Testnachricht aus dem Vertragsprogramm",
            ["Text"] = "Diese Nachricht bestätigt, dass der E-Mail-Versand aus dem Programm funktioniert.\n\n" + Db.Cfg("FIRMA_NAME"),
        };
        string fehler;
        try { fehler = (Transport ?? DefaultTransport)(row) ?? ""; }
        catch (Exception e) { fehler = e.Message.Length > 0 ? e.Message : "Unbekannter Fehler"; }
        Audit.LogEvent(fehler.Length == 0 ? "TESTMAIL_GESENDET" : "TESTMAIL_FEHLER", "System", an, fehler);
        return fehler;
    }

    /// <summary>Übersetzt eine Fehlermeldung des Mailservers in einen verständlichen Hinweis (die Originalmeldung bleibt angehängt).</summary>
    public static string Hinweis(string fehler)
    {
        string f = Nz(fehler).ToLowerInvariant();
        string h;
        if (f.Contains("535") || f.Contains("534") || f.Contains("authentic") || f.Contains("credentials") || f.Contains("password") || f.Contains("passwort"))
            h = "Die Anmeldung am Postfach wurde abgelehnt. Bitte E-Mail-Adresse und Passwort prüfen. Bei vielen Anbietern muss außerdem der Zugriff durch andere Programme (POP3/IMAP/SMTP) im Postfach eingeschaltet sein; bei Anmeldung in zwei Schritten ist meist ein eigenes Anwendungspasswort nötig.";
        else if (f.Contains("no such host") || f.Contains("name or service") || f.Contains("nodename") || f.Contains("timed out") || f.Contains("timeout") || f.Contains("unreachable") || f.Contains("refused") || f.Contains("network") || f.Contains("netzwerk") || f.Contains("connection"))
            h = "Der Mailserver ist nicht erreichbar. Bitte die Internetverbindung prüfen; wenn sie besteht, Servername und Port kontrollieren.";
        else if (f.Contains("ssl") || f.Contains("tls") || f.Contains("certificate") || f.Contains("handshake"))
            h = "Die verschlüsselte Verbindung kam nicht zustande. Bitte den Port prüfen: 587 (STARTTLS) oder 465 (SSL/TLS).";
        else if (f.Contains("outlook"))
            h = "Outlook konnte die Nachricht nicht übernehmen. Bitte prüfen, ob Outlook auf diesem PC eingerichtet ist.";
        else h = "Der Versand hat nicht geklappt.";
        return h + "\n\nMeldung des Servers: " + Nz(fehler);
    }

    private static string SendOutlook(Row row)
    {
        var sender = OutlookSender;
        if (sender == null) return "Outlook-Anbindung auf diesem System nicht verfügbar";
        try
        {
            return sender(row) ?? "";
        }
        catch (Exception e)
        {
            return $"Outlook: {e.Message}";
        }
    }

    /// <summary>Standard-Versandweg laut Konfiguration MAIL_WEG (SMTP oder OUTLOOK). Rückgabe: Fehlertext ("" = Erfolg).</summary>
    public static string DefaultTransport(Row row)
        => Db.Cfg("MAIL_WEG").ToUpperInvariant() == "SMTP" ? SendSmtp(row) : SendOutlook(row);

    private static void MarkVersendet(int cid)
    {
        var c = Db.Get("tblVertraege", cid);
        if (c != null && c.S("Status") == "Freigegeben")
        {
            Db.Update("tblVertraege", cid, new Row { ["Status"] = "Versendet" });
            Agreement.SetStatus(c.S("VorgangID"), "Versendet");
        }
    }

    private static void WriteProtokoll(Row row)
    {
        try
        {
            string pfad = Path.Combine(Paths.BereichsOrdner("Versandprotokolle"), $"Versand_{DateTime.Today.ToString("yyyy-MM", CultureInfo.InvariantCulture)}.log");
            File.AppendAllText(pfad,
                string.Join("\t", IsoStamp(), row.S("VorgangID"), row.S("Status"), row.S("An"), row.S("Betreff"), row.S("Anhang"), row.S("Fehler")) + "\n",
                new UTF8Encoding(false));
        }
        catch (Exception)
        {
            // Protokolldatei ist ergänzend; der Versandstatus steht in tblVersand
        }
    }

    /// <summary>Sendet einen Auftrag. true bei erfolgreicher Übergabe an Outlook bzw. den SMTP-Server.
    /// 'GESENDET' dokumentiert die Übergabe, nicht den Zugang beim Empfänger.</summary>
    public static bool SendOne(int mid)
    {
        var row = Db.Get("tblVersand", mid);
        if (row == null) return false;
        if (row.S("Status") == "GESENDET") return true;
        string weg = Db.Cfg("MAIL_WEG").ToUpperInvariant();
        Db.Update("tblVersand", mid, new Row { ["Versuche"] = row.N("Versuche") + 1, ["Weg"] = weg });
        string fehler = "";
        if (row.B("Anhang") && !File.Exists(row.S("Anhang"))) fehler = "Anhang nicht gefunden: " + row.S("Anhang");
        if (fehler.Length == 0)
        {
            try
            {
                fehler = (Transport ?? DefaultTransport)(row) ?? "";
            }
            catch (Exception e)
            {
                fehler = e.Message.Length > 0 ? e.Message : "Unbekannter Fehler";
            }
        }
        if (fehler.Length == 0)
        {
            Db.Update("tblVersand", mid, new Row { ["Status"] = "GESENDET", ["GesendetAm"] = IsoStamp(), ["Fehler"] = "" });
            Agreement.AddJournal(row.S("VorgangID"), "E-Mail", "Versendet: " + row.S("Betreff"),
                $"An: {row.S("An")}\nWeg: {weg}\nAnhang: {row.S("Anhang")}", 0);
            if (row.I("VertragID") > 0) MarkVersendet(row.I("VertragID"));
        }
        else
        {
            Db.Update("tblVersand", mid, new Row { ["Status"] = "FEHLER", ["Fehler"] = fehler.Length > 500 ? fehler.Substring(0, 500) : fehler });
            Audit.LogEvent("VERSAND_FEHLER", "Versand", mid, fehler);
        }
        WriteProtokoll(Db.Get("tblVersand", mid)!);
        return fehler.Length == 0;
    }

    /// <summary>Sendet alle wartenden und fehlgeschlagenen Aufträge erneut. Rückgabe: Zusammenfassung.</summary>
    public static string SendQueued()
    {
        int ok = 0, fehl = 0;
        foreach (var r in Db.AllRows("tblVersand", "ID"))
        {
            if (!InList(r.S("Status"), "WARTEND|FEHLER")) continue;
            if (SendOne(r.I("ID"))) ok++;
            else fehl++;
        }
        return $"{ok} gesendet, {fehl} fehlgeschlagen (verbleiben in der Warteschlange).";
    }

    public static int QueueCount() => Db.AllRows("tblVersand").Count(r => InList(r.S("Status"), "WARTEND|FEHLER"));
}
