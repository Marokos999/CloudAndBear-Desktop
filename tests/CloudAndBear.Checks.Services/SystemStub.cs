using System.Text;

/// <summary>
/// Lažni systemctl, journalctl i timedatectl: isti izvršni fajl (kad je zadata promenljiva CAB_SYS_LOG, u koju se
/// dopisuju pozivi). Izlaz je skraćen pravi ispis Debiana 13.
/// </summary>
public static class SystemStub
{
    public static bool IsStubCall(string[] args) =>
        Environment.GetEnvironmentVariable("CAB_SYS_LOG") is not null && args.Length > 0
        && args[0] is "list-units" or "list-unit-files" or "-u" or "show" or "list-timezones" or "set-timezone" or "set-ntp";

    public static int Run(string[] args)
    {
        var log = Environment.GetEnvironmentVariable("CAB_SYS_LOG")!;
        File.AppendAllText(log, string.Join(" ", args) + "\n");

        var output = "";
        var error = "";
        var code = 0;
        switch (args)
        {
            case ["list-units", ..]:
                output = """
                    [{"unit":"ssh.service","load":"loaded","active":"active","sub":"running","description":"OpenBSD Secure Shell server"},
                     {"unit":"nginx.service","load":"loaded","active":"failed","sub":"failed","description":"web server"},
                     {"unit":"getty@tty1.service","load":"loaded","active":"inactive","sub":"dead","description":"Getty on tty1"},
                     {"unit":"nestali.service","load":"not-found","active":"inactive","sub":"dead","description":"nestali.service"}]
                    """;
                break;
            case ["list-unit-files", ..]:
                output = """
                    [{"unit_file":"ssh.service","state":"enabled","preset":"enabled"},
                     {"unit_file":"getty@.service","state":"enabled","preset":"enabled"},
                     {"unit_file":"Apache2.service","state":"disabled","preset":"enabled"},
                     {"unit_file":"syslog.service","state":"alias","preset":null}]
                    """;
                break;
            case ["-u", "ssh.service", ..]:
                output = "Nov 28 10:00:01 systemd[1]: Started ssh.service.\n";
                break;
            case ["-u", "prazan.service", ..]:
                output = "-- No entries --\n";
                break;
            case ["-u", "tajni.service", ..]:
                error = "Hint: You are currently not seeing messages from other users and the system.\nNo journal files were opened due to insufficient permissions.\n";
                code = 1;
                break;
            case ["-u", ..]:
                error = "Failed to add filter\n";
                code = 1;
                break;
            case ["show"]:
                output = $"Timezone={(File.Exists(log + ".zone") ? File.ReadAllText(log + ".zone") : "Europe/Belgrade")}\nLocalRTC=no\nCanNTP=yes\nNTP=yes\nNTPSynchronized=no\nTimeUSec=Sat 2026-11-28 12:00:00 CET\n";
                break;
            case ["list-timezones"]:
                output = "Europe/Belgrade\nEurope/Berlin\nUTC\n";
                break;
            case ["set-timezone", var zone, ..]:
                File.WriteAllText(log + ".zone", zone);
                break;
            case ["set-ntp", ..]:
                error = "Failed to set ntp: Interactive authentication required.\n";
                code = 1;
                break;
        }

        using var stdout = Console.OpenStandardOutput();
        stdout.Write(Encoding.UTF8.GetBytes(output.Replace("\r\n", "\n")));
        Console.Error.Write(error);
        return code;
    }
}
