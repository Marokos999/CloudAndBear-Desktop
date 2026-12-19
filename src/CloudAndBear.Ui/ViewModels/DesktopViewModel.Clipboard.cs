using System.Collections.ObjectModel;
using System.Windows.Input;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Jedan kopirani tekst u istoriji međuspremnika.</summary>
public sealed class ClipboardEntryViewModel
{
    public ClipboardEntryViewModel(string text, Action<ClipboardEntryViewModel> choose)
    {
        Text = text;
        ChooseCommand = new RelayCommand(() => choose(this));
        var lines = text.Split('\n');
        var first = lines.Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
        Preview = first.Length > 80 ? first[..80] + "…" : first;
        Info = lines.Length > 1 ? $"{lines.Length} reda, {text.Length} znakova" : $"{text.Length} znakova";
    }

    public string Text { get; }

    /// <summary>Prvi neprazan red, skraćen.</summary>
    public string Preview { get; }

    public string Info { get; }

    public ICommand ChooseCommand { get; }
}

/// <summary>
/// Istorija međuspremnika (uzor: Klipper u Plasmi, Super+V): poslednjih <see cref="ClipboardLimit"/> kopiranih tekstova, iz
/// desktopa i iz spoljnih programa. Klik na stavku je ponovo stavlja u međuspremnik (lepi se sa Ctrl+V). Istorija je samo u
/// memoriji i briše se kad se ekran zaključa, jer se kroz međuspremnik kopiraju i lozinke.
/// </summary>
public sealed partial class DesktopViewModel
{
    public const int ClipboardLimit = 20;

    /// <summary>Duži tekst se ne pamti (ostaje samo u međuspremniku).</summary>
    public const int ClipboardMaxLength = 100_000;

    public ObservableCollection<ClipboardEntryViewModel> ClipboardHistory { get; } = [];

    public bool HasClipboardHistory => ClipboardHistory.Count > 0;

    public ICommand ToggleClipboardCommand { get; private set; } = null!;

    public ICommand ClearClipboardCommand { get; private set; } = null!;

    /// <summary>Stavlja tekst u međuspremnik desktopa i programa (daje ga pogled).</summary>
    public Action<string>? CopyText { get; set; }

    public bool IsClipboardOpen
    {
        get => _flyout == PanelFlyout.Clipboard;
        set => SetOpen(PanelFlyout.Clipboard, value);
    }

    private void InitClipboard()
    {
        ToggleClipboardCommand = new RelayCommand(() => IsClipboardOpen = !IsClipboardOpen);
        ClearClipboardCommand = new RelayCommand(ClearClipboard);
        ClipboardHistory.CollectionChanged += (_, _) => Raise(nameof(HasClipboardHistory));
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(IsCovered) && IsCovered) ClearClipboard();   // zaključan ekran: istorija ne čeka sledećeg za tastaturom
        };
    }

    /// <summary>Nešto je kopirano (u desktopu ili u programu): ide na vrh istorije, bez ponavljanja.</summary>
    public void RememberClipboard(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > ClipboardMaxLength) return;
        if (ClipboardHistory.Count > 0 && ClipboardHistory[0].Text == text) return;

        for (var i = ClipboardHistory.Count - 1; i >= 0; i--)
            if (ClipboardHistory[i].Text == text) ClipboardHistory.RemoveAt(i);

        ClipboardHistory.Insert(0, new ClipboardEntryViewModel(text, ChooseClipboard));
        while (ClipboardHistory.Count > ClipboardLimit) ClipboardHistory.RemoveAt(ClipboardHistory.Count - 1);
    }

    /// <summary>Izabrana stavka postaje sadržaj međuspremnika (i ide na vrh); prozor istorije se zatvara.</summary>
    public void ChooseClipboard(ClipboardEntryViewModel entry)
    {
        CopyText?.Invoke(entry.Text);
        RememberClipboard(entry.Text);
        CloseFlyouts();
    }

    public void ClearClipboard() => ClipboardHistory.Clear();
}
