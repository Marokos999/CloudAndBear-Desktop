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

var auth = new PamAuthService();
Console.WriteLine($"user={auth.UserName}");
var c = await auth.CheckAsync();
Console.WriteLine($"check allowed={c.Allowed} msg={c.Message}");
foreach (var pw in args)
    Console.WriteLine($"verify '{pw}' = {await auth.VerifyAsync(pw)}");
