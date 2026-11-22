using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Lozinka naloga pod kojim radi desktop, proverena preko PAM-a (servis "cloudandbear-lock", vidi deploy/).
/// Radi bez root prava: pam_unix proverava lozinku sopstvenog naloga preko pomoćnog programa unix_chkpwd.
/// Na uređaju servis ne sme da ima NoNewPrivileges, inače unix_chkpwd ne može da pročita lozinku.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class PamAuthService : IAuthService
{
    private const string PamService = "cloudandbear-lock";
    private const int PamSuccess = 0;
    private const int PamPromptEchoOff = 1;
    private const int PamConvErr = 19;

    private readonly string _passwd;

    /// <param name="passwd">Program za stanje naloga (test zadaje svoj).</param>
    public PamAuthService(string passwd = "passwd")
    {
        _passwd = passwd;
    }

    public string UserName { get; } = Environment.UserName;

    public string? Hint => null;

    public async Task<LockCheck> CheckAsync()
    {
        // "passwd -S": "cloudandbear P 2026-11-22 0 99999 7 -1" (P = ima lozinku, L = zaključan, NP = bez lozinke)
        var result = await ProcessRunner.RunAsync(_passwd, ["-S"], timeoutSeconds: 5);
        if (!result.Ok)
            return new LockCheck(false, $"Ne mogu da proverim lozinku naloga {UserName}: {ProcessRunner.FirstLine(result)}");

        var fields = result.Output.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return fields.Length >= 2 && fields[1] == "P"
            ? new LockCheck(true)
            : new LockCheck(false, $"Nalog {UserName} nema lozinku (postavi je komandom: passwd), pa se ekran ne zaključava.");
    }

    public Task<bool> VerifyAsync(string password) => Task.Run(() => Authenticate(UserName, password));

    // ---- PAM ----

    [StructLayout(LayoutKind.Sequential)]
    private struct PamMessage
    {
        public int MsgStyle;
        public IntPtr Msg;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PamResponse
    {
        public IntPtr Resp;
        public int RespRetcode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PamConv
    {
        public IntPtr Conv;
        public IntPtr AppData;
    }

    private delegate int ConvDelegate(int numMsg, IntPtr msg, IntPtr resp, IntPtr appData);

    [DllImport("libpam.so.0")] private static extern int pam_start(string service, string user, ref PamConv conv, out IntPtr handle);
    [DllImport("libpam.so.0")] private static extern int pam_authenticate(IntPtr handle, int flags);
    [DllImport("libpam.so.0")] private static extern int pam_acct_mgmt(IntPtr handle, int flags);
    [DllImport("libpam.so.0")] private static extern int pam_end(IntPtr handle, int status);
    [DllImport("libc")] private static extern IntPtr calloc(UIntPtr count, UIntPtr size);
    [DllImport("libc")] private static extern IntPtr strdup(string text);

    /// <summary>PAM traži lozinku kroz "razgovor": na svako pitanje bez odjeka odgovaramo lozinkom.</summary>
    private static bool Authenticate(string user, string password)
    {
        ConvDelegate conversation = (count, messages, responses, _) =>
        {
            // PAM oslobađa odgovore sa free(), zato se prave libc-ovim calloc i strdup
            var array = calloc((UIntPtr)(uint)count, (UIntPtr)(uint)Marshal.SizeOf<PamResponse>());
            if (array == IntPtr.Zero) return PamConvErr;

            for (var i = 0; i < count; i++)
            {
                // msg je niz pokazivača na PamMessage
                var message = Marshal.PtrToStructure<PamMessage>(Marshal.ReadIntPtr(messages, i * IntPtr.Size));
                if (message.MsgStyle != PamPromptEchoOff) continue;

                var response = new PamResponse { Resp = strdup(password) };
                Marshal.StructureToPtr(response, array + i * Marshal.SizeOf<PamResponse>(), false);
            }

            Marshal.WriteIntPtr(responses, array);
            return PamSuccess;
        };

        var conv = new PamConv { Conv = Marshal.GetFunctionPointerForDelegate(conversation), AppData = IntPtr.Zero };
        var started = pam_start(PamService, user, ref conv, out var handle);
        if (started != PamSuccess) return false;

        try
        {
            var ok = pam_authenticate(handle, 0) == PamSuccess && pam_acct_mgmt(handle, 0) == PamSuccess;
            GC.KeepAlive(conversation);   // delegat mora da živi dok PAM radi
            return ok;
        }
        finally
        {
            pam_end(handle, PamSuccess);
        }
    }
}
