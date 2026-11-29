using System.Runtime.InteropServices;
using AVTool.Core;

namespace AVTool.App;

/// <summary>Passwortablage in der Windows-Anmeldeinformationsverwaltung (Credential Manager).</summary>
public class WindowsSecretStore : ISecretStore
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public int Flags; public int Type; public string TargetName; public string? Comment; public long LastWritten;
        public int CredentialBlobSize; public IntPtr CredentialBlob; public int Persist; public int AttributeCount; public IntPtr Attributes;
        public string? TargetAlias; public string UserName;
    }
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CredWriteW(ref CREDENTIAL cred, int flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool CredReadW(string target, int type, int flags, out IntPtr cred);
    [DllImport("advapi32.dll")] private static extern void CredFree(IntPtr cred);

    private static string Target(string service, string user) => service + ":" + user;

    public string? Get(string service, string user)
    {
        if (!CredReadW(Target(service, user), 1, 0, out var p)) return null;
        try
        {
            var c = Marshal.PtrToStructure<CREDENTIAL>(p);
            return c.CredentialBlobSize > 0 ? Marshal.PtrToStringUni(c.CredentialBlob, c.CredentialBlobSize / 2) : "";
        }
        finally { CredFree(p); }
    }

    public void Set(string service, string user, string secret)
    {
        var blob = Marshal.StringToCoTaskMemUni(secret);
        try
        {
            var c = new CREDENTIAL { Type = 1, TargetName = Target(service, user), CredentialBlobSize = secret.Length * 2, CredentialBlob = blob, Persist = 2, UserName = user };
            if (!CredWriteW(ref c, 0)) throw new AppError("Das Passwort konnte nicht in der Windows-Anmeldeinformationsverwaltung gespeichert werden.");
        }
        finally { Marshal.FreeCoTaskMem(blob); }
    }
}

/// <summary>E-Mail-Versand ueber ein lokal installiertes (klassisches) Outlook.</summary>
public static class OutlookSender
{
    public static string Send(Row r)
    {
        try
        {
            var t = Type.GetTypeFromProgID("Outlook.Application");
            if (t == null) return "Outlook ist auf diesem Gerät nicht installiert (klassisches Outlook erforderlich).";
            dynamic app = Activator.CreateInstance(t)!;
            dynamic m = app.CreateItem(0);
            m.To = r.S("An");
            if (r.S("Kopie").Length > 0) m.BCC = r.S("Kopie");
            m.Subject = r.S("Betreff");
            m.Body = r.S("Text").Replace("\n", "\r\n");
            if (r.S("Anhang").Length > 0) m.Attachments.Add(r.S("Anhang"));
            m.Send();
            return "";
        }
        catch (Exception e) { return "Outlook: " + e.Message; }
    }
}
