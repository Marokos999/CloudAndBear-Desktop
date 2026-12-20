using System.Windows.Input;
using CloudAndBear.Ui.Services;
using SkiaSharp;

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
    private int _camera = -1, _size = -1;
    private string _problem = "", _message = "";
    private bool _mirror = true, _disposed;
    private volatile CameraFrame? _latest;

    public CameraViewModel(ICameraService service, string home)
    {
        (_service, _home) = (service, home);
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
            _size = -1;
            Start();
        }
    }

    public IReadOnlyList<string> Sizes => _sizeNames = Names(_sizeNames, _sizes.Select(s => s.ToString()));

    public int SelectedSize
    {
        get => _size;
        set
        {
            if (value < 0 || value >= _sizes.Count || value == _size) return;

            _size = value;
            Start();
        }
    }

    /// <summary>Slika kao u ogledalu (samo pregled; sačuvana slika je onakva kakvu vidi kamera).</summary>
    public bool Mirror
    {
        get => _mirror;
        set => Set(ref _mirror, value);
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
        _sizes = _service.Sizes(device);
        CameraSize? wanted = _size >= 0 && _size < _sizes.Count ? _sizes[_size] : null;
        var session = _service.Open(device, wanted, out var problem);
        if (session is null)
        {
            Problem = $"Kamera ne može da se otvori: {(problem.Length > 0 ? problem : "nepoznat razlog")}. Zatvori program koji je koristi, pa pritisni Osveži.";
            RaiseState();
            return;
        }

        _session = session;
        _size = _sizes.ToList().IndexOf(session.Size);
        _controls = session.Controls().Select(c => new CameraControlViewModel(c, session.Set)).ToList();
        session.Frame += frame =>
        {
            if (_session != session) return;

            _latest = frame;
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
        if (_latest is not { } frame)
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

            using var bitmap = new SKBitmap(new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque));
            System.Runtime.InteropServices.Marshal.Copy(frame.Pixels, 0, bitmap.GetPixels(), frame.Pixels.Length);
            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            using (var file = File.Create(path)) data.SaveTo(file);
            Message = $"Sačuvano: Pictures/Kamera/{Path.GetFileName(path)}";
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
