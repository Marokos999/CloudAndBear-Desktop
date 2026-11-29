using System.Text;

/// <summary>
/// Lažni apt-get -s, apt-cache, dpkg-query i dpkg-deb: isti izvršni fajl (kad je zadata promenljiva CAB_APT_LOG, u koju
/// se dopisuju pozivi). Izlaz je skraćen pravi ispis Debiana 13.
/// </summary>
public static class AptStub
{
    public static bool IsStubCall(string[] args) =>
        Environment.GetEnvironmentVariable("CAB_APT_LOG") is not null && args.Length > 0
        && args[0] is "-s" or "search" or "show" or "-W" or "-L" or "-f";

    public static int Run(string[] args)
    {
        File.AppendAllText(Environment.GetEnvironmentVariable("CAB_APT_LOG")!, string.Join(" ", args) + "\n");

        var output = "";
        var error = "";
        switch (args)
        {
            case ["-s", "upgrade", ..]:
                output = """
                    Reading package lists...
                    The following NEW packages will be installed:
                      libnew1
                    Inst openssl [3.5.1-1] (3.5.4-1~deb13u1 Debian-Security:13/stable-security [amd64])
                    Inst cloudandbear-desktop [0.2.0+1] (0.2.0+2 . trixie [amd64])
                    Inst libnew1 (1.0-1 Debian:13.2/stable [amd64])
                    Conf openssl (3.5.4-1~deb13u1 Debian-Security:13/stable-security [amd64])
                    """;
                break;
            // instalacioni fajl: ime paketa je početak imena fajla
            case ["-f", var file]:
                var package = Path.GetFileName(file).Split('_')[0];
                if (package == "pokvaren") error = "dpkg-deb: error: 'x.deb' is not a Debian format archive\n";
                else if (package == "bezimena") output = "Version: 1.0\n";
                else
                    output = $"Package: {package}\nVersion: 1.90.2\nArchitecture: {(package == "arm" ? "arm64" : "amd64")}\n"
                             + "Maintainer: Microsoft <paketi@example.org>\nInstalled-Size: 380000\nDepends: libc6\n"
                             + "Description: Code editing. Redefined.\n Visual editor.\n .\n Second paragraph.\n";
                break;
            case ["-s", "install", var target] when target.EndsWith(".deb", StringComparison.Ordinal):
                var named = Path.GetFileName(target).Split('_')[0];
                if (named == "fali")
                {
                    output = "Reading package lists...\nThe following packages have unmet dependencies:\n fali : Depends: libgtk-4-1 (>= 4.18) but it is not installable\n";
                    error = "E: Unable to correct problems, you have held broken packages.\n";
                }
                else if (named == "rusi") output = "Inst rusi (1)\nRemv cloudandbear-desktop [0.2.0]\n";
                else output = $"Reading package lists...\nInst libnss3 (3.100 Debian [amd64])\nInst {named} (1.90.2 local-deb [amd64])\n";
                break;
            case ["-L", var listed]:
                output = $"/.\n/usr\n/usr/share/applications\n/usr/share/applications/{listed}.desktop\n/usr/share/applications/vendor/{listed}-url.desktop\n/usr/share/doc/{listed}/copyright\n";
                break;
            case ["-s", "install", "nema"]:
                error = "E: Unable to locate package nema\n";
                break;
            case ["-s", "install", var name]:
                output = $"Reading package lists...\nInst {name}-data (1 Debian [all])\nInst {name} (1 Debian [amd64])\nConf {name} (1 Debian [amd64])\n";
                break;
            case ["-s", "remove", var name]:
                output = $"Reading package lists...\nRemv {name} [1]\nRemv {name}-plugins [1]\n";
                break;
            case ["search", ..]:
                output = "libhtop-dev - headers\naha - ANSI color to HTML converter, used with htop\nhtop - interactive processes viewer\nhtop-doc - documentation\n";
                break;
            case ["show", "--no-all-versions", "htop"]:
                output = "Package: htop\nVersion: 3.4.1-5\nInstalled-Size: 434\nDepends: libc6\nSize: 152340\nDescription-en: interactive processes viewer\n Htop is an ncursed-based process viewer.\n .\n It can be scrolled.\nHomepage: https://htop.dev/\n";
                break;
            case ["show", ..]:
                error = "E: No packages found\n";
                break;
            case ["-W", "-f", _]:
                output = "installed\thtop\t3.4.1-5\nconfig-files\thtop-doc\t3.0\ninstalled\topenssl\t3.5.1-1\n";
                break;
            case ["-W", "-f", _, var name]:
                if (name == "htop") output = "installed\thtop\t3.4.1-5\n";
                else error = $"dpkg-query: no packages found matching {name}\n";
                break;
        }

        using var stdout = Console.OpenStandardOutput();
        stdout.Write(Encoding.UTF8.GetBytes(output.Replace("\r\n", "\n")));
        if (error.Length == 0) return 0;

        Console.Error.Write(error);
        return args[0] == "-W" ? 1 : 100;
    }
}
