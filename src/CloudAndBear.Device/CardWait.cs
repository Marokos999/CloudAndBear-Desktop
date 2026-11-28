using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace CloudAndBear.Device;

/// <summary>
/// Ekranom upravlja samo program koji je "master" grafičke kartice. Dok je to neko drugi, postavljanje slike ne uspeva
/// ("drmModeSetCrtc failed", errno 13; pri pokretanju laptopa to je trajalo kratko), pa se kartica sačeka nekoliko
/// sekundi. Čeka se pre pravljenja ekrana: Avalonijin DrmOutput posle neuspeha ostavlja resurse koji kasnije obore
/// program, pa se pravi samo jednom. Rok mora ostati dovoljno kratak da ograničenje ponovnih pokretanja u servisu i
/// kod trajne greške vrati konzolu.
/// </summary>
public static class CardWait
{
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    [DllImport("libdrm.so.2")] private static extern int drmIsMaster(int fd);

    /// <summary>Da li otvorena kartica sme da postavlja sliku. Prvi koji je otvori, dok je niko ne drži, postaje master.</summary>
    public static bool IsMaster(int fd) => drmIsMaster(fd) != 0;

    /// <summary>
    /// Otvara karticu iznova dok ne bude naša ili dok ne istekne <see cref="Budget"/>. Posle roka vraća i zauzetu
    /// karticu (tačnu grešku tada javlja pravljenje ekrana), a grešku otvaranja (<see cref="Win32Exception"/>)
    /// prosleđuje dalje.
    /// </summary>
    public static T Open<T>(Func<T> open, Func<T, bool> ready, Action<string> log, Func<TimeSpan>? elapsed = null, Action<TimeSpan>? wait = null)
        where T : IDisposable
    {
        var clock = Stopwatch.StartNew();
        elapsed ??= () => clock.Elapsed;
        wait ??= Thread.Sleep;

        var last = "";
        while (true)
        {
            string reason;
            try
            {
                var card = open();
                if (ready(card))
                {
                    if (last.Length > 0) log($"Ekran je slobodan posle {elapsed().TotalMilliseconds:0} ms.");
                    return card;
                }

                if (elapsed() >= Budget) return card;

                card.Dispose();   // ponovo se otvara: već otvorena ne postaje master kad je drugi pusti
                reason = "drži ga drugi program";
            }
            catch (Win32Exception e) when (elapsed() < Budget)
            {
                reason = DisplayError.Reason(e);
            }

            if (reason != last) log($"Ekran još nije slobodan ({reason}), čekam.");
            last = reason;
            wait(Pause);
        }
    }
}
