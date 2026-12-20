using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Sef u Podešavanjima: pravljenje sa lozinkom, otključavanje i zaključavanje šifrovane fascikle.</summary>
public sealed partial class SettingsViewModel
{
    private string _vaultPassword = "";
    private string _vaultRepeat = "";
    private string _vaultMessage = "";
    private bool _vaultBusy;
    private AsyncRelayCommand? _vaultAction, _vaultLock;
    private RelayCommand? _vaultShow;

    public IVaultService Vault { get; init; } = new FakeVaultService();

    /// <summary>Otvara fasciklu u Fajlovima (zadaje desktop).</summary>
    public Action<string>? OpenFolder { get; init; }

    public const int VaultMinPassword = 8;

    public string VaultPassword
    {
        get => _vaultPassword;
        set => Set(ref _vaultPassword, value);
    }

    public string VaultRepeat
    {
        get => _vaultRepeat;
        set => Set(ref _vaultRepeat, value);
    }

    public string VaultMessage
    {
        get => _vaultMessage;
        private set => Set(ref _vaultMessage, value);
    }

    public bool VaultExists => Vault.Exists;

    public bool IsVaultOpen => Vault.IsOpen;

    public bool IsVaultLocked => !Vault.IsOpen;

    /// <summary>Ponavljanje lozinke se traži samo pri pravljenju.</summary>
    public bool IsVaultNew => Vault.IsAvailable && !Vault.Exists;

    public string VaultStatus => !Vault.IsAvailable ? "Za sef treba paket gocryptfs (instalira se iz programa Softver)."
        : !Vault.Exists ? "Sef još nije napravljen. Fajlovi u njemu su šifrovani lozinkom koju znaš samo ti; ako je zaboraviš, ne mogu se vratiti."
        : Vault.IsOpen ? $"Sef je otključan: fajlovi su u fascikli {Path.GetFileName(Vault.Folder)}."
        : "Sef je zaključan.";

    public string VaultActionText => Vault.Exists ? "Otključaj" : "Napravi sef";

    public AsyncRelayCommand VaultActionCommand => _vaultAction ??= new AsyncRelayCommand(VaultActionAsync);

    public AsyncRelayCommand VaultLockCommand => _vaultLock ??= new AsyncRelayCommand(VaultLockAsync);

    public RelayCommand VaultShowCommand => _vaultShow ??= new RelayCommand(() => OpenFolder?.Invoke(Vault.Folder));

    public async Task VaultActionAsync()
    {
        if (_vaultBusy || !Vault.IsAvailable || Vault.IsOpen) return;

        var creating = !Vault.Exists;
        if (creating && VaultPassword.Length < VaultMinPassword)
        {
            VaultMessage = $"Lozinka mora imati bar {VaultMinPassword} znakova.";
            return;
        }

        if (creating && VaultPassword != VaultRepeat)
        {
            VaultMessage = "Lozinke se ne poklapaju.";
            return;
        }

        _vaultBusy = true;
        try
        {
            var problem = creating ? await Vault.CreateAsync(VaultPassword) : await Vault.OpenAsync(VaultPassword);
            VaultMessage = problem ?? (creating ? "Sef je napravljen i otključan." : "");
            if (problem is null) VaultPassword = VaultRepeat = "";
        }
        finally
        {
            _vaultBusy = false;
            RaiseVault();
        }
    }

    public async Task VaultLockAsync()
    {
        if (_vaultBusy) return;

        _vaultBusy = true;
        try
        {
            VaultMessage = await Vault.LockAsync() ?? "";
        }
        finally
        {
            _vaultBusy = false;
            RaiseVault();
        }
    }

    private void RaiseVault()
    {
        foreach (var name in new[] { nameof(VaultExists), nameof(IsVaultOpen), nameof(IsVaultLocked), nameof(IsVaultNew), nameof(VaultStatus), nameof(VaultActionText) })
            Raise(name);
    }
}

// Strana koju treba pokazati (pretraga u meniju otvara Podešavanja pravo na njoj); pogled je čita i briše.
public sealed partial class SettingsViewModel
{
    private string? _requestedPage;

    public string? RequestedPage
    {
        get => _requestedPage;
        private set => Set(ref _requestedPage, value);
    }

    public void RequestPage(string title)
    {
        _requestedPage = null;
        RequestedPage = title;
    }
}
