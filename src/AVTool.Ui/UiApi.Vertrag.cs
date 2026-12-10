using System.Net;
using System.Text;
using AVTool.Core;

namespace AVTool.Ui;

/// <summary>Vertragsvorschau als HTML – aus demselben Dokumentmodell wie der PDF-Export. Alle Texte werden maskiert.</summary>
public static class DocumentHtml
{
    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");

    public static string Build(DocumentModel m)
    {
        var sb = new StringBuilder(8192);
        sb.Append("<div class=\"doc\">");
        sb.Append("<div class=\"doc-firma\">").Append(E(m.FirmaName.Length > 0 ? m.FirmaName : "[Firmenname]")).Append("</div>");
        sb.Append("<div class=\"doc-kontakt\">").Append(E(m.Kontaktzeile)).Append("</div>");
        if (m.Entwurfsvermerk.Length > 0) sb.Append("<div class=\"doc-entwurf\">").Append(E(m.Entwurfsvermerk)).Append("</div>");
        sb.Append("<div class=\"doc-titel\">").Append(E(m.Titel)).Append("</div>");
        foreach (var k in m.Kopfzeilen) sb.Append("<div class=\"doc-kopf\">").Append(E(k)).Append("</div>");
        foreach (var a in m.Abschnitte)
        {
            if (a.Ueberschrift.Length > 0) sb.Append("<h3>").Append(E(a.Ueberschrift)).Append("</h3>");
            foreach (var abs in a.Absaetze) sb.Append("<p>").Append(E(abs)).Append("</p>");
        }
        sb.Append("<p class=\"doc-ort\">").Append(E(m.Signatur.OrtDatum)).Append("</p>");
        sb.Append("<div class=\"doc-sig\">");
        foreach (var (png, zeile) in new[] { (m.Signatur.KundePng, m.Signatur.KundeZeile), (m.Signatur.FirmaPng, m.Signatur.FirmaZeile) })
        {
            sb.Append("<div><div class=\"doc-sigbild\">");
            if (png != null && png.Length > 0) sb.Append("<img alt=\"Unterschrift\" src=\"data:image/png;base64,").Append(Convert.ToBase64String(png)).Append("\">");
            sb.Append("</div><div class=\"doc-sigzeile\">").Append(E(zeile)).Append("</div></div>");
        }
        sb.Append("</div>");
        if (m.Protokolltext.Length > 0) sb.Append("<p class=\"doc-protokoll\">").Append(E(m.Protokolltext)).Append("</p>");
        if (m.Leistungsverzeichnis.Count > 0)
        {
            sb.Append("<div class=\"doc-anlage\">").Append(E(m.AnlageTitel)).Append("</div>");
            sb.Append("<div class=\"doc-kopf doc-links\">").Append(E(m.AnlageUntertitel)).Append("</div>");
            sb.Append("<table class=\"doc-lv\">");
            for (var i = 0; i < m.Leistungsverzeichnis.Count; i++)
            {
                var z = m.Leistungsverzeichnis[i];
                sb.Append(i == 0 ? "<tr class=\"k\">" : m.IstSummenzeile(i) ? "<tr class=\"s\">" : "<tr>");
                for (var c = 0; c < 5; c++) sb.Append("<td>").Append(E(c < z.Length ? z[c] : "")).Append("</td>");
                sb.Append("</tr>");
            }
            sb.Append("</table>");
        }
        sb.Append("</div>");
        return sb.ToString();
    }
}

public static partial class UiApi
{
    private static int Latest(string vid) { var c = Contract.LatestContractId(vid); return c > 0 ? c : throw new AppError("Es ist noch keine Vertragsversion gespeichert (Schritt »Vertrag«)."); }
    private static int Signed(string vid) { var c = Contract.SignedContractId(vid); return c > 0 ? c : throw new AppError("Es liegt noch kein unterzeichneter Vertrag vor."); }

    /// <summary>Prüft, dass die Version zum Vorgang gehört (die Oberfläche darf keine fremden Verträge ansprechen).</summary>
    private static int NeedVersion(string vid, int cid)
    {
        if (cid <= 0) throw new AppError("Bitte zuerst eine gespeicherte Version auswählen (oder »Speichern und prüfen«).");
        if (Contract.GetContract(cid).S("VorgangID") != vid) throw new AppError("Diese Vertragsversion gehört nicht zum geöffneten Vorgang.");
        return cid;
    }

