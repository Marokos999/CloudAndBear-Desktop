using System.Collections.ObjectModel;
using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

// Bezbednost: semafor za zaštitni zid, AppArmor, zakrpe, šifrovanje diska, SSH, Secure Boot, jezgro i grupe sa root pravima.
// Kartica samo čita; "Popravi" (kad provera to nudi) otvara Terminal sa pkexec, a ostalo su naredbe koje kartica predlaže.
public sealed partial class SettingsViewModel
{
    public sealed record SecurityRow(string Title, string Detail, string Hint, SecurityLevel Level, ICommand? Fix = null)
    {
        public bool CanFix => Fix is not null;
        public bool IsGood => Level == SecurityLevel.Good;
        public bool IsWarn => Level == SecurityLevel.Warn;
        public bool IsBad => Level == SecurityLevel.Bad;
        public bool HasHint => Hint.Length > 0;
    }

    private ISecurityService _security = new FakeSecurityService();
    private string _securitySummary = "Proveravam…";
    private bool _isCheckingSecurity;

    public ObservableCollection<SecurityRow> SecurityRows { get; } = [];

    /// <summary>Jedna rečenica: koliko provera je u redu, i da li ima onih koje traže pažnju.</summary>
    public string SecuritySummary
    {
        get => _securitySummary;
        private set => Set(ref _securitySummary, value);
    }

    public bool IsCheckingSecurity
    {
        get => _isCheckingSecurity;
        private set => Set(ref _isCheckingSecurity, value);
    }

    public ICommand RefreshSecurityCommand => new AsyncRelayCommand(RefreshSecurityAsync);

    /// <summary>Čita stanje zaštite iznova (pri otvaranju Podešavanja i na "Proveri ponovo").</summary>
    public async Task RefreshSecurityAsync()
    {
        if (IsCheckingSecurity) return;

        IsCheckingSecurity = true;
        try
        {
            var checks = await _security.CheckAsync();
            SecurityRows.Clear();
            foreach (var check in checks)
                SecurityRows.Add(new SecurityRow(check.Title, check.Detail, check.Hint, check.Level,
                    check.Fix.Length > 0 && _runCommand is { } run
                        ? new RelayCommand(() => run(check.FixCommand(), () => Dispatcher_Post(() => _ = RefreshSecurityAsync())))
                        : null));

            var good = checks.Count(c => c.Level == SecurityLevel.Good);
            var bad = checks.Count(c => c.Level == SecurityLevel.Bad);
            var warn = checks.Count(c => c.Level == SecurityLevel.Warn);
            SecuritySummary = bad > 0 ? $"{good} od {checks.Count} u redu, {bad} je rupa."
                : warn > 0 ? $"{good} od {checks.Count} u redu, {warn} traži pažnju."
                : $"Sve provere su u redu ({good} od {checks.Count}).";
        }
        catch (Exception e)
        {
            SecuritySummary = $"Provera nije uspela: {e.Message}";
        }
        finally
        {
            IsCheckingSecurity = false;
        }
    }
}
