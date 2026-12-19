using Avalonia;
using Avalonia.LinuxFramebuffer;
using Avalonia.LinuxFramebuffer.Output;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Device;

/// <summary>
/// Ekran računara: Avalonijin DRM izlaz u načinu rada koji je korisnik izabrao u Podešavanjima. Izlaz se ne može
/// preusmeriti dok radi, pa novi način počinje tek pri pokretanju desktopa. Bez izbora (ili kad se izabrani ne može
/// otvoriti) radi onaj koji preporučuje ekran, kao i pre.
/// </summary>
internal static class PanelOutput
{
    /// <param name="current">Ključ načina koji će raditi, ako je poznat.</param>
    /// <param name="connectorName">Priključak koji je izabran za ekran računara (kako ga piše jezgro), ako je nađen.</param>
    public static DrmOutput Create(DrmCard device, double scale, string? wantedKey, Action<string> log, out string? current, out string? connectorName)
    {
        var options = new DrmOutputOptions { Scaling = scale };
        current = null;
        connectorName = null;
        try
        {
            var resources = device.GetResources(false);
            var connector = resources.Connectors
                .Where(c => c.Connection == DrmModeConnection.DRM_MODE_CONNECTED && c.Modes.Count > 0)
                .OrderBy(c => c.ConnectorType is DrmConnectorType.eDP or DrmConnectorType.LVDS or DrmConnectorType.DSI ? 0 : 1)
                .FirstOrDefault();
            var modes = connector is null ? null : DisplayModes.ReadFrom(device.Fd, connector.Id);
            if (connector is not null) connectorName = Kms.ConnectorName(device.Fd, connector.Id);
            if (connector is not null && modes is { Count: > 0 })
            {
                var preferred = modes[DisplayModes.Choose(modes, null)];
                current = preferred.Key;
                var index = DisplayModes.Choose(modes, wantedKey);
                if (wantedKey is not null && modes[index].Key != preferred.Key)
                {
                    var wanted = modes[index];
                    if (DisplayModes.SameOrder(modes, connector.Modes.Select(m => m.Resolution).ToList()))
                    {
                        log($"Ekran {connector.Name}: {wanted.Title}.");
                        current = wanted.Key;
                        return new DrmOutput(device, resources, connector, connector.Modes[index], options);
                    }

                    // spiskovi se ne poklapaju: bira se bar rezolucija (osvežavanje bira Avalonia)
                    log($"Ekran {connector.Name}: osvežavanje se ne može izabrati, traži se samo {wanted.Width}x{wanted.Height}.");
                    options.VideoMode = new PixelSize(wanted.Width, wanted.Height);
                    current = null;
                }
            }
            else
            {
                log($"Ekran: načini rada se ne čitaju (priključak {connector?.Name ?? "nije nađen"}).");
            }
        }
        catch (Exception e)
        {
            log($"Ekran: izabrani način rada se ne može pripremiti ({e.Message}).");
        }

        return new DrmOutput(device, false, options);
    }
}
