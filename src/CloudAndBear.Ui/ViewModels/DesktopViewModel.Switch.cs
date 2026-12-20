using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Nalog na koji se može preći sa zaključanog ekrana.</summary>
public sealed record SwitchUserRow(string Name, ICommand SwitchCommand);

// Više korisnika: sa zaključanog ekrana ("Drugi korisnik") ili iz menija napajanja prelazi se na drugi nalog. Desktop se
// tada ponovo pokreće kao taj korisnik i kreće zaključan, pa se bez njegove lozinke ne ulazi.
public sealed partial class DesktopViewModel
{
    private bool _isSwitchOpen;
    private string _switchMessage = "";
    private IReadOnlyList<SwitchUserRow>? _switchUsers;

    /// <summary>Ostali nalozi koji se prijavljuju (bez trenutnog).</summary>
    public IReadOnlyList<SwitchUserRow> SwitchUsers => _switchUsers ??=
        [.. Services.Users.Users().Where(u => !u.IsCurrent).Select(u => new SwitchUserRow(u.Name, new AsyncRelayCommand(() => SwitchToAsync(u.Name))))];

    public bool HasSwitchUsers => SwitchUsers.Count > 0;

    /// <summary>Na zaključanom ekranu je otvoren spisak naloga.</summary>
    public bool IsSwitchOpen
    {
        get => _isSwitchOpen;
        set
        {
            if (!Set(ref _isSwitchOpen, value)) return;

            if (value)
            {
                // spisak naloga se čita iznova (nalog je mogao biti dodat u međuvremenu)
                _switchUsers = null;
                Raise(nameof(SwitchUsers));
                Raise(nameof(HasSwitchUsers));
                Raise(nameof(SwitchWarning));
            }
            else SwitchMessage = "";
        }
    }

    /// <summary>Šta prelazak znači za dosadašnjeg korisnika (i koji mu je rad nesačuvan).</summary>
    public string SwitchWarning => $"Prelazak zatvara sve programe korisnika {Lock.UserName}. {UnsavedWarning}".TrimEnd();

    public string SwitchMessage
    {
        get => _switchMessage;
        private set
        {
            if (Set(ref _switchMessage, value)) Raise(nameof(HasSwitchMessage));
        }
    }

    public bool HasSwitchMessage => _switchMessage.Length > 0;

    public ICommand ToggleSwitchCommand => new RelayCommand(() => IsSwitchOpen = !IsSwitchOpen);

    /// <summary>Meni napajanja: ekran se zaključava i otvara se spisak naloga.</summary>
    public ICommand SwitchUserCommand => new AsyncRelayCommand(async () =>
    {
        CloseFlyouts(restoreFocus: false);
        await LockAsync();
        if (Lock.IsLocked) IsSwitchOpen = true;
        else Notify("Prelazak na drugi nalog ide sa zaključanog ekrana, a ovaj nalog nema lozinku. Postavi je u Podešavanjima.");
    });

    public async Task SwitchToAsync(string name)
    {
        SwitchMessage = $"Prelazim na nalog {name}…";
        var problem = await Services.Switch.SwitchAsync(name);
        // kad uspe, desktop se gasi sam; poruka ostaje samo ako nije
        if (problem is not null) SwitchMessage = $"Prelazak nije uspeo: {problem}";
    }

    // desktop pokrenut prelaskom: zaključan bez izuzetka (i kad provera naloga ne uspe), a prvo pokretanje čeka otključavanje
    private void LockAfterSwitch()
    {
        Lock.Show();
        if (!Services.Settings.IsFirstRun) return;

        void Continue()
        {
            Lock.Unlocked -= Continue;
            _ = FirstRun.StartAsync();
        }

        Lock.Unlocked += Continue;
    }
}
