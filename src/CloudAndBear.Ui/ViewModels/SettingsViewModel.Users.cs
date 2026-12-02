using System.Collections.ObjectModel;
using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

// Nalozi i SSH. Spisak i stanje se čitaju bez prava, a izmene idu u prozor terminala (pkexec traži lozinku administratora).
public sealed partial class SettingsViewModel
{
    /// <param name="CanDocker">Postoji grupa docker, pa red nudi dugme.</param>
    /// <param name="InDocker">Nalog je u grupi docker (praktično root).</param>
    public sealed record AccountRow(string Name, string Kind, bool IsCurrent, bool CanDocker, bool InDocker, ICommand ToggleDockerCommand)
    {
        public string DockerButtonText => InDocker ? "Isključi Docker" : "Uključi Docker";
    }

    private IUserAdminService _users = new FakeUserAdminService();
    private Action<PackageCommand, Action>? _runCommand;
    private string _hostname = "";
    private string _newUserName = "";
    private bool _newUserAdmin;
    private string _userMessage = "";
    private SshState _ssh = SshState.Missing;

    public ObservableCollection<AccountRow> Accounts { get; } = [];

    private bool _dockerAvailable;

    /// <summary>Računar ima grupu docker: pod spiskom naloga stoji objašnjenje i svaki red nudi prekidač.</summary>
    public bool DockerAvailable
    {
        get => _dockerAvailable;
        private set => Set(ref _dockerAvailable, value);
    }

    public string NewUserName
    {
        get => _newUserName;
        set
        {
            if (Set(ref _newUserName, value.Trim())) UserMessage = "";
        }
    }

    /// <summary>Novi nalog je administrator (grupa sudo).</summary>
    public bool NewUserAdmin
    {
        get => _newUserAdmin;
        set => Set(ref _newUserAdmin, value);
    }

    public string UserMessage
    {
        get => _userMessage;
        private set
        {
            if (Set(ref _userMessage, value)) Raise(nameof(HasUserMessage));
        }
    }

    public bool HasUserMessage => UserMessage.Length > 0;

    public ICommand AddUserCommand => new RelayCommand(AddUser);

    /// <summary>Stanje SSH servera jednom rečenicom.</summary>
    public string SshText => !_ssh.Installed
        ? "SSH server nije instaliran (u Programima: openssh-server)."
        : _ssh.Active ? _ssh.Enabled ? "SSH server radi i pokreće se sa računarom." : "SSH server radi do isključenja računara."
        : _ssh.Enabled ? "SSH server je uključen, ali sada ne radi." : "SSH server je isključen.";

    /// <summary>Kako se prijavljuje sa drugog računara.</summary>
    public string SshHint => _ssh is { Installed: true, Active: true } && _hostname.Length > 0
        ? $"Prijava sa drugog računara: ssh {Accounts.FirstOrDefault(a => a.IsCurrent)?.Name ?? "nalog"}@{_hostname}"
        : "";

    public bool HasSshHint => SshHint.Length > 0;

    public bool CanToggleSsh => _ssh.Installed;

    public bool IsSshOn => _ssh is { Installed: true, Active: true, Enabled: true };

    public string SshButtonText => IsSshOn ? "Isključi SSH (traži lozinku administratora)" : "Uključi SSH (traži lozinku administratora)";

    public ICommand ToggleSshCommand => new RelayCommand(() => RunPrivileged(_users.Ssh(!IsSshOn)));

    private void AddUser()
    {
        if (UserNames.Validate(NewUserName, Accounts.Select(a => a.Name)) is { } problem)
        {
            UserMessage = problem;
            return;
        }

        var name = NewUserName;
        RunPrivileged(_users.AddUser(name, NewUserAdmin));
        NewUserName = "";
        NewUserAdmin = false;
    }

    private void ToggleDocker(string name, bool on)
    {
        try
        {
            RunPrivileged(_users.Docker(name, on));
        }
        catch (ArgumentException e)
        {
            UserMessage = e.Message;
        }
    }

    private void RunPrivileged(PackageCommand command)
    {
        if (_runCommand is null)
        {
            UserMessage = "Ova radnja se ovde ne može pokrenuti.";
            return;
        }

        _runCommand(command, () => Dispatcher_Post(RefreshUsers));
    }

    private static void Dispatcher_Post(Action action) => Avalonia.Threading.Dispatcher.UIThread.Post(action);

    private void LoadUsers()
    {
        Accounts.Clear();
        var docker = _users.DockerAvailable;
        foreach (var user in _users.Users())
        {
            var name = user.Name;
            var kind = (user.IsAdmin ? "administrator" : "običan nalog") + (user.IsCurrent ? " (ti)" : "") + (user.InDocker ? ", Docker (root)" : "");
            Accounts.Add(new AccountRow(name, kind, user.IsCurrent, docker, user.InDocker, new RelayCommand(() => ToggleDocker(name, !user.InDocker))));
        }

        DockerAvailable = docker;
        Raise(nameof(SshHint));
        Raise(nameof(HasSshHint));
    }

    private async Task RefreshSshAsync()
    {
        _ssh = await _users.SshStateAsync();
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Raise(nameof(SshText));
            Raise(nameof(SshHint));
            Raise(nameof(HasSshHint));
            Raise(nameof(CanToggleSsh));
            Raise(nameof(IsSshOn));
            Raise(nameof(SshButtonText));
        });
    }

    /// <summary>Čita naloge i stanje SSH-a iznova (posle radnje u terminalu).</summary>
    public void RefreshUsers()
    {
        LoadUsers();
        _ = RefreshSshAsync();
    }
}