    /// <summary>Vertragsansicht. cid: 0 = Live-Vorschau, -1 = automatisch (jüngste Version, wenn sie dem Stand der Absprache entspricht).</summary>
    private static object VertragData(string vid, int cid)
    {
        var intern = Intern;
        var versionen = new List<object> { new { cid = 0, text = "Live-Vorschau (aktueller Stand der Absprache)" } };
        var ids = new List<int> { 0 };
        foreach (var c in Db.Find("tblVertraege", new Row { ["VorgangID"] = vid }, "Version"))
        {
            versionen.Add(new { cid = c.I("ID"), text = $"Version {c.I("Version")} – {c.S("Art")} – {c.S("Status")}" });
            ids.Add(c.I("ID"));
        }
        var impact = Contract.ChangeImpact(vid);
        if (cid < 0) cid = ids.Count > 1 && impact.Count == 0 ? ids[^1] : 0;
        if (!ids.Contains(cid)) cid = 0;
        var html = DocumentHtml.Build(DocumentPdf.Build(cid, cid > 0 && Contract.IsLocked(cid), cid > 0 ? null : vid));
        var findings = new List<object>();
        var detail = "";
        var gesamt = "";
        if (intern)
        {
            var liste = cid > 0 ? LegalCheck.Findings(cid, "VALIDIERUNG") : new List<Row>();
            var klauseln = cid > 0 ? Contract.StoredClauses(cid) : new List<Row>();
            var bibliothek = liste.Count > 0 ? Db.AllRows("tblKlauseln").GroupBy(x => x.S("KlauselKey")).ToDictionary(g => g.Key, g => g.Last()) : new();
            foreach (var f in liste)
            {
                var nr = f.I("KlauselNr");
                var s = $"[{StufeText(f.S("Stufe"))}] {f.S("Titel")}\n\nBegründung: {f.S("Begruendung")}\nRechtsgrundlage: {f.S("Rechtsgrundlage")}\n";
                foreach (var (t, feld) in new[] { ("Angriffspunkte", "Angriffspunkte"), ("Verbesserung", "Vorschlag"), ("Alternative Formulierung", "Alternative") })
                    if (f.S(feld).Length > 0) s += $"{t}: {f.S(feld)}\n";
                s += $"Prüfdatum: {Util.FmtDate(f["Pruefdatum"])}\nVerifizierungsstatus: {f.S("Verifizierung")}\n";
                var k = klauseln.FirstOrDefault(x => x.I("Nr") == nr);
                if (k != null && bibliothek.TryGetValue(k.S("KlauselKey"), out var lib)) s += $"\nErläuterung zur Klausel ({k.S("KlauselKey")}): {lib.S("Erlaeuterung")}\n";
                findings.Add(new { stufe = f.S("Stufe"), stufeText = StufeText(f.S("Stufe")), titel = (nr is > 0 and < 900 ? $"§ {nr}  " : "") + f.S("Titel"), detail = s + "\n" + LegalCheck.DISCLAIMER });
            }
            if (liste.Count > 0) gesamt = LegalCheck.WorstLevel(cid);
            detail = cid == 0 ? "Live-Vorschau: Zum Prüfen bitte zuerst eine Version speichern.\n\n" + LegalCheck.DISCLAIMER
                : liste.Count == 0 ? "Diese Version wurde noch nicht geprüft.\n\n" + LegalCheck.DISCLAIMER
                : $"Feststellung antippen für Begründung, Rechtsgrundlage, Angriffspunkte und Verbesserungsvorschlag.\n{LegalCheck.DISCLAIMER}";
        }
        var cur = cid > 0 ? Contract.GetContract(cid) : null;
        return new
        {
            versionen, cid, html, intern,
            status = cur?.S("Status") ?? "",
            gesperrt = cur != null && cur.N("Gesperrt") == 1,
            nachtrag = Contract.SignedContractId(vid) > 0,
            impact = intern && impact.Count > 0 ? $"Die Absprache weicht von der letzten Vertragsversion ab ({impact.Count} Bestandteile) – bitte neue Version bzw. Nachtrag speichern." : "",
            findings, detail,
            gesamt, gesamtText = gesamt.Length > 0 ? StufeText(gesamt) : "",
            disclaimer = LegalCheck.DISCLAIMER,
        };
    }

