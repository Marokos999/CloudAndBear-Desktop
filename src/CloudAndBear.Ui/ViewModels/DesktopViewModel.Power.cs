using System.Globalization;
using System.Windows.Input;
using Avalonia.Threading;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Napajanje: crn ekran i mirovanje posle određenog vremena bez unosa, zatvaranje poklopca laptopa, taster za
/// napajanje (vidi <see cref="PowerSettings"/>). Program koji traži da ekran ostane upaljen (video) ili je preko celog
/// ekrana zaustavlja i crn ekran i mirovanje i automatsko zaključavanje.
/// </summary>
public sealed partial class DesktopViewModel
{
    /// <summary>Koliko ranije od suspenda se zaključa ekran, da se zaključan ekran nacrta pre nego što sistem stane.</summary>
    public TimeSpan SuspendLockDelay { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary>Koliko sekundi mirovanja između dva očitavanja znači da se računar probudio iz mirovanja.</summary>
    private const double ResumeGapSeconds = 10;

    /// <summary>Posle koliko minuta bez unosa se gasi zaključan ekran (kad je gašenje ekrana uključeno).</summary>
    public const int LockedScreenOffMinutes = 1;

    /// <summary>Koliko sekundi pre gašenja ekran potamni, kao najava da će se ugasiti.</summary>
    public const int DimLeadSeconds = 10;

    private ScreenBlanker _blanker = null!;
    private bool _screenOff;
    private bool _screenDimmed;
    private bool _suspending;
    private DateTime _lastLockTry;
    private (double Boot, long Monotonic)? _lastClocks;

    public ICommand SuspendCommand { get; private set; } = null!;

    /// <summary>Ekran je crn zbog mirovanja; prvi unos ga vraća, a ne stiže do programa.</summary>
    public bool IsScreenOff
    {
        get => _screenOff;
        private set => Set(ref _screenOff, value);
    }

    /// <summary>Ekran je potamneo jer će se uskoro ugasiti; svaki unos ga vraća i stiže do programa.</summary>
    public bool IsScreenDimmed
    {
        get => _screenDimmed;
        private set => Set(ref _screenDimmed, value);
    }

    private void InitPower()
    {
        var folder = OperatingSystem.IsLinux() ? UserState.Folder() : null;
        _blanker = new ScreenBlanker(Services.Brightness, folder is null ? null : Path.Combine(folder, "screen-off-brightness"));
        _blanker.Restore();   // desktop je pao dok je ekran bio crn: svetlina je ostala spuštena
        SuspendCommand = new AsyncRelayCommand(async () =>
        {
            CloseLauncher(restoreFocus: false);
            await SuspendAsync();
        });
        Services.Power.LidChanged += closed => Dispatcher.UIThread.Post(() => OnLid(closed));
        Services.Power.KeyPressed += key => Dispatcher.UIThread.Post(() => OnPowerKey(key));
    }

    /// <summary>Svaki unos (miš, tastatura) odlaže gašenje, mirovanje i automatsko zaključavanje, i budi crn ekran.</summary>
    public void NotifyActivity()
    {
        _lastActivity = DateTime.UtcNow;
        IsScreenDimmed = false;
        if (_screenOff) SetScreenOff(false);
    }

    /// <summary>
    /// Mirovanje (suspend) računara: prvo se zaključa ekran, ako nalog ima lozinku, i sačeka da se zaključan ekran
    /// nacrta. Kad se računar probudi, odbrojavanje mirovanja kreće ispočetka.
    /// </summary>
    public async Task SuspendAsync()
    {
        if (_suspending) return;

        _suspending = true;
        try
        {
            if (!IsCovered)
            {
                await LockCoreAsync(quiet: true);
                if (IsCovered) await Task.Delay(SuspendLockDelay);
            }

            var error = await Services.System.SuspendAsync();
            if (!string.IsNullOrEmpty(error)) Notify($"Mirovanje nije uspelo: {error}");
        }
        finally
        {
            _suspending = false;
            _lastActivity = DateTime.UtcNow;
            SetScreenOff(false);
        }
    }

    // program drži ekran upaljen (idle-inhibit), ili je preko celog ekrana (video bez zahteva)
    private bool IsIdleInhibited =>
        Services.External.InhibitsIdle || Windows.Any(w => w is { IsFullscreen: true, IsOnDesktop: true, Content: ClientWindowViewModel });

    /// <summary>
    /// Proverava mirovanje (jednom u sekundi): zaključava, pravi crn ekran i prelazi u mirovanje kad je prošlo podešeno
    /// vreme od poslednjeg unosa. Posle pokušaja zaključavanja (čak i neuspelog, na primer kad nalog nema lozinku)
    /// odbrojavanje kreće ispočetka, da se poruka ne ponavlja svake sekunde.
    /// </summary>
    public void CheckIdle(DateTime nowUtc)
    {
        if (IsIdleInhibited) _lastActivity = nowUtc;

        var settings = Services.Settings.Current;
        var power = settings.PowerOrDefault();
        var idle = nowUtc - _lastActivity;

        var lockAfter = TimeSpan.FromMinutes(settings.AutoLockMinutes);
        if (lockAfter > TimeSpan.Zero && !IsCovered && nowUtc - (_lastActivity > _lastLockTry ? _lastActivity : _lastLockTry) >= lockAfter)
        {
            _lastLockTry = nowUtc;
            _ = LockAsync();
        }

        // zaključan ekran nema šta da pokazuje: gasi se već posle minuta (kao u Plasmi), osim ako je gašenje isključeno
        var screenOffAfter = Lock.IsLocked ? Math.Min(power.ScreenOffMinutes, LockedScreenOffMinutes) : power.ScreenOffMinutes;
        if (!_screenOff && screenOffAfter > 0 && idle >= TimeSpan.FromMinutes(screenOffAfter)) SetScreenOff(true);
        IsScreenDimmed = !_screenOff && screenOffAfter > 0 && idle >= TimeSpan.FromMinutes(screenOffAfter) - TimeSpan.FromSeconds(DimLeadSeconds);

        var suspendMinutes = _onBattery ? power.SuspendOnBatteryMinutes : power.SuspendOnPowerMinutes;
        if (suspendMinutes > 0 && !_suspending && idle >= TimeSpan.FromMinutes(suspendMinutes)) _ = SuspendAsync();
    }

    private void SetScreenOff(bool off)
    {
        if (_screenOff == off) return;

        IsScreenOff = off;
        IsScreenDimmed = false;
        if (off) _blanker.Blank();
        else _blanker.Restore();
    }

    /// <summary>
    /// Računar se probudio iz mirovanja (i kad ga je uspavalo nešto drugo): ekran se zaključava, a odbrojavanje kreće
    /// ispočetka. Sat računara se ne gleda (mreža ga može pomeriti), nego razlika između vremena od pokretanja, koje
    /// obuhvata mirovanje, i monotonog, koje ga ne obuhvata.
    /// </summary>
    /// <param name="bootSeconds">Sekunde od pokretanja računara, računajući mirovanje (<c>/proc/uptime</c>).</param>
    /// <param name="monotonicMs">Milisekunde bez mirovanja (<see cref="Environment.TickCount64"/>).</param>
    public bool DetectResume(double bootSeconds, long monotonicMs)
    {
        var before = _lastClocks;
        _lastClocks = (bootSeconds, monotonicMs);
        if (before is not { } last) return false;

        var slept = (bootSeconds - last.Boot) - (monotonicMs - last.Monotonic) / 1000.0;
        if (slept < ResumeGapSeconds) return false;

        _lastActivity = DateTime.UtcNow;
        SetScreenOff(false);
        if (!IsCovered && !_suspending) _ = LockCoreAsync(quiet: true);
        return true;
    }

    private void CheckResume()
    {
        try
        {
            if (OperatingSystem.IsLinux() && double.TryParse(File.ReadAllText("/proc/uptime").Split(' ')[0], CultureInfo.InvariantCulture, out var boot))
                DetectResume(boot, Environment.TickCount64);
        }
        catch (IOException)
        {
        }
    }

    private void OnLid(bool closed)
    {
        if (!closed)
        {
            NotifyActivity();
            return;
        }

        var lid = Services.Settings.Current.PowerOrDefault().Lid;
        // uz spoljni monitor (proširen desktop) laptop je u dok stanici: zatvoren poklopac ga ne uspavljuje
        if (lid == LidAction.Suspend && Services.Screens.Layout is null) _ = SuspendAsync();
        else if (lid != LidAction.Nothing) _ = LockCoreAsync(quiet: true);
    }

    private void OnPowerKey(PowerKey key)
    {
        var wasOff = _screenOff;
        NotifyActivity();   // taster budi i crn ekran
        if (key == PowerKey.Sleep)
        {
            _ = SuspendAsync();
            return;
        }

        switch (Services.Settings.Current.PowerOrDefault().Button)
        {
            case PowerButtonAction.Suspend:
                _ = SuspendAsync();
                break;
            case PowerButtonAction.Ask when !IsCovered && !wasOff:
                IsLauncherOpen = true;   // otvaranje briše pitanje, pa se ono postavlja posle
                PowerPending = "shutdown";
                break;
        }
    }
}
