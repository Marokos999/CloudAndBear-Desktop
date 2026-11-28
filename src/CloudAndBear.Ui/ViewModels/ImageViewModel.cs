using System.Globalization;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Prikaz slika: jedna slika, listanje ostalih iz iste fascikle, uvećanje i okretanje (samo prikaz).</summary>
public sealed class ImageViewModel : ViewModelBase, IWindowTitle, IDisposable
{
    public const double ZoomStep = 1.25;
    public const double MinZoom = 0.05;
    public const double MaxZoom = 16;

    private readonly string _folder;
    private IReadOnlyList<string> _images = [];
    private string? _path;
    private Bitmap? _bitmap;
    private ImageOrientation _orientation;
    private int _turn;
    private double? _zoom;
    private double _shownZoom = 1;
    private long _bytes;
    private string _problem = "";
    private bool _isLoading, _disposed;
    private int _request;

    /// <param name="showFolder">Otvara fasciklu slike u aplikaciji Fajlovi.</param>
    /// <param name="path">Slika koja se otvara; bez nje prva iz fascikle sa slikama.</param>
    public ImageViewModel(string home, Action<string> showFolder, string? path = null)
    {
        var pictures = System.IO.Path.Combine(home, "Pictures");
        _folder = (path is null ? null : System.IO.Path.GetDirectoryName(path)) ?? (Directory.Exists(pictures) ? pictures : home);
        _images = ImageFiles.InFolder(_folder);
        path ??= _images.Count > 0 ? _images[0] : null;

        Previous = new AsyncRelayCommand(() => StepAsync(-1), () => CanStep);
        Next = new AsyncRelayCommand(() => StepAsync(1), () => CanStep);
        ZoomIn = new RelayCommand(() => Zoom = Math.Min(MaxZoom, ShownZoom * ZoomStep));
        ZoomOut = new RelayCommand(() => Zoom = Math.Max(MinZoom, ShownZoom / ZoomStep));
        Fit = new RelayCommand(() => Zoom = null);
        Actual = new RelayCommand(() => Zoom = 1);
        Rotate = new RelayCommand(() =>
        {
            _turn = (_turn + 90) % 360;
            Raise(nameof(Degrees));
            Raise(nameof(Details));
        });
        ShowFolder = new RelayCommand(() => showFolder(_folder));

        if (path is null) Problem = $"U fascikli {_folder} nema slika. Otvori sliku iz aplikacije Fajlovi.";
        Ready = path is null ? Task.CompletedTask : ShowAsync(path);
    }

    /// <summary>Završeno učitavanje slike; služi testu.</summary>
    public Task Ready { get; private set; }

    public AsyncRelayCommand Previous { get; }
    public AsyncRelayCommand Next { get; }
    public RelayCommand ZoomIn { get; }
    public RelayCommand ZoomOut { get; }
    public RelayCommand Fit { get; }
    public RelayCommand Actual { get; }
    public RelayCommand Rotate { get; }
    public RelayCommand ShowFolder { get; }

    public string? Path => _path;

    public string Name => _path is null ? "Slike" : System.IO.Path.GetFileName(_path);

    public string WindowTitle => Name;

    public Bitmap? Bitmap
    {
        get => _bitmap;
        private set => Set(ref _bitmap, value);
    }

    /// <summary>Okretanje za prikaz (iz fotografije, pa korisnikovo), u smeru kazaljke.</summary>
    public int Degrees => (_orientation.Degrees + _turn) % 360;

    public bool Mirror => _orientation.Mirror;

    /// <summary>Uvećanje (1 = tačka slike na tačku ekrana); null znači "ceo prozor".</summary>
    public double? Zoom
    {
        get => _zoom;
        set => Set(ref _zoom, value);
    }

    /// <summary>Uvećanje kojim se slika trenutno crta (javlja ga pogled).</summary>
    public double ShownZoom
    {
        get => _shownZoom;
        set
        {
            if (Set(ref _shownZoom, value)) Raise(nameof(Details));
        }
    }

