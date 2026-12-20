using Avalonia.Threading;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.Services.Remote;

namespace CloudAndBear.Ui.ViewModels;

// Udaljeni desktop: naš VNC server radi dok je uključen u Podešavanjima i dok lozinka postoji. Podrazumevano sluša samo
// na ovom računaru (pristup kroz SSH tunel); na mreži tek kad se to izričito uključi.
public sealed partial class DesktopViewModel
{
    private VncServer? _remote;
    private string? _remoteProblem;
    private (bool On, bool Lan) _remoteApplied;

    /// <summary>Port servera (provere stavljaju 0 da sistem izabere slobodan).</summary>
    public int RemotePort { get; set; } = VncServer.DefaultPort;

    public VncServer? Remote => _remote;

    /// <summary>Neko je upravo povezan na udaljeni desktop (vidi se u traci i u Podešavanjima).</summary>
    public bool IsRemoteConnected => _remote?.ClientAddress is not null;

    public string RemoteClientText => _remote?.ClientAddress is { } address ? $"Udaljeni desktop: povezan je {address}" : "";

    /// <summary>Zašto server ne radi iako je uključen (zauzet port i slično); null kad radi ili nije uključen.</summary>
    public string? RemoteProblem => _remoteProblem;

    private void StartRemote()
    {
        Services.Settings.Changed += () => Dispatcher.UIThread.Post(() => ApplyRemote());
        ApplyRemote();
    }

    /// <summary>Usklađuje server sa podešavanjima (i sa lozinkom, koja se menja u Podešavanjima).</summary>
    public void ApplyRemote(bool restart = false)
    {
        var settings = Services.Settings.Current;
        var on = settings.RemoteDesktop && Services.RemotePassword.IsSet;
        if (!restart && _remote is not null == on && _remoteApplied == (on, settings.RemoteDesktopLan)) return;

        _remote?.Dispose();
        _remote = null;
        _remoteProblem = null;
        _remoteApplied = (on, settings.RemoteDesktopLan);
        if (on)
        {
            var server = new VncServer(GrabRemoteFrame, Services.RemoteInput, Services.RemotePassword.Get,
                text => Dispatcher.UIThread.Post(() => Notify(text)));
            server.Changed += () => Dispatcher.UIThread.Post(RaiseRemote);
            try
            {
                server.Start(settings.RemoteDesktopLan, RemotePort);
                _remote = server;
            }
            catch (System.Net.Sockets.SocketException e)
            {
                _remoteProblem = $"Udaljeni desktop nije pokrenut: {e.Message}";
                Notify(_remoteProblem);
            }
        }

        RaiseRemote();
    }

    /// <summary>Prekida vezu sa klijentom (server ostaje uključen; novi klijent opet mora da zna lozinku).</summary>
    public System.Windows.Input.ICommand DisconnectRemoteCommand => new RelayCommand(() => ApplyRemote(restart: true));

    private void RaiseRemote()
    {
        Raise(nameof(Remote));
        Raise(nameof(IsRemoteConnected));
        Raise(nameof(RemoteClientText));
        Raise(nameof(RemoteProblem));
    }

    // slika se uzima na UI niti (isti put kao snimak ekrana); zaključan ekran se šalje kakav jeste
    private Task<ScreenFrame?> GrabRemoteFrame() => Dispatcher.UIThread.InvokeAsync(() => GrabScreenFrame?.Invoke()).GetTask();
}

// Program koji se ugasio čim je pokrenut: korisnik dobija razlog i šta da uradi (najčešće fali paket za prikaz).
public sealed partial class DesktopViewModel
{
    public async Task ReportLaunchFailureAsync(ProgramFailure failure)
    {
        var installed = await Services.AppCatalog.InstalledAsync();
        Notify(ProgramLaunch.FailureText(failure, ProgramCompanions.Missing(installed).FirstOrDefault()?.Package));
    }
}
