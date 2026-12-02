using System.Runtime.InteropServices;
using Avalonia;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Načini rada ekrana iz DRM-a: čitanje spiska priključka, i izbor onog koji korisnik traži (<see cref="DisplayMode.Key"/>).
/// Izbor je običan kod bez ulaza i izlaza, pa se proverava testom.
/// </summary>
internal static class DisplayModes
{
    public static DisplayMode Of(Kms.Mode m)
    {
        // jezgro daje osvežavanje u hercima; ako ga nema, računa se iz takta
        var hz = m.Refresh > 0 ? (int)m.Refresh : m.HTotal * m.VTotal > 0 ? (int)Math.Round(m.Clock * 1000.0 / (m.HTotal * m.VTotal)) : 60;
        return new DisplayMode(m.Width, m.Height, hz, (m.Type & Kms.PreferredMode) != 0);
    }

    /// <summary>
    /// Mesto traženog načina u spisku: tačan, inače ista rezolucija sa najvećim osvežavanjem, inače preporučeni, inače prvi.
    /// Bez traženog (null) je preporučeni.
    /// </summary>
    public static int Choose(IReadOnlyList<DisplayMode> modes, string? wantedKey)
    {
        if (modes.Count == 0) return -1;

        if (DisplayMode.TryParse(wantedKey, out var wanted))
        {
            for (var i = 0; i < modes.Count; i++)
                if (modes[i].Width == wanted.Width && modes[i].Height == wanted.Height && modes[i].Hz == wanted.Hz) return i;

            var sameSize = Enumerable.Range(0, modes.Count)
                .Where(i => modes[i].Width == wanted.Width && modes[i].Height == wanted.Height)
                .OrderByDescending(i => modes[i].Hz)
                .ToList();
            if (sameSize.Count > 0) return sameSize[0];
        }

        for (var i = 0; i < modes.Count; i++)
            if (modes[i].Preferred) return i;

        return 0;
    }

    /// <summary>Isti spisak dva puta (naš i Avalonijin): redosled mora da se poklapa po rezoluciji.</summary>
    public static bool SameOrder(IReadOnlyList<DisplayMode> ours, IReadOnlyList<PixelSize> theirs) =>
        ours.Count == theirs.Count && ours.Select((m, i) => new PixelSize(m.Width, m.Height) == theirs[i]).All(same => same);

    /// <summary>Naziv priključka kao u sysfs-u, na primer <c>eDP-1</c> ili <c>HDMI-A-1</c>.</summary>
    public static string NameOf(Kms.Connector connector) =>
        $"{Marshal.PtrToStringUTF8(Kms.drmModeGetConnectorTypeName(connector.Type))}-{connector.TypeId}";

    /// <summary>Unutrašnji ekran laptopa (ne spoljni monitor).</summary>
    public static bool IsInternal(string connector) => connector.StartsWith("eDP", StringComparison.Ordinal)
        || connector.StartsWith("LVDS", StringComparison.Ordinal) || connector.StartsWith("DSI", StringComparison.Ordinal);

    /// <summary>Načini rada priključka sa kartice (u redosledu jezgra), ili null kad priključak ne postoji ili se ne čita.</summary>
    public static List<DisplayMode>? Read(string device, string connectorName)
    {
        int card;
        try
        {
            card = Kms.open(device, Kms.ReadWrite | Kms.CloseOnExec);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;   // nije Linux
        }

        if (card < 0) return null;

        try
        {
            return ReadFrom(card, connectorName);
        }
        finally
        {
            Kms.close(card);
        }
    }

    /// <summary>Isto, sa već otvorene kartice (ne zatvara se), po nazivu priključka.</summary>
    public static List<DisplayMode>? ReadFrom(int card, string connectorName) => ReadFrom(card, (_, name) => name == connectorName);

    /// <summary>Isto, po broju priključka u jezgru (Avalonijin naziv, na primer HDMI_A-1, nije isti kao naziv iz jezgra).</summary>
    public static List<DisplayMode>? ReadFrom(int card, uint connectorId) => ReadFrom(card, (id, _) => id == connectorId);

    private static List<DisplayMode>? ReadFrom(int card, Func<uint, string, bool> wanted)
    {
        try
        {
            var resourcesPointer = Kms.drmModeGetResources(card);
            if (resourcesPointer == IntPtr.Zero) return null;

            try
            {
                var resources = Marshal.PtrToStructure<Kms.Resources>(resourcesPointer);
                for (var i = 0; i < resources.CountConnectors; i++)
                {
                    var id = (uint)Marshal.ReadInt32(resources.Connectors, i * 4);
                    var pointer = Kms.drmModeGetConnector(card, id);
                    if (pointer == IntPtr.Zero) continue;

                    try
                    {
                        var connector = Marshal.PtrToStructure<Kms.Connector>(pointer);
                        if (!wanted(id, NameOf(connector)) || connector.Connection != Kms.Connected) continue;

                        var step = Marshal.SizeOf<Kms.Mode>();
                        return Enumerable.Range(0, connector.CountModes)
                            .Select(m => Of(Marshal.PtrToStructure<Kms.Mode>(connector.Modes + m * step)))
                            .ToList();
                    }
                    finally
                    {
                        Kms.drmModeFreeConnector(pointer);
                    }
                }

                return null;
            }
            finally
            {
                Kms.drmModeFreeResources(resourcesPointer);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            return null;
        }
    }
}
