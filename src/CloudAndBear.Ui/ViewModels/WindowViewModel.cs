using System.Windows.Input;
using Avalonia;
using Avalonia.Media.Imaging;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Jedan prozor na desktopu: položaj, veličina i stanje.</summary>
public sealed class WindowViewModel : ViewModelBase
{
    public const double TitleBarHeight = 36;

    /// <summary>Koliko je prozor veći od svog sadržaja (ivica i naslovna traka).</summary>
    public const double ChromeWidth = 2;

    public const double ChromeHeight = TitleBarHeight + 2;
    public const double MinWidth = 320;
    public const double MinHeight = 180;

    private readonly DesktopViewModel _desktop;
    private double _x;
    private double _y;
    private double _width;
    private double _height;
    private bool _isMaximized;
    private bool _isFullscreen;
    private bool _isMinimized;
    private bool _isActive;
    private int _zIndex;

    public WindowViewModel(DesktopViewModel desktop, AppInfo app, double x, double y)
    {
        _desktop = desktop;
        App = app;
        Content = app.CreateContent();
        _x = x;
        _y = y;
        _width = app.Width;
        _height = app.Height;
        Image = IconImages.Load(app.IconFile, 48);

        ActivateCommand = new RelayCommand(() => desktop.Activate(this));
        MinimizeCommand = new RelayCommand(() => desktop.Minimize(this));
        ToggleMaximizeCommand = new RelayCommand(() => IsMaximized = !IsMaximized);
        CloseCommand = new RelayCommand(() => desktop.Close(this));

        // aplikacija može sama da zatraži zatvaranje (terminal kad ljuska završi)
        if (Content is IClosableContent closable) closable.CloseRequested += () => desktop.Close(this);

        // dugmad i traka spoljnog programa: uvećaj, umanji, prevlačenje
        if (Content is ClientWindowViewModel client)
        {
            client.MaximizeRequested += maximized => IsMaximized = maximized;
            client.MinimizeRequested += () => desktop.Minimize(this);
            client.FullscreenRequested += fullscreen => IsFullscreen = fullscreen;
            IsFullscreen = client.Window.WantsFullscreen;   // zatraženo pre prve slike
            client.Dragged += (dx, dy) => MoveBy(dx, dy);
            // dok je ekran prekriven program ne sme da uzme tastaturu
            client.ActivateRequested += () =>
            {
                if (!desktop.IsCovered) desktop.Activate(this);
            };
        }

        // naslov po sadržaju (ime fajla u uređivaču)
        if (Content is IWindowTitle titled)
            titled.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(IWindowTitle.WindowTitle)) Raise(nameof(Title));
            };
    }

    public AppInfo App { get; }
    public string Title => (Content as IWindowTitle)?.WindowTitle ?? App.Title;
    public string IconData => App.IconData;

    /// <summary>Ikona instaliranog programa (traka); bez nje se crta <see cref="IconData"/>.</summary>
    public Bitmap? Image { get; }

    public bool HasImage => Image is not null;

    public object Content { get; }

    public ICommand ActivateCommand { get; }

    /// <summary>Miš je iznad prozora: dok su prozori složeni, postaje aktivan (vidi <see cref="DesktopViewModel.FocusByPointer"/>).</summary>
    public void FollowPointer() => _desktop.FocusByPointer(this);

    public ICommand MinimizeCommand { get; }
    public ICommand ToggleMaximizeCommand { get; }
    public ICommand CloseCommand { get; }

    // stvarni položaj: maksimizovan prozor prati radnu površinu ekrana na kom je, a preko celog ekrana ceo ekran
    public double Left => Filled?.X ?? _x;
    public double Top => Filled?.Y ?? _y;
    public double Width => Filled?.Width ?? _width;
    public double Height => Filled?.Height ?? _height;

    private Rect? Filled => IsFullscreen ? _desktop.ScreenAreaAt(Center) : IsMaximized ? Screen : null;

    /// <summary>Radna površina ekrana na kom je prozor (po njegovoj sredini).</summary>
    private Rect Screen => _desktop.WorkAreaAt(Center);

    internal Point Center => new(_x + _width / 2, _y + _height / 2);

    public bool IsMaximized
    {
        get => _isMaximized;
        set
        {
            if (!Set(ref _isMaximized, value)) return;
            Raise(nameof(MaximizeIconData));
            Raise(nameof(CanResize));
            RefreshBounds();
            (Content as ClientWindowViewModel)?.Window.SetMaximized(value);
        }
    }

    /// <summary>Preko celog ekrana, bez okvira i preko trake (video, prezentacija); to traži sam program.</summary>
    public bool IsFullscreen
    {
        get => _isFullscreen;
        set
        {
            if (!Set(ref _isFullscreen, value)) return;

            Raise(nameof(HasTitleBar));
            Raise(nameof(CanResize));
            RefreshBounds();
            // program dobija stanje i veličinu zajedno, pre nego što raspored javi novu veličinu
            var (width, height) = ContentSize;
            (Content as ClientWindowViewModel)?.Window.SetFullscreen(value, width, height);
        }
    }

    /// <summary>
    /// Naslovnu traku imaju naše aplikacije; tuđi programi je crtaju sami (sa dugmadima za prozor), pa im desktop daje
    /// samo ivice za promenu veličine. Nema je ni preko celog ekrana.
    /// </summary>
    public bool HasTitleBar => !IsFullscreen && Content is not ClientWindowViewModel;

    // koliko od prozora ostaje sadržaju posle naslovne trake i ivice
    private (int Width, int Height) ContentSize
    {
        get
        {
            var (aside, above) = IsFullscreen ? (0, 0)
                : IsMaximized ? (0, HasTitleBar ? TitleBarHeight : 0)
                : (ChromeWidth, HasTitleBar ? ChromeHeight : ChromeWidth);
            return ((int)Math.Round(Width - aside), (int)Math.Round(Height - above));
        }
    }

    /// <summary>Pomeranje i promena veličine rade samo na običnom prozoru.</summary>
    public bool CanResize => !IsMaximized && !IsFullscreen;

    public bool IsMinimized
    {
        get => _isMinimized;
        internal set
        {
            if (!Set(ref _isMinimized, value)) return;
            Raise(nameof(IsOnDesktop));
        }
    }

    public bool IsActive
    {
        get => _isActive;
        internal set => Set(ref _isActive, value);
    }

    public int ZIndex
    {
        get => _zIndex;
        internal set => Set(ref _zIndex, value);
    }

    public bool IsOnDesktop => !IsMinimized && !IsElsewhere;

    /// <summary>Okruženje (ključ iz doka) u kom je prozor otvoren.</summary>
    public string Environment { get; internal set; } = "";

    /// <summary>Prozor je u drugom okruženju od izabranog: ne vidi se dok se ne pređe u njegovo.</summary>
    public bool IsElsewhere
    {
        get => _isElsewhere;
        internal set
        {
            if (Set(ref _isElsewhere, value)) Raise(nameof(IsOnDesktop));
        }
    }

    private bool _isElsewhere;

    public string MaximizeIconData => IsMaximized ? Icons.Restore : Icons.Maximize;

    /// <summary>Pogled sluša ovo i prebacuje tastaturu u sadržaj prozora.</summary>
    public event Action? FocusRequested;

    internal void RequestFocus() => FocusRequested?.Invoke();

    /// <summary>Pomeranje tastaturom: relativno od trenutnog položaja.</summary>
    public void MoveBy(double dx, double dy) => MoveTo(_x + dx, _y + dy);

    /// <summary>Promena veličine tastaturom: donja desna ivica se pomera.</summary>
    public void ResizeBy(double dw, double dh) => Resize("SE", _x, _y, _width, _height, dw, dh);

    public void MoveTo(double x, double y)
    {
        if (!CanResize) return;

        // naslovna traka uvek ostaje dohvatljiva: vodoravno preko svih ekrana, uspravno na ekranu pod njom
        var areas = _desktop.WorkAreas;
        var minX = areas.Min(a => a.Left) + 80 - _width;
        _x = Math.Clamp(x, minX, Math.Max(minX, areas.Max(a => a.Right) - 80));
        var screen = _desktop.WorkAreaAt(new Point(_x + _width / 2, y));
        _y = Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - TitleBarHeight));
        RefreshBounds();
    }

    /// <summary>Prozor prelazi sa jednog ekrana na drugi: isti položaj u odnosu na ekran, a veličina najviše koliko novi ekran ima.</summary>
    internal void MoveToArea(Rect from, Rect to)
    {
        static double Share(double position, double start, double room) => room > 0 ? Math.Clamp((position - start) / room, 0, 1) : 0;

        var across = Share(_x, from.X, from.Width - _width);
        var down = Share(_y, from.Y, from.Height - _height);
        _width = Math.Max(MinWidth, Math.Min(_width, to.Width));
        _height = Math.Max(MinHeight, Math.Min(_height, to.Height));
        _x = to.X + across * Math.Max(0, to.Width - _width);
        _y = to.Y + down * Math.Max(0, to.Height - _height);
        RefreshBounds();   // maksimizovan i prozor preko celog ekrana prate ekran na kom im je sredina
    }

    /// <summary>Mesto i veličina iz slaganja prozora (ne manje od najmanje veličine prozora).</summary>
    internal void Place(Rect area)
    {
        _x = area.X;
        _y = area.Y;
        _width = Math.Max(MinWidth, area.Width);
        _height = Math.Max(MinHeight, area.Height);
        RefreshBounds();
    }

    /// <summary>Raspored ekrana se promenio, a prozor ostaje na svom: pomera se zajedno sa njim.</summary>
    internal void Shift(Vector by)
    {
        _x += by.X;
        _y += by.Y;
        RefreshBounds();
    }

    /// <summary>Ekran sa prozorom je nestao: prozor se ceo (koliko staje) prebacuje na dati, na isto mesto.</summary>
    internal void MoveToScreen(Rect from, Rect to)
    {
        _x = to.X + Math.Clamp(_x - from.X, 0, Math.Max(0, to.Width - _width));
        _y = to.Y + Math.Clamp(_y - from.Y, 0, Math.Max(0, to.Height - _height));
        RefreshBounds();
    }

    /// <summary>Da li je prozor (po sredini) na datoj površini.</summary>
    internal bool IsOn(Rect area) => area.Contains(Center);

    /// <summary>Promena veličine sa ivice ili ugla ("N", "SE", ...), računa se od početnih mera.</summary>
    public void Resize(string edge, double startX, double startY, double startWidth, double startHeight, double dx, double dy)
    {
        if (!CanResize) return;

        double x = startX, y = startY, w = startWidth, h = startHeight;

        if (edge.Contains('E')) w = Math.Max(MinWidth, startWidth + dx);
        if (edge.Contains('S')) h = Math.Max(MinHeight, startHeight + dy);

        if (edge.Contains('W'))
        {
            var right = startX + startWidth;
            x = Math.Min(startX + dx, right - MinWidth);
            w = right - x;
        }

        if (edge.Contains('N'))
        {
            var bottom = startY + startHeight;
            y = Math.Clamp(startY + dy, 0, bottom - MinHeight);
            h = bottom - y;
        }

        _x = x;
        _y = y;
        _width = w;
        _height = h;
        RefreshBounds();
    }

    internal void RefreshBounds()
    {
        Raise(nameof(Left));
        Raise(nameof(Top));
        Raise(nameof(Width));
        Raise(nameof(Height));
    }
}
