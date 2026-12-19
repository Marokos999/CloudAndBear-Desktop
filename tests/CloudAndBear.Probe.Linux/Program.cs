using CloudAndBear.Ui.Services;

if (args.Length > 0 && args[0] == "--account")
{
    var acct = new LinuxAccountService("/tmp/fakepkexec", "/tmp/set-password", "/tmp/passwd-cab");
    Console.WriteLine($"ima lozinku (pre): {await acct.HasPasswordAsync()}");
    Console.WriteLine($"prekratka: {await acct.SetPasswordAsync("abc") ?? "null"}");
    Console.WriteLine($"postavljena: {await acct.SetPasswordAsync("Nova-Lozinka1") ?? "null"}");
    Console.WriteLine($"ima lozinku (posle): {await acct.HasPasswordAsync()}");
    Console.WriteLine($"ponovo: {await acct.SetPasswordAsync("Druga-Lozinka2") ?? "null"}");
    var missing = new LinuxAccountService("/tmp/nema-pkexec", "/tmp/set-password", "/tmp/passwd-cab");
    Console.WriteLine($"bez pkexec: {await missing.SetPasswordAsync("Nova-Lozinka1") ?? "null"}");
    return;
}

// obaveštenja programa: drži org.freedesktop.Notifications zadati broj sekundi i ispisuje šta stigne
if (args.Length > 0 && args[0] == "--notifications")
{
    var server = new DBusNotificationServer();
    server.Received += n => Console.WriteLine($"primljeno: [{n.App}] [{n.Summary}] [{n.Body}] -> {n.ToText()}");
    await server.StartAsync();
    Console.WriteLine($"vlasnik imena: {server.IsOwner}");
    await Task.Delay(TimeSpan.FromSeconds(args.Length > 1 ? int.Parse(args[1]) : 20));
    server.Dispose();
    return;
}

// tasteri za muziku: šalje radnju (PlayPause, Next, Previous, Stop) plejeru na sesijskoj magistrali
if (args.Length > 1 && args[0] == "--media")
{
    Console.WriteLine($"primio plejer: {await new MprisMediaPlayers().SendAsync(Enum.Parse<MediaAction>(args[1]))}");
    return;
}

var auth = new PamAuthService();
Console.WriteLine($"user={auth.UserName}");
var c = await auth.CheckAsync();
Console.WriteLine($"check allowed={c.Allowed} msg={c.Message}");
foreach (var pw in args)
    Console.WriteLine($"verify '{pw}' = {await auth.VerifyAsync(pw)}");