    private static object AbschlussData(string vid)
    {
        var cid = Contract.LatestContractId(vid);
        var hinweis = "Die Unterschrift auf dem Display ist eine einfache elektronische Signatur. Sie ist keine qualifizierte elektronische Signatur und ersetzt nicht die gesetzliche Schriftform. Zur Beweissicherung wird die Vertragskopie mit Prüfwert unmittelbar per E-Mail versendet.";
        if (cid == 0)
            return new
            {
                cid = 0, hinweis, bestaetigt = false, freigegeben = false, sigKunde = false, sigFirma = false, abgeschlossen = false,
                kopf = "Es ist noch keine Vertragsversion gespeichert.",
                stand = new List<object> { new { k = "Nächster Schritt", v = "Bitte im Schritt »6 Vertrag« eine Version speichern, prüfen und freigeben." } },
                pruefwerte = "",
            };
        var c = Contract.GetContract(cid);
        var stand = new List<object>
        {
            new { k = "Status", v = c.S("Status") + (c.N("Gesperrt") == 1 ? "  (gesperrt – Änderungen nur per Nachtrag)" : "") },
            new { k = "Erstellt", v = $"{Util.FmtDate(c["ErstelltAm"])} von {c.S("ErstelltVon")}" },
        };
        if (Intern) stand.Add(new { k = "Prüfung", v = LegalCheck.HasRun(cid) ? $"Prüfergebnis: {StufeText(LegalCheck.WorstLevel(cid))}" : "noch nicht durchgeführt" });
        stand.Add(new { k = "Freigabe", v = c.S("FreigabeVon").Length > 0 ? $"{c.S("FreigabeVon")} am {Util.FmtDate(c["FreigabeAm"])}" : "ausstehend" });
        stand.Add(new { k = "Inhalt bestätigt", v = c.N("Bestaetigt") == 1 ? "ja" : "nein" });
        stand.Add(new { k = "Unterschrift Auftraggeber", v = c.S("SigKundeAm").Length > 0 ? $"{c.S("SigKundeName")}, {c.S("SigKundeAm")}" : "ausstehend" });
        stand.Add(new { k = "Unterschrift Unternehmen", v = c.S("SigFirmaAm").Length > 0 ? $"{c.S("SigFirmaName")}, {c.S("SigFirmaAm")}" : "ausstehend" });
        stand.Add(new { k = "Signaturart", v = "einfache elektronische Signatur" });
        var pw = $"Prüfwert Vertragstext (SHA-256):\n{c.S("TextHash")}";
        if (c.S("PdfHash").Length > 0) pw += $"\n\nAbgeschlossen: {c.S("AbgeschlossenAm")}\nPrüfwert PDF (SHA-256):\n{c.S("PdfHash")}\n{c.S("PdfPfad")}";
        return new
        {
            cid, hinweis,
            kopf = $"{c.S("Art")} – Version {c.I("Version")}",
            bestaetigt = c.N("Bestaetigt") == 1,
            freigegeben = c.S("FreigabeVon").Length > 0,
            sigKunde = c.S("SigKundeAm").Length > 0,
            sigFirma = c.S("SigFirmaAm").Length > 0,
            abgeschlossen = c.N("Gesperrt") == 1 && c.S("PdfHash").Length > 0,
            stand, pruefwerte = pw,
        };
    }

    /// <summary>Anhang und tatsächliche Vorlage einer E-Mail (VERTRAG = je nach Stand Entwurf oder unterzeichnete Fassung).</summary>
    private static (string Vorlage, int Cid, string Anhang) MailZiel(string vid, string vorlage)
    {
        var cid = Latest(vid);
        var c = Contract.GetContract(cid);
        switch (vorlage)
        {
            case "VERTRAG":
                return c.N("Gesperrt") == 1 ? ("VERTRAG_UNTERZEICHNET", cid, c.S("PdfPfad")) : ("VERTRAG_ENTWURF", cid, DocumentPdf.ExportPdf(cid, false));
            case "VERTRAG_UNTERZEICHNET":
                return (vorlage, cid, c.S("PdfPfad"));
            case "ANZAHLUNG_ANFORDERUNG":
            case "ERINNERUNG_UNTERSCHRIFT":
                return (vorlage, cid, "");
            default: throw new AppError("Unbekannte E-Mail-Vorlage.");
        }
    }

