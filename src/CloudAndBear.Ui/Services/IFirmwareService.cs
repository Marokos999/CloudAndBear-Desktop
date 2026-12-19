using System.Text.Json;

namespace CloudAndBear.Ui.Services;

/// <summary>Nadogradnje firmvera (fwupd): šta čeka i naredba koja ih instalira.</summary>
public interface IFirmwareService
{
    /// <summary>Uređaji za koje postoji noviji firmver; prazno i kad fwupd nije instaliran ili uređaji nisu podržani.</summary>
    Task<IReadOnlyList<PackageUpdate>> UpdatesAsync();

    /// <summary>Nadogradnja u prozoru terminala (fwupd tamo pita za potvrdu i lozinku).</summary>
    PackageCommand Upgrade();
}

/// <summary>Za pregled na PC-u i provere.</summary>
public sealed class FakeFirmwareService : IFirmwareService
{
    public List<PackageUpdate> Updates { get; } = [];

    public Task<IReadOnlyList<PackageUpdate>> UpdatesAsync() => Task.FromResult<IReadOnlyList<PackageUpdate>>(Updates.ToList());

    public PackageCommand Upgrade() => new("Programi: firmver", "fwupdmgr", ["update"]);
}

/// <summary><c>fwupdmgr get-updates --json</c> (čita poslednje preuzete podatke; kod 2 znači da nema nadogradnji).</summary>
public sealed class LinuxFirmwareService(string fwupdmgr = "fwupdmgr") : IFirmwareService
{
    public async Task<IReadOnlyList<PackageUpdate>> UpdatesAsync()
    {
        var result = await ProcessRunner.RunAsync(fwupdmgr, ["get-updates", "--json", "--no-unreported-check"], timeoutSeconds: 30);
        return result.Ok ? Parse(result.Output) : [];
    }

    /// <summary>Iz JSON-a: ime uređaja, verzija koja radi i najnovija ponuđena.</summary>
    public static IReadOnlyList<PackageUpdate> Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("Devices", out var devices) || devices.ValueKind != JsonValueKind.Array) return [];

            var updates = new List<PackageUpdate>();
            foreach (var device in devices.EnumerateArray())
            {
                if (!device.TryGetProperty("Releases", out var releases) || releases.ValueKind != JsonValueKind.Array || releases.GetArrayLength() == 0) continue;

                string Text(JsonElement element, string name) =>
                    element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

                var newest = Text(releases[0], "Version");
                if (newest.Length > 0) updates.Add(new PackageUpdate(Text(device, "Name") is { Length: > 0 } name ? name : "Uređaj", Text(device, "Version"), newest));
            }

            return updates;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public PackageCommand Upgrade() => new("Programi: firmver", fwupdmgr, ["update"]);
}
