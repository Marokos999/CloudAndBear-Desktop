using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red na strani Telefon.</summary>
public sealed class PhoneRow(PhoneDevice device, Func<PhoneRow, string, Task> act)
{
    public PhoneDevice Device { get; } = device;

    public string Name => Device.Name;

    public string StateText => (Device.Paired, Device.Reachable) switch
    {
        (true, true) => "uparen, na mreži",
        (true, false) => "uparen, nije na mreži",
        (false, true) => "nije uparen",
        _ => "nije na mreži",
    };

    public bool CanPair => !Device.Paired && Device.Reachable;

    public bool CanUse => Device.Paired && Device.Reachable;

    public bool IsPaired => Device.Paired;

    public AsyncRelayCommand Pair => new(() => act(this, "pair"));

    public AsyncRelayCommand Unpair => new(() => act(this, "unpair"));

    public AsyncRelayCommand Ping => new(() => act(this, "ping"));

    public AsyncRelayCommand Ring => new(() => act(this, "ring"));

    public AsyncRelayCommand Send => new(() => act(this, "send"));
}

// Telefon (KDE Connect): uređaji na mreži, uparivanje, ping, zvono i slanje fajla.
public sealed partial class SettingsViewModel
{
    private IReadOnlyList<PhoneRow> _phones = [];
    private string _phoneMessage = "", _phoneFile = "";
    private AsyncRelayCommand? _refreshPhones;

    public IPhoneService Phone { get; init; } = new FakePhoneService();

    public bool HasPhoneService => Phone.IsAvailable;

    public IReadOnlyList<PhoneRow> Phones
    {
        get => _phones;
        private set
        {
            if (!Set(ref _phones, value)) return;

            Raise(nameof(HasPhones));
            Raise(nameof(NoPhones));
        }
    }

    public bool HasPhones => _phones.Count > 0;

    public bool NoPhones => _phones.Count == 0;

    public string PhoneStatus => !Phone.IsAvailable
        ? "Za vezu sa telefonom treba paket kdeconnect (instalira se iz programa Softver) i aplikacija KDE Connect na telefonu."
        : "Telefon i računar moraju biti na istoj mreži, sa aplikacijom KDE Connect otvorenom na telefonu. Zaštitni zid mora da pusti portove 1714–1764.";

    public string PhoneMessage
    {
        get => _phoneMessage;
        private set => Set(ref _phoneMessage, value);
    }

    /// <summary>Putanja fajla koji se šalje dugmetom "Pošalji fajl".</summary>
    public string PhoneFile
    {
        get => _phoneFile;
        set => Set(ref _phoneFile, value);
    }

    public AsyncRelayCommand RefreshPhones => _refreshPhones ??= new AsyncRelayCommand(RefreshPhonesAsync);

    public async Task RefreshPhonesAsync()
    {
        if (!Phone.IsAvailable)
        {
            Phones = [];
            return;
        }

        PhoneMessage = "Tražim uređaje…";
        var devices = await Phone.ListAsync();
        Phones = [.. devices.OrderByDescending(d => d.Paired).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).Select(d => new PhoneRow(d, PhoneActAsync))];
        PhoneMessage = devices.Count == 0 ? "" : $"Nađeno uređaja: {devices.Count}.";
    }

    private async Task PhoneActAsync(PhoneRow row, string action)
    {
        var id = row.Device.Id;
        var file = PhoneFile.Trim();
        if (action == "send" && file.Length == 0)
        {
            PhoneMessage = "Upiši putanju fajla koji se šalje.";
            return;
        }

        var problem = action switch
        {
            "pair" => await Phone.PairAsync(id),
            "unpair" => await Phone.UnpairAsync(id),
            "ping" => await Phone.PingAsync(id),
            "ring" => await Phone.RingAsync(id),
            _ => await Phone.SendFileAsync(id, file),
        };
        await RefreshPhonesAsync();
        PhoneMessage = problem is not null ? $"{row.Name}: {problem}."
            : action switch
            {
                "pair" => $"Zahtev za uparivanje je poslat na {row.Name}; potvrdi ga na telefonu, pa pritisni Osveži.",
                "unpair" => $"{row.Name} više nije uparen.",
                "ping" => $"Ping je poslat na {row.Name}.",
                "ring" => $"{row.Name} zvoni.",
                _ => $"Fajl je poslat na {row.Name}.",
            };
    }
}
