using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

// Pristupačnost: veličina teksta i kursora. Važe odmah (DesktopView ih primenjuje).
public sealed partial class SettingsViewModel
{
    public sealed record SizeChoice(string Title, int Percent);

    private AccessibilitySettings Accessibility => _settings.Current.AccessibilityOrDefault();

    public IReadOnlyList<SizeChoice> TextSizeChoices { get; } =
        [.. AccessibilitySettings.TextSizes.Select(p => new SizeChoice(p == 100 ? "Uobičajena" : $"{p} %", p))];

    public IReadOnlyList<SizeChoice> CursorSizeChoices { get; } =
        [.. AccessibilitySettings.CursorSizes.Select(p => new SizeChoice(p == 100 ? "Uobičajen" : $"{p} %", p))];

    public SizeChoice SelectedTextSize
    {
        get => TextSizeChoices.FirstOrDefault(c => c.Percent == Accessibility.TextPercent) ?? TextSizeChoices[0];
        set
        {
            if (value is null) return;

            _settings.Update(s => s with { Accessibility = s.AccessibilityOrDefault() with { TextPercent = value.Percent } });
            Raise();
        }
    }

    public SizeChoice SelectedCursorSize
    {
        get => CursorSizeChoices.FirstOrDefault(c => c.Percent == Accessibility.CursorPercent) ?? CursorSizeChoices[0];
        set
        {
            if (value is null) return;

            _settings.Update(s => s with { Accessibility = s.AccessibilityOrDefault() with { CursorPercent = value.Percent } });
            Raise();
        }
    }
}
