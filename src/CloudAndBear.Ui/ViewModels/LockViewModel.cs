using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Zaključani ekran: lozinka, poruka o grešci i otključavanje. Prozori ispod ostaju kakvi jesu.</summary>
public sealed class LockViewModel : ViewModelBase
{
    private readonly IAuthService _auth;
    private bool _isLocked;
    private bool _isBusy;
    private string _password = "";
    private string _message = "";

    public LockViewModel(IAuthService auth)
    {
        _auth = auth;
        UnlockCommand = new AsyncRelayCommand(UnlockAsync, () => !_isBusy && _password.Length > 0);
    }

    /// <summary>Ekran je otključan: desktop vraća tastaturu aktivnom prozoru.</summary>
    public event Action? Unlocked;

    /// <summary>Polje za lozinku traži tastaturu (pri zaključavanju i posle pogrešne lozinke).</summary>
    public event Action? FocusRequested;

    public AsyncRelayCommand UnlockCommand { get; }

    public string UserName => _auth.UserName;

    public string? Hint => _auth.Hint;

    public bool IsLocked
    {
        get => _isLocked;
        private set
        {
            if (!Set(ref _isLocked, value)) return;
            Raise(nameof(ShellOpacity));
        }
    }

    /// <summary>Prozori i traka se ne vide dok je zaključano (sadržaj ne sme da se čita kroz zaključan ekran).</summary>
    public double ShellOpacity => _isLocked ? 0 : 1;

    public string Password
    {
        get => _password;
        set
        {
            if (!Set(ref _password, value)) return;
            UnlockCommand.RaiseCanExecuteChanged();
        }
    }

    public string Message
    {
        get => _message;
        private set
        {
            if (!Set(ref _message, value)) return;
            Raise(nameof(HasMessage));
        }
    }

    public bool HasMessage => _message.Length > 0;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (!Set(ref _isBusy, value)) return;
            UnlockCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Zaključava ekran (poziva desktop pošto proveri da nalog ima lozinku).</summary>
    public void Show()
    {
        Password = "";
        Message = "";
        IsLocked = true;
        FocusRequested?.Invoke();
    }

    private async Task UnlockAsync()
    {
        IsBusy = true;
        Message = "";

        bool ok;
        try
        {
            ok = await _auth.VerifyAsync(_password);
        }
        catch (Exception e)
        {
            ok = false;
            Message = $"Provera nije uspela: {e.Message}";
        }

        IsBusy = false;
        Password = "";

        if (ok)
        {
            IsLocked = false;
            Unlocked?.Invoke();
            return;
        }

        if (!HasMessage) Message = "Pogrešna lozinka.";
        FocusRequested?.Invoke();
    }
}
