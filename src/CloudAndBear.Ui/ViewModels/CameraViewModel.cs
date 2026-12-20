using System.Windows.Input;
using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Jedno podešavanje slike u programu Kamera: klizač ili prekidač, vrednost ide pravo na kameru.</summary>
public sealed class CameraControlViewModel(CameraControl control, Func<uint, int, bool> set) : ViewModelBase
{
    private int _value = control.Value;

    public uint Id => control.Id;
    public string Name => control.Name;
    public int Minimum => control.Minimum;
    public int Maximum => control.Maximum;
    public int Step => control.Step;
    public int Default => control.Default;
    public bool IsToggle => control.IsToggle;
    public bool IsSlider => !control.IsToggle;

    public double Value
    {
        get => _value;
        set
        {
            var wanted = Math.Clamp((int)Math.Round(value), Minimum, Maximum);
            if (wanted == _value || !set(Id, wanted)) return;

            _value = wanted;
            Raise();
            Raise(nameof(IsOn));
            Raise(nameof(ValueText));
        }
    }

    public bool IsOn
    {
        get => _value != 0;
        set => Value = value ? 1 : 0;
    }

    public string ValueText => _value.ToString();
}

/// <summary>
/// Program Kamera: živa slika, slikanje u <c>Pictures/Kamera</c> i podešavanja (kamera, veličina, ogledalo, svetlina i
/// ostalo što kamera nudi). Kameru u jednom trenutku čita jedan program: dok je ovaj prozor otvoren, pregledač je ne
/// dobija, a zatvaranje prozora je oslobađa.
/// </summary>
public sealed class CameraViewModel : ViewModelBase, IDisposable
{
    private readonly ICameraService _service;
    private readonly string _home;
    private ICameraSession? _session;
    private IReadOnlyList<CameraInfo> _cameras = [];
    private IReadOnlyList<CameraSize> _sizes = [];
    private IReadOnlyList<CameraControlViewModel> _controls = [];
    private int _camera = -1, _size = -1, _liveWidth;
    private IReadOnlyList<int> _enlarged = [];   // širine uvećane žive slike; u spisku stoje ispred veličina kamere
    private string _problem = "", _message = "";
    private bool _mirror = true, _disposed;
    private volatile CameraFrame? _latest, _raw;

    private readonly ISettingsService? _settings;
    private int _sharpen, _photoWidth;
    private bool _denoise;

    /// <param name="settings">Pamti izoštravanje i veličinu fotografije; bez njega važe do zatvaranja prozora.</param>
    public CameraViewModel(ICameraService service, string home, ISettingsService? settings = null)
    {
        (_service, _home, _settings) = (service, home, settings);
        _sharpen = Math.Clamp(settings?.Current.CameraSharpen ?? 40, 0, 100);
        _denoise = settings?.Current.CameraDenoise ?? true;
        _liveWidth = settings?.Current.CameraLiveWidth ?? 0;
        _photoWidth = CameraImage.PhotoWidths.Contains(settings?.Current.CameraPhotoWidth ?? 0) ? settings?.Current.CameraPhotoWidth ?? 0 : 0;
        PhotoCommand = new RelayCommand(() => TakePhoto());
        RefreshCommand = new RelayCommand(Refresh);
        ResetCommand = new RelayCommand(ResetControls);
        Refresh();
    }

    public ICommand PhotoCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ResetCommand { get; }

    /// <summary>Nova slika je u <see cref="Latest"/> (javlja nit kamere; pregled je uzima na svojoj niti).</summary>
    public event Action? FrameArrived;

    public CameraFrame? Latest => _latest;

    public string PhotoFolder => Path.Combine(_home, "Pictures", "Kamera");

    // spisak se menja samo kad se promene imena: nov spisak bi izboru poništio izabranu stavku i otvorio kameru ponovo
    private IReadOnlyList<string> _cameraNames = [], _sizeNames = [];

    private static IReadOnlyList<string> Names(IReadOnlyList<string> known, IEnumerable<string> names)
    {
        var list = names.ToList();
        return list.SequenceEqual(known) ? known : list;
    }

    public IReadOnlyList<string> Cameras => _cameraNames = Names(_cameraNames, _cameras.Select(c => c.Name));

