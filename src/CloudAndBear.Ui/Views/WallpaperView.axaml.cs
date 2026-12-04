using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>Pozadina desktopa: statična slika medveda ili izabrana pozadina (preliv, planine, slika iz foldera).</summary>
public partial class WallpaperView : UserControl
{
    private const string BearUri = "avares://CloudAndBear.Ui/Assets/wallpaper-bear.jpg";

    public static readonly StyledProperty<WallpaperChoice?> ChoiceProperty =
        AvaloniaProperty.Register<WallpaperView, WallpaperChoice?>(nameof(Choice));

    private Bitmap? _custom;   // slika izabrane pozadine, uništava se kad se zameni
    private Bitmap? _bear;     // slika medveda, pravi se jednom

    public WallpaperView() => InitializeComponent();

    /// <summary>Izabrana pozadina; ništa ili medved znači slika medveda.</summary>
    public WallpaperChoice? Choice
    {
        get => GetValue(ChoiceProperty);
        set => SetValue(ChoiceProperty, value);
    }

    /// <summary>Javlja svaku sliku koja se prikaže, da "staklo" ispod pilula i prozora bude od iste slike.</summary>
    public event Action<Bitmap>? Shown;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Apply();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ChoiceProperty && TopLevel.GetTopLevel(this) is not null) Apply();
    }

    private void Apply()
    {
        var previous = _custom;
        _custom = null;
        if (Choice is { Kind: not WallpaperKind.Bear } choice)
        {
            try
            {
                _custom = WallpaperImages.Load(choice);
            }
            catch (Exception)
            {
                // slika koja se ne čita (obrisana, oštećena): ostaje medved
            }
        }

        var shown = _custom ?? (_bear ??= new Bitmap(AssetLoader.Open(new Uri(BearUri))));
        Frame.Source = shown;
        Shown?.Invoke(shown);
        previous?.Dispose();
    }
}
