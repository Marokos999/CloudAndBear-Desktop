using CloudAndBear.Ui.Services.Remote;

namespace CloudAndBear.Ui.ViewModels;

// Udaljeni desktop (VNC): uključivanje, lozinka i izbor da li sme sa mreže ili samo kroz SSH tunel.
public sealed partial class SettingsViewModel
{
    private string _remotePassword = "", _remoteMessage = "";
    private RelayCommand? _saveRemotePassword;

    public RemotePassword RemoteSecret { get; init; } = new(null);

    /// <summary>Posle promene lozinke server se pokreće iznova (zadaje desktop).</summary>
    public Action? RemoteChanged { get; init; }

    public bool HasRemotePassword => RemoteSecret.IsSet;

    /// <summary>Uključeno; bez lozinke ne može da se uključi.</summary>
    public bool RemoteDesktop
    {
        get => _settings.Current.RemoteDesktop && RemoteSecret.IsSet;
        set
        {
            if (value == RemoteDesktop) return;

            if (value && !RemoteSecret.IsSet)
            {
                RemoteMessage = "Prvo postavi lozinku.";
                Raise(nameof(RemoteDesktop));
                return;
            }

            _settings.Update(s => s with { RemoteDesktop = value });
            RaiseRemoteSettings();
        }
    }

    /// <summary>Dostupno sa cele mreže; isključeno znači samo sa ovog računara (SSH tunel).</summary>
    public bool RemoteDesktopLan
    {
        get => _settings.Current.RemoteDesktopLan;
        set
        {
            if (value == RemoteDesktopLan) return;

            _settings.Update(s => s with { RemoteDesktopLan = value });
            RaiseRemoteSettings();
        }
    }

    public string RemotePasswordText
    {
        get => _remotePassword;
        set => Set(ref _remotePassword, value);
    }

    public string RemoteMessage
    {
        get => _remoteMessage;
        private set => Set(ref _remoteMessage, value);
    }

    public string RemoteStatus => !RemoteDesktop ? "Isključeno. Niko ne može da se poveže."
        : RemoteDesktopLan
            ? "Uključeno za celu mrežu, port 5900. VNC saobraćaj nije šifrovan: koristi samo na mreži kojoj veruješ. Zaštitni zid mora da pusti port 5900."
            : "Uključeno samo kroz SSH tunel. Na drugom računaru: ssh -L 5900:localhost:5900 korisnik@ovaj-računar, pa VNC klijent na localhost:5900.";

    public RelayCommand SaveRemotePassword => _saveRemotePassword ??= new RelayCommand(() =>
    {
        if (RemoteSecret.Set(RemotePasswordText) is { } problem)
        {
            RemoteMessage = problem;
            return;
        }

        RemotePasswordText = "";
        RemoteMessage = "Lozinka je sačuvana.";
        RemoteChanged?.Invoke();   // povezani klijent se prekida; novi mora da zna novu lozinku
        RaiseRemoteSettings();
    });

    private void RaiseRemoteSettings()
    {
        Raise(nameof(RemoteDesktop));
        Raise(nameof(RemoteDesktopLan));
        Raise(nameof(RemoteStatus));
        Raise(nameof(HasRemotePassword));
    }
}
