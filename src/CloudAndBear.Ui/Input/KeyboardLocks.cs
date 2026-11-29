namespace CloudAndBear.Ui.Input;

/// <summary>
/// Num Lock i Caps Lock: stanje vodi ulaz uređaja, a po njemu se pale lampice i programima se javlja isto stanje (i
/// kad je taster pritisnut dok program nije imao tastaturu). Čitanje je bezbedno sa bilo koje niti.
/// </summary>
public sealed class KeyboardLocks
{
    private readonly object _lock = new();
    private bool _num;
    private bool _caps;

    public bool NumLock
    {
        get
        {
            lock (_lock) return _num;
        }
    }

    public bool CapsLock
    {
        get
        {
            lock (_lock) return _caps;
        }
    }

    /// <summary>Stanje se promenilo (stiže sa niti koja ga je promenila).</summary>
    public event Action? Changed;

    public void Set(bool numLock, bool capsLock)
    {
        lock (_lock)
        {
            if (_num == numLock && _caps == capsLock) return;

            _num = numLock;
            _caps = capsLock;
        }

        Changed?.Invoke();
    }
}
