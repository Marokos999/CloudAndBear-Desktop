namespace CloudAndBear.Ui.Input;

/// <summary>Uključeni rasporedi tastature i izabrani među njima. Na uređaju ih čita i menja ulaz (Alt+Shift), a traka ih prikazuje.</summary>
public interface IKeyboardLayoutService
{
    KeyboardLayout Current { get; }

    /// <summary>Uključeni rasporedi, po redu kojim ih menja Alt+Shift (bar jedan).</summary>
    IReadOnlyList<KeyboardLayout> Layouts { get; }

    /// <summary>Izabrani raspored se promenio (može stići sa niti ulaza).</summary>
    event Action? Changed;

    /// <summary>Spisak uključenih rasporeda se promenio (Podešavanja).</summary>
    event Action? LayoutsChanged;

    /// <summary>Sledeći raspored po redu.</summary>
    void Next();

    /// <summary>Bira zadati raspored (Podešavanja); mora biti među uključenim.</summary>
    void Select(KeyboardLayout layout);

    /// <summary>Uključuje zadate rasporede (bar jedan, bez ponavljanja); izabrani ostaje ako je među njima.</summary>
    void SetLayouts(IReadOnlyList<KeyboardLayout> layouts);
}

/// <summary>
/// Rasporedi sa pamćenjem u fajl (u folderu stanja aplikacije): prva linija je izabrani, druga uključeni, razdvojeni sa ";".
/// Fajl sa jednom linijom (stariji) znači podrazumevane rasporede. Bez fajla se ne pamti ništa (pregled na PC-u).
/// Čitanje je bezbedno sa bilo koje niti.
/// </summary>
public sealed class KeyboardLayoutService : IKeyboardLayoutService
{
    /// <summary>Najviše uključenih rasporeda: xkb (pa i Wayland) ima najviše četiri grupe.</summary>
    public const int MaxLayouts = 4;

    private readonly string? _stateFile;
    private volatile KeyboardLayout _current;
    private volatile IReadOnlyList<KeyboardLayout> _layouts;

    public KeyboardLayoutService(string? stateFile = null)
    {
        _stateFile = stateFile;
        (_current, _layouts) = Load();
    }

    /// <summary>Gde uređaj pamti raspored (folder stanja, vidi <see cref="Services.UserState"/>).</summary>
    public static string DefaultStateFile() => Path.Combine(Services.UserState.Folder(), "layout");

    public KeyboardLayout Current => _current;

    public IReadOnlyList<KeyboardLayout> Layouts => _layouts;

    public event Action? Changed;

    public event Action? LayoutsChanged;

    public void Next()
    {
        var all = _layouts;
        var index = 0;
        for (var i = 0; i < all.Count; i++)
            if (ReferenceEquals(all[i], _current)) index = i;

        Select(all[(index + 1) % all.Count]);
    }

    public void Select(KeyboardLayout layout)
    {
        if (ReferenceEquals(layout, _current) || !_layouts.Contains(layout)) return;

        _current = layout;
        Save();
        Changed?.Invoke();
    }

    public void SetLayouts(IReadOnlyList<KeyboardLayout> layouts)
    {
        var next = layouts.Distinct().Take(MaxLayouts).ToList();
        if (next.Count == 0 || next.SequenceEqual(_layouts)) return;

        _layouts = next;
        var changed = !next.Contains(_current);
        if (changed) _current = next[0];
        Save();
        LayoutsChanged?.Invoke();
        if (changed) Changed?.Invoke();
    }

    private (KeyboardLayout Current, IReadOnlyList<KeyboardLayout> Layouts) Load()
    {
        IReadOnlyList<KeyboardLayout> layouts = KeyboardLayout.All;
        if (_stateFile is null) return (KeyboardLayout.Us, layouts);

        try
        {
            var lines = File.ReadAllLines(_stateFile);
            if (lines.Length > 1)
            {
                var chosen = lines[1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(KeyboardLayout.Find).OfType<KeyboardLayout>().Distinct().Take(MaxLayouts).ToList();
                if (chosen.Count > 0) layouts = chosen;
            }

            var current = lines.Length > 0 ? layouts.FirstOrDefault(l => l.Name == lines[0].Trim()) : null;
            return (current ?? layouts[0], layouts);
        }
        catch
        {
            return (KeyboardLayout.Us, layouts);
        }
    }

    private void Save()
    {
        if (_stateFile is null) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_stateFile)!);
            File.WriteAllLines(_stateFile, [_current.Name, string.Join(';', _layouts.Select(l => l.Name))]);
        }
        catch
        {
            // nema prava ili mesta: raspored važi do izlaska iz aplikacije
        }
    }
}