    public bool HasCameraChoice => _cameras.Count > 1;

    public int SelectedCamera
    {
        get => _camera;
        set
        {
            if (value < 0 || value >= _cameras.Count || value == _camera) return;

            _camera = value;
            _size = -1;   // uvećanje ostaje izabrano i za drugu kameru
            Start();
        }
    }

    /// <summary>Veličine žive slike: prvo uvećane (kad kamera sama daje malu sliku), pa one koje daje kamera.</summary>
    public IReadOnlyList<string> Sizes => _sizeNames = Names(_sizeNames, _enlarged.Select(w => $"{EnlargedSize(w)} (uvećano)").Concat(_sizes.Select(s => s.ToString())));

    private CameraSize EnlargedSize(int width) => _sizes.Count == 0 ? default : CameraImage.PhotoSize(_sizes[0].Width, _sizes[0].Height, width);

    public int SelectedSize
    {
        get => _size;
        set
        {
            if (value < 0 || value >= _enlarged.Count + _sizes.Count || value == _size) return;

            _size = value;
            _liveWidth = value < _enlarged.Count ? _enlarged[value] : 0;
            _settings?.Update(s => s with { CameraLiveWidth = _liveWidth });
            Start();
        }
    }

    /// <summary>Slika kao u ogledalu (samo pregled; sačuvana slika je onakva kakvu vidi kamera).</summary>
    public bool Mirror
    {
        get => _mirror;
        set => Set(ref _mirror, value);
    }

    /// <summary>Softversko izoštravanje žive slike i fotografije, 0..100 (važi u ovom programu, ne u pregledaču).</summary>
    public double Sharpen
    {
        get => _sharpen;
        set
        {
            var wanted = Math.Clamp((int)Math.Round(value), 0, 100);
            if (wanted == _sharpen) return;

            _sharpen = wanted;
            _settings?.Update(s => s with { CameraSharpen = wanted });
            Raise();
            Raise(nameof(SharpenText));
            // i mirna slika (kamera stoji) odmah pokazuje novu jačinu
            if (_raw is { } raw)
            {
                _latest = CameraImage.Sharpen(raw, wanted);
                FrameArrived?.Invoke();
            }
        }
    }

    /// <summary>Smanjenje šuma senzora (zrno u slabom svetlu).</summary>
    public bool Denoise
    {
        get => _denoise;
        set
        {
            if (value == _denoise) return;

            _denoise = value;
            _settings?.Update(s => s with { CameraDenoise = value });
            Raise();
        }
    }

    public string SharpenText => _sharpen == 0 ? "isključeno" : $"{_sharpen} %";

    /// <summary>Veličine fotografije: kako daje kamera, ili uvećano do 2K.</summary>
    public IReadOnlyList<string> PhotoSizes { get; } =
        [.. CameraImage.PhotoWidths.Select(w => w == 0 ? "Kao kamera" : w == 2560 ? "2K (2560 px)" : w == 1920 ? "Full HD (1920 px)" : $"HD ({w} px)")];

    public int SelectedPhotoSize
    {
        get => CameraImage.PhotoWidths.ToList().IndexOf(_photoWidth);
        set
        {
            if (value < 0 || value >= CameraImage.PhotoWidths.Count || CameraImage.PhotoWidths[value] == _photoWidth) return;

            _photoWidth = CameraImage.PhotoWidths[value];
            _settings?.Update(s => s with { CameraPhotoWidth = _photoWidth });
            Raise();
        }
    }

    public IReadOnlyList<CameraControlViewModel> Controls => _controls;

    public bool HasControls => _controls.Count > 0;

    public bool IsLive => _session is not null;

    /// <summary>Zašto nema slike (nema kamere, zauzeta, isključena).</summary>
    public string Problem
    {
        get => _problem;
        private set
        {
            if (Set(ref _problem, value)) Raise(nameof(HasProblem));
        }
    }

    public bool HasProblem => _problem.Length > 0;

    /// <summary>Ishod slikanja.</summary>
    public string Message
    {
        get => _message;
        private set => Set(ref _message, value);
    }

