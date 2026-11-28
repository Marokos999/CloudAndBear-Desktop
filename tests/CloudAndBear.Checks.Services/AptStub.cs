using System.Text;

/// <summary>
/// Lažni apt-get -s, apt-cache i dpkg-query: isti izvršni fajl (kad je zadata promenljiva CAB_APT_LOG, u koju se
/// dopisuju pozivi). Izlaz je skraćen pravi ispis Debiana 13.
/// </summary>
public static class AptStub
{
    public static bool IsStubCall(string[] args) =>
        Environment.GetEnvironmentVariable("CAB_APT_LOG") is not null && args.Length > 0 && args[0] is "-s" or "search" or "show" or "-W";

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
