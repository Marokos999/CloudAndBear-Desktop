using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace CloudAndBear.Ui.Views;

/// <summary>Prazno stanje programa: ikona, naslov i objašnjenje (isti izgled svuda gde nema sadržaja).</summary>
public partial class EmptyState : UserControl
{
    public static readonly StyledProperty<string?> IconProperty = AvaloniaProperty.Register<EmptyState, string?>(nameof(Icon));
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<EmptyState, string?>(nameof(Title));
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<EmptyState, string?>(nameof(Text));

    public EmptyState()
    {
        InitializeComponent();
        Apply();
    }

    /// <summary>Putanja ikone (kao u <c>Icons</c>).</summary>
    public string? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IconProperty || change.Property == TitleProperty || change.Property == TextProperty) Apply();
    }

    private void Apply()
    {
        if (IconPath is null) return;

        IconPath.Data = string.IsNullOrEmpty(Icon) ? null : Geometry.Parse(Icon);
        TitleText.Text = Title;
        TitleText.IsVisible = !string.IsNullOrEmpty(Title);
        BodyText.Text = Text;
        BodyText.IsVisible = !string.IsNullOrEmpty(Text);
    }
}
