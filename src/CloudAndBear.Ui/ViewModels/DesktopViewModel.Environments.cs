using System.ComponentModel;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Prozori po okruženju (kao radni prostori): prozor pripada okruženju u kom je otvoren i vidi se samo dok je ono
/// izabrano. Traka i Alt+Tab pokazuju sve prozore; izbor prozora iz drugog okruženja prelazi u njega. Super+Shift+broj
/// premešta aktivni prozor. Isključuje se u Podešavanjima (tada su svi prozori zajednički, kao ranije).
/// </summary>
public sealed partial class DesktopViewModel
{
    /// <summary>Da li su prozori razdvojeni (podešavanje).</summary>
    public bool SeparateWindows => Services.Settings.Current.WindowsPerEnvironment;

    private void StartEnvironments()
    {
        Dock.PropertyChanged += OnDockChanged;
        Windows.CollectionChanged += (_, _) => CountEnvironmentWindows();
        Services.Settings.Changed += ApplyEnvironment;
    }

    private void OnDockChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DockViewModel.Selected)) ApplyEnvironment();
    }

    /// <summary>Posle promene okruženja ili podešavanja: koji prozori se vide, i koji je aktivan.</summary>
    private void ApplyEnvironment()
    {
        var current = Dock.Selected.Key;
        foreach (var window in Windows) window.IsElsewhere = SeparateWindows && window.Environment != current;
        CountEnvironmentWindows();
        if (ActiveWindow is { IsElsewhere: true } hidden)
        {
            hidden.IsActive = false;
            ActivateTopmost();
        }
        else if (ActiveWindow is null) ActivateTopmost();
    }

    private void CountEnvironmentWindows()
    {
        foreach (var environment in Dock.Environments)
            environment.Count = SeparateWindows ? Windows.Count(w => w.Environment == environment.Key) : 0;
    }

    /// <summary>Super+Shift+broj: aktivni prozor ide u okruženje po redu (prvo je 1); ostaje se u trenutnom.</summary>
    public void MoveActiveToEnvironment(int number)
    {
        if (!SeparateWindows || ActiveWindow is not { } window || number < 1 || number > Dock.Environments.Count) return;

        var target = Dock.Environments[number - 1];
        if (window.Environment == target.Key) return;

        window.Environment = target.Key;
        Notify($"Prozor je premešten u okruženje {target.Title}.");
        ApplyEnvironment();
    }
}
