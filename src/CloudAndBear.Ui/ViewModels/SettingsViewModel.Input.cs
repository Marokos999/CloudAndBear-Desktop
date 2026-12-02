using System.Runtime.CompilerServices;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

// Miš, dodirna tabla i ponavljanje tastera. Na uređaju ih primenjuje ulaz čim se promene.
public sealed partial class SettingsViewModel
{
    public sealed record ExtraClickChoice(string Title, ExtraRightClick Value);

    public sealed record ClickChoice(string Title, TouchpadClick Value);

    private string _inputTest = "Klikni ovde bilo kojim tasterom miša, pa pritiskaj dugmad i tastere.";

    /// <summary>Poslednje što je stiglo od miša ili tastature u polje za proveru.</summary>
    public string InputTest
    {
        get => _inputTest;
        private set => Set(ref _inputTest, value);
    }

    public void ReportInput(string what) => InputTest = what;

    // ---- miš ----

    private MouseSettings Mouse => _settings.Current.MouseOrDefault();

    private void SetMouse(Func<MouseSettings, MouseSettings> change, [CallerMemberName] string? property = null)
    {
        _settings.Update(s => s with { Mouse = change(s.MouseOrDefault()) });
        Raise(property);
    }

    public bool SwapButtons
    {
        get => Mouse.LeftHanded;
        set => SetMouse(m => m with { LeftHanded = value });
    }

    public double MouseSpeed
    {
        get => Mouse.Speed;
        set => SetMouse(m => m with { Speed = (int)Math.Round(value) });
    }

    public bool MouseAcceleration
    {
        get => Mouse.Acceleration;
        set => SetMouse(m => m with { Acceleration = value });
    }

    public bool MouseNaturalScroll
    {
        get => Mouse.NaturalScroll;
        set => SetMouse(m => m with { NaturalScroll = value });
    }

    /// <summary>Najviše milisekundi između dva klika da bi bili dvoklik.</summary>
    public double DoubleClickMs
    {
        get => Mouse.DoubleClickMs;
        set
        {
            SetMouse(m => m with { DoubleClickMs = (int)Math.Round(value) });
            Raise(nameof(DoubleClickText));
        }
    }

    public string DoubleClickText => $"{Mouse.DoubleClickMs} ms";

    public double MouseScrollSpeed
    {
        get => Mouse.ScrollSpeed;
        set => SetMouse(m => m with { ScrollSpeed = (int)Math.Round(value) });
    }

    public IReadOnlyList<ExtraClickChoice> ExtraClickChoices { get; } =
    [
        new("Samo desni taster", ExtraRightClick.None),
        new("I dugme „nazad“", ExtraRightClick.Back),
        new("I dugme „napred“", ExtraRightClick.Forward),
        new("I srednje (točkić)", ExtraRightClick.Middle),
    ];

    public ExtraClickChoice SelectedExtraClick
    {
        get => ExtraClickChoices.First(c => c.Value == Mouse.ExtraRightClick);
        set
        {
            if (value is not null) SetMouse(m => m with { ExtraRightClick = value.Value });
        }
    }

    // ---- dodirna tabla ----

    private TouchpadSettings Pad => _settings.Current.TouchpadOrDefault();

    private void SetPad(Func<TouchpadSettings, TouchpadSettings> change, [CallerMemberName] string? property = null)
    {
        _settings.Update(s => s with { Touchpad = change(s.TouchpadOrDefault()) });
        Raise(property);
    }

    public bool TouchpadEnabled
    {
        get => Pad.Enabled;
        set => SetPad(t => t with { Enabled = value });
    }

    public bool TouchpadOffWithMouse
    {
        get => Pad.OffWithMouse;
        set => SetPad(t => t with { OffWithMouse = value });
    }

    public double TouchpadSpeed
    {
        get => Pad.Speed;
        set => SetPad(t => t with { Speed = (int)Math.Round(value) });
    }

    public bool TapToClick
    {
        get => Pad.TapToClick;
        set => SetPad(t => t with { TapToClick = value });
    }

    public bool TapDrag
    {
        get => Pad.TapDrag;
        set => SetPad(t => t with { TapDrag = value });
    }

    public IReadOnlyList<ClickChoice> ClickChoices { get; } =
    [
        new("Pritisak sa dva prsta", TouchpadClick.Fingers),
        new("Pritisak u donji desni ugao", TouchpadClick.Corner),
    ];

    public ClickChoice SelectedClick
    {
        get => ClickChoices.First(c => c.Value == Pad.Click);
        set
        {
            if (value is not null) SetPad(t => t with { Click = value.Value });
        }
    }

    public bool TouchpadNaturalScroll
    {
        get => Pad.NaturalScroll;
        set => SetPad(t => t with { NaturalScroll = value });
    }

    public double TouchpadScrollSpeed
    {
        get => Pad.ScrollSpeed;
        set => SetPad(t => t with { ScrollSpeed = (int)Math.Round(value) });
    }

    public bool DisableWhileTyping
    {
        get => Pad.DisableWhileTyping;
        set => SetPad(t => t with { DisableWhileTyping = value });
    }

    // ---- tastatura ----

    private InputKeyboardSettings Keys => _settings.Current.KeysOrDefault();

    private void SetKeys(Func<InputKeyboardSettings, InputKeyboardSettings> change, [CallerMemberName] string? property = null)
    {
        _settings.Update(s => s with { Keys = change(s.KeysOrDefault()) });
        Raise(property);
    }

    public double RepeatDelay
    {
        get => Keys.RepeatDelay;
        set
        {
            SetKeys(k => k with { RepeatDelay = (int)Math.Round(value) });
            Raise(nameof(RepeatDelayText));
        }
    }

    public string RepeatDelayText => $"{Keys.RepeatDelay} ms";

    public double RepeatRate
    {
        get => Keys.RepeatRate;
        set
        {
            SetKeys(k => k with { RepeatRate = (int)Math.Round(value) });
            Raise(nameof(RepeatRateText));
        }
    }

    public string RepeatRateText => $"{Keys.RepeatRate} u sekundi";

    public bool NumLockOn
    {
        get => Keys.NumLock;
        set => SetKeys(k => k with { NumLock = value });
    }
}
