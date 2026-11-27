using System.Windows.Input;
using Avalonia.Threading;
using CloudAndBear.Ui.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

public enum FirstRunStep
{
    Welcome,
    Keyboard,
    Password,
    Done,
}

/// <summary>
/// Ekran prvog pokretanja: dobrodošlica, raspored tastature, lozinka naloga (samo ako je nalog nema) i kraj.
/// Prikazuje se jednom, dok ne postoji fajl sa podešavanjima (vidi <see cref="ISettingsService.IsFirstRun"/>).
/// </summary>
public sealed class FirstRunViewModel : ViewModelBase
{
    public const int MinPasswordLength = 6;

    private readonly IAccountService _account;
    private readonly IKeyboardLayoutService _keyboard;
    private readonly ISettingsService _settings;
    private readonly Action _openNetwork;

    private bool _isActive;
    private bool _isBusy;
    private bool _needsPassword = true;
    private bool _passwordSet;
    private FirstRunStep _step;
    private string _newPassword = "";
    private string _repeatPassword = "";
    private string _message = "";

    public FirstRunViewModel(IAccountService account, IKeyboardLayoutService keyboard, ISettingsService settings, Action openNetwork)
    {
        _account = account;
        _keyboard = keyboard;
        _settings = settings;
        _openNetwork = openNetwork;

        NextCommand = new AsyncRelayCommand(NextAsync, () => !_isBusy);
        BackCommand = new RelayCommand(Back);
        SkipPasswordCommand = new RelayCommand(SkipPassword);
        FinishCommand = new RelayCommand(Finish);
        OpenNetworkCommand = new RelayCommand(() =>
        {
            Finish();
            _openNetwork();
        });

        // raspored može da se promeni i tasterima (Alt+Shift), na niti ulaza
        _keyboard.Changed += () => Dispatcher.UIThread.Post(() => Raise(nameof(SelectedLayout)));
    }

    /// <summary>Čarobnjak je gotov: desktop vraća tastaturu aktivnom prozoru.</summary>
    public event Action? Finished;

    /// <summary>Treba postaviti tastaturu na prvu kontrolu trenutnog koraka (pogled zna koja je).</summary>
    public event Action? FocusRequested;

    public AsyncRelayCommand NextCommand { get; }
    public ICommand BackCommand { get; }
    public ICommand SkipPasswordCommand { get; }
    public ICommand FinishCommand { get; }
    public ICommand OpenNetworkCommand { get; }

    public IReadOnlyList<SettingsViewModel.LayoutChoice> LayoutChoices => SettingsViewModel.AllLayoutChoices;

    public string UserName => _account.UserName;

    public bool IsActive
    {
        get => _isActive;
        private set => Set(ref _isActive, value);
    }

    public FirstRunStep Step
    {
        get => _step;
        private set
        {
            if (!Set(ref _step, value)) return;
            Message = "";
            RaiseStepChanged();
            FocusRequested?.Invoke();
        }
    }

    private void RaiseStepChanged()
    {
        Raise(nameof(IsWelcome));
        Raise(nameof(IsKeyboard));
        Raise(nameof(IsPassword));
        Raise(nameof(IsDone));
        Raise(nameof(CanGoBack));
        Raise(nameof(WelcomeText));
        Raise(nameof(StepText));
        Raise(nameof(DoneText));
        Raise(nameof(NextText));
    }

    /// <summary>Tekst dobrodošlice: nalog se pominje samo kad ima korak sa lozinkom.</summary>
    public string WelcomeText =>
        "Desktop za DevOps i cloud posao: terminal, kontejneri, Kubernetes i mreža na jednom mestu. Ovo je prvo pokretanje. " +
        $"Podesićemo {(_needsPassword ? "tastaturu i nalog" : "tastaturu")}, a sve ostalo možeš kasnije u Podešavanjima.";

    public bool IsWelcome => Step == FirstRunStep.Welcome;
    public bool IsKeyboard => Step == FirstRunStep.Keyboard;
    public bool IsPassword => Step == FirstRunStep.Password;
    public bool IsDone => Step == FirstRunStep.Done;

