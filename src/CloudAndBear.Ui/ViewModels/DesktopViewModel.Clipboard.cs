using System.Collections.ObjectModel;
using System.Windows.Input;
using Avalonia.Media.Imaging;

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

    /// <summary>Kopirana slika (snimak ekrana): umanjena za prikaz, a <see cref="Png"/> je cela.</summary>
    public ClipboardEntryViewModel(byte[] png, Action<ClipboardEntryViewModel> choose)
    {
        Text = "";
        Png = png;
        ChooseCommand = new RelayCommand(() => choose(this));
        Preview = "Slika";
        Info = $"{Math.Max(1, png.Length / 1024)} kB";
        try
        {
            using var stream = new MemoryStream(png);
            Image = Bitmap.DecodeToHeight(stream, 96);
        }
        catch (Exception)
        {
            Image = null;   // nečitljiva slika ostaje u istoriji bez umanjenog prikaza
        }
    }

    /// <summary>PNG kopirane slike; null za tekst.</summary>
    public byte[]? Png { get; }

    public Bitmap? Image { get; }

    public bool HasImage => Image is not null;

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

    /// <summary>Slike su velike, pa ih se pamti manje.</summary>
    public const int ClipboardImageLimit = 5;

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
        if (entry.Png is { } png)
        {
            CopyImage(png);
            CloseFlyouts();
            return;
        }

        CopyText?.Invoke(entry.Text);
        RememberClipboard(entry.Text);
        CloseFlyouts();
    }

    /// <summary>Slika ide u međuspremnik programa i na vrh istorije (pamti se najviše <see cref="ClipboardImageLimit"/> slika).</summary>
    public void CopyImage(byte[] png)
    {
        Services.External.SetClipboardImage(png);
        RememberImage(png);
    }

    /// <summary>Slika kopirana u programu (PNG): ide samo u istoriju, međuspremnik programa se ne dira.</summary>
    public void RememberImage(byte[] png)
    {
        // samo prava PNG slika razumne veličine (istorija je u memoriji)
        if (png.Length is < 8 or > 32_000_000 || !png.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return;

        for (var i = ClipboardHistory.Count - 1; i >= 0; i--)
            if (ClipboardHistory[i].Png is { } old && old.AsSpan().SequenceEqual(png)) ClipboardHistory.RemoveAt(i);

        ClipboardHistory.Insert(0, new ClipboardEntryViewModel(png, ChooseClipboard));
        var images = 0;
        for (var i = 0; i < ClipboardHistory.Count; i++)
            if (ClipboardHistory[i].Png is not null && ++images > ClipboardImageLimit) ClipboardHistory.RemoveAt(i--);
        while (ClipboardHistory.Count > ClipboardLimit) ClipboardHistory.RemoveAt(ClipboardHistory.Count - 1);
    }

    public void ClearClipboard() => ClipboardHistory.Clear();
}
