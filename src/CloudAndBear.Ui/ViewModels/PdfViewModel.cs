using System.Globalization;
using Avalonia.Media.Imaging;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Čitač PDF-a: jedna strana na ekranu, listanje (strelice, Page Up/Down), uvećanje i skok na stranu. Strane crta
/// <see cref="IPdfService"/>; pri većem uvećanju strana se crta iznova u većoj rezoluciji da slova ostanu oštra.
/// </summary>
public sealed class PdfViewModel : ViewModelBase, IWindowTitle, IDisposable
{
    public const int BaseDpi = 110;

    private readonly IPdfService _pdf;
    private Bitmap? _bitmap;
    private int _page = 1;
    private int _pageCount;
    private double? _zoom;
    private double _shownZoom = 1;
    private string _problem = "";
    private int _renderedDpi;
    private int _request;

    public PdfViewModel(IPdfService pdf, string path, Action<string>? showFolder = null)
    {
        _pdf = pdf;
        Path = path;
        Previous = new RelayCommand(() => Page--, () => Page > 1);
        Next = new RelayCommand(() => Page++, () => Page < PageCount);
        First = new RelayCommand(() => Page = 1, () => Page > 1);
        Last = new RelayCommand(() => Page = PageCount, () => Page < PageCount);
        ZoomIn = new RelayCommand(() => Zoom = Math.Min(ImageViewModel.MaxZoom, ShownZoom * ImageViewModel.ZoomStep));
        ZoomOut = new RelayCommand(() => Zoom = Math.Max(ImageViewModel.MinZoom, ShownZoom / ImageViewModel.ZoomStep));
        Fit = new RelayCommand(() => Zoom = null);
        ShowFolder = new RelayCommand(() => showFolder?.Invoke(System.IO.Path.GetDirectoryName(Path) ?? "/"));
        Loading = LoadAsync();
    }

    public string Path { get; }

    public string WindowTitle => System.IO.Path.GetFileName(Path);

    public RelayCommand Previous { get; }

    public RelayCommand Next { get; }

    public RelayCommand First { get; }

    public RelayCommand Last { get; }

    public RelayCommand ZoomIn { get; }

    public RelayCommand ZoomOut { get; }

    public RelayCommand Fit { get; }

    public RelayCommand ShowFolder { get; }

    /// <summary>Posao koji je u toku (otvaranje ili crtanje strane); provere ga čekaju.</summary>
    public Task Loading { get; private set; }

    public Bitmap? Bitmap
    {
        get => _bitmap;
        private set => Set(ref _bitmap, value);
    }

    public int PageCount
    {
        get => _pageCount;
        private set
        {
            if (Set(ref _pageCount, value)) Raise(nameof(PageText));
        }
    }

    /// <summary>Strana na ekranu (prva je 1); van opsega se svodi na najbližu.</summary>
    public int Page
    {
        get => _page;
        set
        {
            var page = Math.Clamp(value, 1, Math.Max(1, PageCount));
            if (!Set(ref _page, page)) return;

            Raise(nameof(PageText));
            RaiseCommands();
            Loading = RenderAsync();
        }
    }

    public string PageText => PageCount == 0 ? "" : $"{Page.ToString(CultureInfo.InvariantCulture)} / {PageCount.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Zadato uvećanje; null znači da strana staje u prozor.</summary>
    public double? Zoom
    {
        get => _zoom;
        set
        {
            if (!Set(ref _zoom, value)) return;

            // veće uvećanje: strana u većoj rezoluciji (najviše 3 puta osnovne)
            if (DpiFor(value) != _renderedDpi) Loading = RenderAsync();
        }
    }

    /// <summary>Uvećanje koje je pogled zaista primenio.</summary>
    public double ShownZoom
    {
        get => _shownZoom;
        set => Set(ref _shownZoom, value);
    }

    public string Problem
    {
        get => _problem;
        private set
        {
            if (Set(ref _problem, value)) Raise(nameof(HasProblem));
        }
    }

    public bool HasProblem => _problem.Length > 0;

    public static int DpiFor(double? zoom) => zoom is > 1.5 ? BaseDpi * (zoom > 2.5 ? 3 : 2) : BaseDpi;

    private async Task LoadAsync()
    {
        if (!_pdf.IsAvailable)
        {
            Problem = "Za čitanje PDF-a treba paket poppler-utils.";
            return;
        }

        PageCount = await _pdf.PageCountAsync(Path);
        if (PageCount == 0)
        {
            Problem = "Ovaj PDF ne može da se otvori.";
            return;
        }

        RaiseCommands();
        await RenderAsync();
    }

    private async Task RenderAsync()
    {
        if (PageCount == 0) return;

        var request = ++_request;
        var dpi = DpiFor(_zoom);
        var png = await _pdf.RenderAsync(Path, _page, dpi);
        if (request != _request) return;   // u međuvremenu je tražena druga strana

        if (png is null)
        {
            Problem = "Strana ne može da se prikaže.";
            return;
        }

        try
        {
            using var stream = new MemoryStream(png);
            var old = Bitmap;
            Bitmap = new Bitmap(stream);
            old?.Dispose();
            _renderedDpi = dpi;
            Problem = "";
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            Problem = "Strana ne može da se prikaže.";
        }
    }

    private void RaiseCommands()
    {
        Previous.RaiseCanExecuteChanged();
        Next.RaiseCanExecuteChanged();
        First.RaiseCanExecuteChanged();
        Last.RaiseCanExecuteChanged();
    }

    public void Dispose() => Bitmap?.Dispose();
}