    public bool CanGoBack => Step is FirstRunStep.Keyboard or FirstRunStep.Password;

    /// <summary>Na primer "Korak 2 od 4" (korak sa lozinkom se ne broji kad nalog već ima lozinku).</summary>
    public string StepText
    {
        get
        {
            var count = _needsPassword ? 4 : 3;
            var number = Step switch
            {
                FirstRunStep.Welcome => 1,
                FirstRunStep.Keyboard => 2,
                FirstRunStep.Password => 3,
                _ => count,
            };
            return $"Korak {number} od {count}";
        }
    }

    /// <summary>Tekst glavnog dugmeta po koracima.</summary>
    public string NextText => Step switch
    {
        FirstRunStep.Password => "Postavi lozinku",
        FirstRunStep.Done => "Počni",
        _ => "Dalje",
    };

    public SettingsViewModel.LayoutChoice SelectedLayout
    {
        get => LayoutChoices.First(c => ReferenceEquals(c.Layout, _keyboard.Current));
        set
        {
            if (value is null) return;
            _keyboard.Select(value.Layout);
            Raise();
        }
    }

    public string NewPassword
    {
        get => _newPassword;
        set => Set(ref _newPassword, value);
    }

    public string RepeatPassword
    {
        get => _repeatPassword;
        set => Set(ref _repeatPassword, value);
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
            NextCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Šta kaže poslednji korak o lozinci (postavljena, preskočena ili je nalog već imao).</summary>
    public string DoneText =>
        _passwordSet ? "Lozinka naloga je postavljena. Ctrl+Alt+L zaključava ekran."
        : _needsPassword ? $"Lozinka nije postavljena, pa se ekran neće zaključavati. Postavi je u konzoli (Ctrl+Alt+Q): sudo passwd {_account.UserName}"
        : "Nalog već ima lozinku. Ctrl+Alt+L zaključava ekran.";

    /// <summary>Počinje čarobnjak; pita nalog da li lozinka treba da se postavi.</summary>
    public async Task StartAsync()
    {
        _needsPassword = !await _account.HasPasswordAsync();
        _passwordSet = false;
        NewPassword = "";
        RepeatPassword = "";
        Message = "";

        _step = FirstRunStep.Welcome;
        Raise(nameof(Step));
        RaiseStepChanged();

        IsActive = true;
        FocusRequested?.Invoke();
    }

    private async Task NextAsync()
    {
        switch (Step)
        {
            case FirstRunStep.Welcome:
                Step = FirstRunStep.Keyboard;
                break;

            case FirstRunStep.Keyboard:
                Step = _needsPassword ? FirstRunStep.Password : FirstRunStep.Done;
                break;

            case FirstRunStep.Password:
                await SetPasswordAsync();
                break;

            case FirstRunStep.Done:
                Finish();
                break;
        }
    }

    private async Task SetPasswordAsync()
    {
        if (_newPassword.Length < MinPasswordLength)
        {
            Message = $"Lozinka mora imati bar {MinPasswordLength} znakova.";
            return;
        }

        if (_newPassword != _repeatPassword)
        {
            Message = "Lozinke se ne poklapaju.";
            return;
        }

        IsBusy = true;
        Message = "";
        string? error;
        try
        {
            error = await _account.SetPasswordAsync(_newPassword);
        }
        catch (Exception e)
        {
            error = $"Lozinka nije postavljena: {e.Message}";
        }

        IsBusy = false;
        if (error is not null)
        {
            Message = error;
            return;
        }

        _passwordSet = true;
        NewPassword = "";
        RepeatPassword = "";
        Step = FirstRunStep.Done;
    }

    private void Back()
    {
        Step = Step == FirstRunStep.Password ? FirstRunStep.Keyboard : FirstRunStep.Welcome;
    }

    private void SkipPassword()
    {
        NewPassword = "";
        RepeatPassword = "";
        Step = FirstRunStep.Done;
    }

    private void Finish()
    {
        if (!IsActive) return;

        _settings.CompleteFirstRun();
        IsActive = false;
        Finished?.Invoke();
    }
}
