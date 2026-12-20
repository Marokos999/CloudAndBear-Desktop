namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Dnevna provera nadogradnji (uzor: GNOME Software i Discover): spisak paketa se osvežava bez terminala i bez lozinke
/// (polkit pravilo to dozvoljava), a kad nešto čeka, stiže obaveštenje. Ništa se ne instalira samo: nadogradnju pokreće
/// korisnik u aplikaciji Programi, kartica Ažuriranja.
/// </summary>
public sealed partial class DesktopViewModel
{
    private DateTime _nextUpdateCheck = DateTime.UtcNow + TimeSpan.FromMinutes(2);   // ne odmah po pokretanju: mreža se tek diže
    private int _notifiedUpdates;
    private bool _checkingUpdates;
    private int _pendingUpdates;

    /// <summary>Koliko često se proverava, i koliko star spisak se još ne preuzima ponovo.</summary>
    public TimeSpan UpdateCheckInterval { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Broj nadogradnji koje čekaju, prema poslednjoj proveri.</summary>
    public int PendingUpdates
    {
        get => _pendingUpdates;
        private set => Set(ref _pendingUpdates, value);
    }

    /// <summary>Dodatak pitanju pri gašenju kad će se prvo instalirati nadogradnje.</summary>
    private string UpdateNote =>
        PowerPending is "restart" or "shutdown" && Services.Settings.Current.UpdateOnShutdown && PendingUpdates > 0
            ? $" Prvo se instaliraju nadogradnje ({PendingUpdates})."
            : "";

    /// <summary>Računar instalira nadogradnje pa se gasi: preko svega stoji poruka da se ne isključuje iz struje.</summary>
    public bool IsUpdatingBeforePower
    {
        get => _updatingBeforePower;
        private set => Set(ref _updatingBeforePower, value);
    }

    private bool _updatingBeforePower;

    /// <summary>
    /// Kad je u Podešavanjima uključeno i nešto čeka: nadogradnja pa gašenje. False kad se gasi odmah (isključeno, ništa ne
    /// čeka, ili nadogradnja nije mogla da krene; tada se računar gasi kao i inače).
    /// </summary>
    private async Task<bool> UpdateThenPowerAsync(bool restart)
    {
        if (!Services.Settings.Current.UpdateOnShutdown) return false;

        var (updates, _) = await Services.Software.UpdatesAsync();
        PendingUpdates = updates.Count;
        if (updates.Count == 0) return false;

        if (await Services.OfflineUpdate.StartAsync(restart) is { } problem)
        {
            Notify(problem);
            return false;
        }

        IsUpdatingBeforePower = true;
        return true;
    }

    /// <summary>Zove se jednom u sekundi; proveru pokreće kad joj dođe vreme.</summary>
    public void CheckSoftware(DateTime nowUtc)
    {
        if (_checkingUpdates || nowUtc < _nextUpdateCheck) return;

        _nextUpdateCheck = nowUtc + UpdateCheckInterval;
        _ = CheckUpdatesAsync();
    }

    /// <summary>
    /// Osvežava spisak ako je stariji od <see cref="UpdateCheckInterval"/> (bez mreže to ne uspe, pa važi stari) i javlja
    /// koliko nadogradnji čeka. Isti broj se ne javlja dvaput.
    /// </summary>
    public async Task CheckUpdatesAsync()
    {
        if (_checkingUpdates) return;

        _checkingUpdates = true;
        try
        {
            var last = await Services.Software.LastRefreshAsync();
            if (last is null || DateTime.UtcNow - last.Value > UpdateCheckInterval) await Services.Software.RefreshQuietAsync();

            var (updates, _) = await Services.Software.UpdatesAsync();
            PendingUpdates = updates.Count;
            if (updates.Count > 0 && updates.Count != _notifiedUpdates)
                Notify($"Nadogradnji koje čekaju: {updates.Count}. Otvori Programi, kartica Ažuriranja.");
            _notifiedUpdates = updates.Count;
        }
        finally
        {
            _checkingUpdates = false;
        }
    }
}