    /// <summary>Čita spisak kamera ponovo i otvara izabranu (dugme "Pokušaj ponovo" kad je bila zauzeta).</summary>
    public void Refresh()
    {
        if (_disposed) return;

        var chosen = _camera >= 0 && _camera < _cameras.Count ? _cameras[_camera].Device : null;
        _cameras = _service.List();
        _camera = _cameras.Count == 0 ? -1 : Math.Max(0, _cameras.ToList().FindIndex(c => c.Device == chosen));
        Raise(nameof(Cameras));
        Raise(nameof(HasCameraChoice));
        Start();
    }

    private void Start()
    {
        Stop();
        if (_camera < 0)
        {
            _sizes = [];
            Problem = "Kamera nije nađena. Priključi je, pa pritisni Osveži.";
            RaiseState();
            return;
        }

        var device = _cameras[_camera].Device;
        _sizes = _service.Sizes(device);   // od najveće
        _enlarged = CameraImage.LiveWidths(_sizes.Count > 0 ? _sizes[0].Width : 0);
        if (!_enlarged.Contains(_liveWidth)) _liveWidth = 0;
        var native = _size - _enlarged.Count;
        // uvećana slika se pravi od najveće koju kamera daje
        CameraSize? wanted = _liveWidth > 0 && _sizes.Count > 0 ? _sizes[0] : native >= 0 && native < _sizes.Count ? _sizes[native] : null;
        var session = _service.Open(device, wanted, out var problem);
        if (session is null)
        {
            Problem = $"Kamera ne može da se otvori: {(problem.Length > 0 ? problem : "nepoznat razlog")}. Zatvori program koji je koristi, pa pritisni Osveži.";
            RaiseState();
            return;
        }

        _session = session;
        var live = _liveWidth;
        _size = live > 0 ? _enlarged.ToList().IndexOf(live) : _sizes.ToList().IndexOf(session.Size) is >= 0 and var found ? _enlarged.Count + found : -1;
        _controls = session.Controls().Select(c => new CameraControlViewModel(c, session.Set)).ToList();
        session.Frame += frame =>
        {
            if (_session != session) return;

            // nit kamere: šum se smanjuje prema prethodnoj očišćenoj slici, pa se slika izoštrava
            var clean = _denoise ? CameraImage.Denoise(_raw, frame) : frame;
            _raw = clean;
            _latest = CameraImage.Enlarge(CameraImage.Sharpen(clean, _sharpen), live);
            FrameArrived?.Invoke();
        };
        session.Stopped += reason => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_session != session) return;

            Stop();
            Problem = $"Slika je stala: {reason}. Pritisni Osveži.";
            RaiseState();
        });
        Problem = "";
        RaiseState();
    }

    private void Stop()
    {
        var session = _session;
        _session = null;
        _latest = null;
        _raw = null;
        _controls = [];
        session?.Dispose();
    }

    private void RaiseState()
    {
        Raise(nameof(SelectedCamera));
        Raise(nameof(Sizes));
        Raise(nameof(SelectedSize));
        Raise(nameof(Controls));
        Raise(nameof(HasControls));
        Raise(nameof(IsLive));
        FrameArrived?.Invoke();
    }

    private void ResetControls()
    {
        foreach (var control in _controls) control.Value = control.Default;
    }

    /// <summary>Čuva trenutnu sliku kao PNG u <see cref="PhotoFolder"/>; vraća putanju ili null.</summary>
    public string? TakePhoto()
    {
        if (_raw is not { } frame)
        {
            Message = "Nema slike za snimanje.";
            return null;
        }

        try
        {
            Directory.CreateDirectory(PhotoFolder);
            var name = $"Kamera-{DateTime.Now:yyyy-MM-dd-HH-mm-ss}";
            var path = Path.Combine(PhotoFolder, name + ".png");
            for (var i = 2; File.Exists(path); i++) path = Path.Combine(PhotoFolder, $"{name}-{i}.png");

            File.WriteAllBytes(path, CameraImage.Png(frame, _photoWidth, _sharpen));
            var size = CameraImage.PhotoSize(frame.Width, frame.Height, _photoWidth);
            Message = $"Sačuvano: Pictures/Kamera/{Path.GetFileName(path)} ({size})";
            return path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Message = $"Slika nije sačuvana: {e.Message}";
            return null;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
    }
}
