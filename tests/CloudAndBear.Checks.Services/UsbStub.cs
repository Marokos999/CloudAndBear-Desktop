/// <summary>
/// Lažni lsblk i udisksctl: isti izvršni fajl. Izlaz lsblk-a je fajl iz promenljive CAB_USB_STATE, a pozivi se
/// dopisuju u isti fajl + ".log". udisksctl odgovara kao pravi; fajl + ".fail" daje poruku greške koju treba vratiti.
/// </summary>
public static class UsbStub
{
    public static bool IsStubCall(string[] args) =>
        args.Length > 0 && (args[0] == "-J" || args is ["mount" or "unmount" or "power-off", "-b", ..]);

    public static int Run(string[] args)
    {
        var state = Environment.GetEnvironmentVariable("CAB_USB_STATE")!;
        File.AppendAllText(state + ".log", string.Join(" ", args) + "\n");

        if (args[0] == "-J")
        {
            if (!File.Exists(state))
            {
                Console.Error.Write("lsblk: failed to access sysfs\n");
                return 1;
            }

            Console.Out.Write(File.ReadAllText(state));
            return 0;
        }

        var device = args[2];
        if (File.Exists(state + ".fail"))
        {
            Console.Error.Write($"Error {args[0]}ing {device}: GDBus.Error:org.freedesktop.UDisks2.Error.{File.ReadAllText(state + ".fail")}\n");
            return 1;
        }

        var answer = args[0] switch
        {
            "mount" => $"Mounted {device} at /media/cloudandbear/PODACI NAŠI.\n",
            "unmount" => $"Unmounted {device}.\n",
            _ => "",
        };
        using var stdout = Console.OpenStandardOutput();
        stdout.Write(System.Text.Encoding.UTF8.GetBytes(answer));   // kao pravi program: UTF-8, ne kodna strana Windows konzole
        return 0;
    }
}