    private static void RegVertrag()
    {
        M["vertrag.view"] = a => VertragData(a.S("vid"), a.I("cid"));

        // »Speichern und prüfen«: neue Version (bzw. Nachtrag); intern folgt sofort die Regelprüfung.
        M["vertrag.save"] = a =>
        {
            var vid = a.S("vid");
            var meldungen = new List<string>();
            if (Intern && Policy.HasBlocker(vid))
                meldungen.Add("Hinweis: Es bestehen Verstöße gegen Unternehmensrichtlinien oder Beratungsregeln (siehe intern »Kalkulation«). Die Version wird gespeichert, die Freigabe ist jedoch eingeschränkt.\n\n" + Policy.AsText(vid));
            var cid = Contract.CreateDraft(vid);
            if (Intern)
            {
                var s = LegalCheck.Run(cid);
                meldungen.Add($"Prüfung abgeschlossen. Gesamtergebnis: {StufeText(s)}\n\n{LegalCheck.DISCLAIMER}");
            }
            return new { head = Head(vid), data = VertragData(vid, cid), meldungen };
        };
        M["vertrag.check"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var cid = NeedVersion(vid, a.I("cid"));
            var s = LegalCheck.Run(cid);
            return new { head = Head(vid), data = VertragData(vid, cid), meldungen = new[] { $"Prüfung abgeschlossen. Gesamtergebnis: {StufeText(s)}\n\n{LegalCheck.DISCLAIMER}" } };
        };
        M["vertrag.adversarial"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var cid = NeedVersion(vid, a.I("cid"));
            var n = Adversarial.Run(cid);
            return new
            {
                titel = $"Gegenprüfung ({n} Angriffspunkte) und Verbesserungsvorschläge",
                text = "ANGRIFFSPUNKTE AUS SICHT DER GEGENSEITE\n\n" + LegalCheck.Report(cid, "GEGENPRUEFUNG") +
                       "\n\nRECHTLICH ZULÄSSIGE VERBESSERUNGEN (ZWEITE INSTANZ)\n\n" + LegalCheck.Report(cid, "VERBESSERUNG") + "\n\n" + LegalCheck.DISCLAIMER,
                data = VertragData(vid, cid),
            };
        };
        M["vertrag.report"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var cid = NeedVersion(vid, a.I("cid"));
            var instanz = a.S("instanz") == "GEGENPRUEFUNG" ? "GEGENPRUEFUNG" : "VALIDIERUNG";
            var t = LegalCheck.Report(cid, instanz);
            return new { text = (t.Length > 0 ? t : "Noch nicht durchgeführt.") + "\n\n" + LegalCheck.DISCLAIMER };
        };
        M["vertrag.approve"] = a =>
        {
            var vid = a.S("vid");
            Security.Require("INTERN_SEHEN");
            var cid = NeedVersion(vid, a.I("cid"));
            if (!LegalCheck.HasRun(cid)) LegalCheck.Run(cid);
            var s = LegalCheck.WorstLevel(cid);
            var hinweis = a.S("hinweis").Trim();
            if ((LegalCheck.Rank(s) >= 3 || Policy.HasBlocker(vid)) && hinweis.Length == 0)
                return new
                {
                    eingabe = (object?)new
                    {
                        titel = "Freigabe mit Risiko",
                        frage = $"Prüfergebnis: {StufeText(s)}{(Policy.HasBlocker(vid) ? " / Richtlinienverstöße" : "")}. Bitte die Begründung der Freigabe dokumentieren (z. B. anwaltliche Freigabe, Entscheidung der Geschäftsführung):",
                    },
                    meldung = "", head = (object?)null, data = (object?)null,
                };
            Contract.Approve(cid, hinweis);
            return new { eingabe = (object?)null, meldung = "Version freigegeben. Der Vertrag kann jetzt im Schritt »7 Unterschrift« unterzeichnet werden.", head = (object?)Head(vid), data = (object?)VertragData(vid, cid) };
        };
        M["vertrag.pdf"] = a =>
        {
            var vid = a.S("vid");
            var cid = NeedVersion(vid, a.I("cid"));
            var c = Contract.GetContract(cid);
            Open(c.N("Gesperrt") == 1 && c.S("PdfPfad").Length > 0 ? c.S("PdfPfad") : DocumentPdf.ExportPdf(cid, false));
            return true;
        };
        M["vertrag.compare"] = a =>
        {
            var vid = a.S("vid");
            var cid = a.I("cid");
            if (cid == 0)
            {
                if (Contract.LatestContractId(vid) == 0) throw new AppError("Es gibt noch keine gespeicherte Version zum Vergleichen.");
                return new { titel = "Vergleich: letzte Version → aktueller Stand", text = Contract.DiffAsText(Contract.ChangeImpact(vid)) };
            }
            NeedVersion(vid, cid);
            var ids = Db.Find("tblVertraege", new Row { ["VorgangID"] = vid }, "Version").Select(c => c.I("ID")).ToList();
            var i = ids.IndexOf(cid);
            if (i <= 0) throw new AppError("Zu dieser Version gibt es keine Vorgängerversion.");
            return new { titel = "Vergleich mit der Vorgängerversion", text = Contract.DiffAsText(Contract.DiffVersions(ids[i - 1], cid)) };
        };

        // ---- Unterschrift / Abschluss
        M["abschluss.pdf"] = a =>
        {
            var cid = Latest(a.S("vid"));
            var c = Contract.GetContract(cid);
            Open(c.N("Gesperrt") == 1 ? c.S("PdfPfad") : DocumentPdf.ExportPdf(cid, false));
            return true;
        };
        // Drucken: nach dem Abschluss die unterzeichnete PDF, davor die Entwurfs-PDF (mit Entwurfsvermerk).
        M["abschluss.drucken"] = a =>
        {
            var vid = a.S("vid");
            var cid = a.I("cid") > 0 ? NeedVersion(vid, a.I("cid")) : Latest(vid);
            var c = Contract.GetContract(cid);
            var pfad = c.N("Gesperrt") == 1 && c.S("PdfPfad").Length > 0 ? c.S("PdfPfad") : DocumentPdf.ExportPdf(cid, false);
            if (!File.Exists(pfad)) throw new AppError("Datei nicht gefunden: " + pfad);
            Host.PrintFile(pfad);
            return new { entwurf = c.N("Gesperrt") != 1 };
        };
        M["abschluss.bestaetigen"] = a =>
        {
            var vid = a.S("vid");
            var cid = Latest(vid);
            if (Contract.GetContract(cid).S("Status") is not ("Freigegeben" or "Versendet")) throw new AppError("Die Vertragsversion muss zuerst geprüft und freigegeben werden (Schritt »6 Vertrag«).");
            Contract.SetBestaetigt(cid, a.B("wert"));
            return AbschlussData(vid);
        };
        M["abschluss.signInfo"] = a =>
        {
            var vid = a.S("vid");
            var rolle = a.S("rolle") == "FIRMA" ? "FIRMA" : "KUNDE";
            var cid = Latest(vid);
            Contract.AssertEditable(cid);
            var c = Contract.GetContract(cid);
            if (c.S("Status") is not ("Freigegeben" or "Versendet")) throw new AppError("Nur freigegebene Vertragsversionen können unterzeichnet werden (Schritt »6 Vertrag«: prüfen und freigeben).");
            if (rolle == "KUNDE" && c.N("Bestaetigt") != 1) throw new AppError("Bitte zuerst die ausdrückliche Bestätigung des Vertragsinhalts durch den Auftraggeber einholen (Schritt 2).");
            string name;
            if (rolle == "KUNDE")
            {
                var k = Agreement.KundeOf(vid);
                name = (k.S("Vorname") + " " + k.S("Nachname")).Trim();
                if (k.S("Firma").Length > 0 && name.Length > 0) name += $" (für {k.S("Firma")})";
            }
            else name = Security.UserName;
            return new
            {
                rolle, name,
                titel = "Unterschrift " + (rolle == "KUNDE" ? "Auftraggeber" : "Unternehmensvertreter"),
                text = $"{c.S("Art")} Version {c.I("Version")} zu Vorgang {vid}. Mit der Unterschrift wird der Vertrag in der angezeigten Fassung angenommen. Bitte mit Finger oder Stift im weißen Feld unterschreiben.",
            };
        };
        M["abschluss.sign"] = a =>
        {
            var vid = a.S("vid");
            var rolle = a.S("rolle") == "FIRMA" ? "FIRMA" : "KUNDE";
            var cid = Latest(vid);
            Contract.AssertEditable(cid);
            if (rolle == "KUNDE" && Contract.GetContract(cid).N("Bestaetigt") != 1) throw new AppError("Bitte zuerst die ausdrückliche Bestätigung des Vertragsinhalts durch den Auftraggeber einholen (Schritt 2).");
            var png = a.S("png");
            var komma = png.IndexOf(',');
            if (png.StartsWith("data:", StringComparison.Ordinal) && komma > 0) png = png[(komma + 1)..];
            byte[] bild;
            try { bild = Convert.FromBase64String(png); } catch (FormatException) { throw new AppError("Die Unterschrift liegt nicht als PNG-Bild vor."); }
            if (bild.Length == 0) throw new AppError("Die Unterschrift ist leer.");
            var tinte = a.S("tinte");
            SignatureStore.Save(cid, rolle, a.S("name").Trim(), bild, tinte.Length > 0 ? Encoding.UTF8.GetBytes(tinte) : null);
            return AbschlussData(vid);
        };
        M["abschluss.final"] = a =>
        {
            var vid = a.S("vid");
            var cid = Latest(vid);
            var pfad = DocumentPdf.FinalizeSigned(cid);
            try { Backup.BackupNow(true); } catch { /* Sicherung ist nicht kritisch für den Abschluss */ }
            return new { pfad, frage = $"Vertrag abgeschlossen.\n{pfad}\n\nJetzt per E-Mail an den Kunden senden?", head = Head(vid), data = AbschlussData(vid) };
        };
        M["abschluss.openSigned"] = a => { Open(Contract.GetContract(Signed(a.S("vid"))).S("PdfPfad")); return true; };
        M["abschluss.integritaet"] = a => new
        {
            meldung = Contract.VerifyIntegrity(Signed(a.S("vid"))) + "\n\nHinweis: Der Referenzwert liegt in der Datenbank und in der Begleitdatei *.sha256.txt. Für einen belastbaren Nachweis sollte er zusätzlich extern aufbewahrt werden (z. B. in der an den Kunden gesendeten E-Mail).",
        };

        // ---- E-Mail
        M["mail.prepare"] = a =>
        {
            var vid = a.S("vid");
            var (vorlage, cid, anhang) = MailZiel(vid, a.S("vorlage"));
            return new
            {
                vorlage,
                eingerichtet = Mail.Eingerichtet(),
                an = Agreement.KundeOf(vid).S("Email"),
                cc = Db.Cfg("MAIL_KOPIE_AN"),
                betreff = Mail.RenderTemplate(vorlage, vid, cid, true),
                text = Mail.RenderTemplate(vorlage, vid, cid, false),
                fuss = $"Anhang: {(anhang.Length > 0 ? Path.GetFileName(anhang) : "(keiner)")}     Versandweg: {Db.Cfg("MAIL_WEG")}",
            };
        };
        M["mail.send"] = a =>
        {
            var vid = a.S("vid");
            var (_, cid, anhang) = MailZiel(vid, a.S("vorlage"));
            var id = Mail.Enqueue(vid, cid, a.S("an").Trim(), a.S("cc").Trim(), a.S("betreff"), a.S("text").Replace("\r\n", "\n"), anhang);
            string meldung;
            if (!a.B("sofort")) meldung = "E-Mail in die Warteschlange gelegt.";
            else if (Mail.SendOne(id)) meldung = $"E-Mail wurde übergeben ({Db.Cfg("MAIL_WEG")}). Versandzeitpunkt und Status sind in der Vorgangsakte dokumentiert.";
            else meldung = "Der Versand ist fehlgeschlagen. Die E-Mail bleibt in der lokalen Warteschlange und kann später erneut gesendet werden.\n\n" + Db.Get("tblVersand", id)!.S("Fehler");
            return new { meldung, data = AbschlussData(vid) };
        };
    }
}