    public string Problem
    {
        get => _problem;
        private set
        {
            if (Set(ref _problem, value)) Raise(nameof(HasProblem));
        }
    }

    public bool HasProblem => Problem.Length > 0;

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (Set(ref _isLoading, value)) Raise(nameof(Details));
        }
    }

    public string Details
    {
        get
        {
            if (IsLoading) return "Učitavam...";

            var parts = new List<string>();
            if (Bitmap is { } bitmap)
            {
                var (width, height) = Degrees % 180 == 0 ? (bitmap.PixelSize.Width, bitmap.PixelSize.Height) : (bitmap.PixelSize.Height, bitmap.PixelSize.Width);
                parts.Add($"{width} × {height}");
                parts.Add(FileRow.Size(_bytes));
            }

            var index = IndexOf(_path);
            if (index >= 0) parts.Add($"{index + 1} od {_images.Count}");
            if (Bitmap is not null) parts.Add((ShownZoom * 100).ToString("0", CultureInfo.InvariantCulture) + " %");
            return string.Join(" · ", parts);
        }
    }

    private bool CanStep => _images.Count > 1 || (_images.Count == 1 && _images[0] != _path);

    private int IndexOf(string? path)
    {
        for (var i = 0; i < _images.Count; i++)
            if (_images[i] == path) return i;
        return -1;
    }

    // spisak se čita ponovo: slike su mogle da nestanu ili da stignu nove
    private Task StepAsync(int step)
    {
        var before = IndexOf(_path);
        _images = ImageFiles.InFolder(_folder);
        if (_images.Count == 0) return Task.CompletedTask;

        var index = IndexOf(_path);
        // trenutne više nema: sledeća je ona koja je došla na njeno mesto
        if (index < 0) index = Math.Max(0, before) - (step > 0 ? 1 : 0);
        var next = ((index + step) % _images.Count + _images.Count) % _images.Count;
        return Ready = ShowAsync(_images[next]);
    }

    private async Task ShowAsync(string path)
    {
        var request = ++_request;
        _path = path;
        Problem = "";
        IsLoading = true;
        RaiseImage();

        var (bitmap, orientation, bytes, problem) = await Task.Run(() => Decode(path));
        if (request != _request || _disposed)
        {
            bitmap?.Dispose();   // u međuvremenu je zatražena druga slika
            return;
        }

        var old = Bitmap;
        _orientation = orientation;
        _turn = 0;
        _bytes = bytes;
        Zoom = null;
        Bitmap = bitmap;
        Problem = problem;
        IsLoading = false;
        RaiseImage();
        // stara se oslobađa tek kad se ekran više ne crta sa njom
        if (old is not null) Dispatcher.UIThread.Post(old.Dispose, DispatcherPriority.Background);
    }

    private static (Bitmap?, ImageOrientation, long, string) Decode(string path)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists) return (null, default, 0, "Slika više ne postoji.");
            if (file.Length > ImageFiles.MaxBytes) return (null, default, file.Length, "Slika je prevelika za prikaz.");

            var data = File.ReadAllBytes(path);
            var orientation = ImageFiles.Orientation(data);
            return (new Bitmap(new MemoryStream(data)), orientation, data.Length, "");
        }
        catch (UnauthorizedAccessException)
        {
            return (null, default, 0, "Nemaš dozvolu da otvoriš ovu sliku.");
        }
        catch (Exception)
        {
            // dekoder javlja razne greške za oštećen ili nepoznat sadržaj
            return (null, default, 0, "Ne mogu da prikažem ovu sliku (oštećena je ili nepoznatog formata).");
        }
    }

    private void RaiseImage()
    {
        foreach (var name in new[] { nameof(Path), nameof(Name), nameof(WindowTitle), nameof(Degrees), nameof(Mirror), nameof(Details) })
            Raise(name);
        Previous.RaiseCanExecuteChanged();
        Next.RaiseCanExecuteChanged();
    }

    public void Dispose()
    {
        _disposed = true;
        var old = Bitmap;
        Bitmap = null;
        if (old is not null) Dispatcher.UIThread.Post(old.Dispose, DispatcherPriority.Background);
    }
}
