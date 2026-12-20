using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

public partial class SoftwareView : UserControl
{
    /// <summary>Na koliko se baner sam smenjuje.</summary>
    public static TimeSpan BannerInterval { get; set; } = TimeSpan.FromSeconds(7);

    private DispatcherTimer? _banner;

    public SoftwareView() => InitializeComponent();

    // baner se smenjuje samo dok je prozor na ekranu i naslovna strana se vidi
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _banner = new DispatcherTimer { Interval = BannerInterval };
        _banner.Tick += (_, _) =>
        {
            if (DataContext is SoftwareViewModel { ShowFeatured: true, IsExplore: true } model) model.MoveBanner(1);
        };
        _banner.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _banner?.Stop();
        _banner = null;
        base.OnDetachedFromVisualTree(e);
    }
}
