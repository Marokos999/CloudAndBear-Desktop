using System.Windows.Input;
using Avalonia.Threading;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>
/// Traka gore i dok okruženja levo mogu da se sakriju (uzor ML4W, "autohide"): prozori dobijaju ceo ekran (ostaje samo dok
/// programa dole), a traka i dok se pojave kad miš dođe do gornje odnosno leve ivice i ostaju dok je miš na njima. Pojavljuju
/// se iznad prozora, ne pomeraju ih, pa se radna površina ne menja kad se pojave ili nestanu.
/// </summary>
public sealed partial class DesktopViewModel
{
    private bool _topHover;
    private bool _leftHover;
    private bool _topWant;
    private bool _leftWant;
    private DispatcherTimer? _concealTimer;

    public bool AutoHide
    {
        get => Services.Settings.Current.AutoHide;
        set
        {
            if (value == AutoHide) return;

            Services.Settings.Update(s => s with { AutoHide = value });
            _topHover = _leftHover = _topWant = _leftWant = false;
            Raise(nameof(AutoHide));
            RaiseBars();
        }
    }

    /// <summary>
    /// Filter plave svetlosti: topao providan sloj preko cele slike (i zaključanog ekrana), ispod kursora miša. Pamti se u
    /// podešavanjima; snimak ekrana ga ne sadrži.
    /// </summary>
    public bool NightLight
    {
        get => Services.Settings.Current.NightLight;
        set
        {
            if (value == NightLight) return;

            Services.Settings.Update(s => s with { NightLight = value });
            Raise(nameof(NightLight));
        }
    }

    public ICommand ToggleAutoHideCommand => new RelayCommand(() => AutoHide = !AutoHide);

    /// <summary>Koliko se traka i dok zadrže posle odlaska miša (da ne trepere dok se miš kreće uz ivicu).</summary>
    public TimeSpan ConcealDelay { get; set; } = TimeSpan.FromMilliseconds(400);

    /// <summary>Miš je na gornjoj ivici ili na traci (pogled to javlja: <see cref="HoverEdges"/>).</summary>
    public bool IsTopHover => _topHover;

    public bool IsLeftHover => _leftHover;

    /// <summary>
    /// Pilula okruženja gore je sakrivena. Vidi se dok je miš na gornjoj ivici. Brza podešavanja, kalendar i napajanje izlaze iz
    /// trake dole, koja se ne sakriva, pa pilula zbog njih ne mora da se pojavi.
    /// </summary>
    public bool IsTopConcealed => AutoHide && !_topHover;

    public bool IsLeftConcealed => AutoHide && !_leftHover;

    private void CreateAutoHide()
    {
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OpenFlyout)) Raise(nameof(IsTopConcealed));
        };
        Services.Settings.Changed += () => Dispatcher.UIThread.Post(() =>
        {
            Raise(nameof(AutoHide));
            RaiseBars();
        });
    }

    /// <summary>
    /// Pogled javlja gde je miš: <paramref name="top"/> je u zoni gornje trake, <paramref name="left"/> u zoni levog doka (uz samu
    /// ivicu ili, dok su vidljivi, iznad njih). Pojavljuju se odmah, a nestaju tek posle <see cref="ConcealDelay"/>.
    /// </summary>
    public void HoverEdges(bool top, bool left)
    {
        _topWant = top;
        _leftWant = left;
        if ((top && !_topHover) || (left && !_leftHover))
        {
            _topHover |= top;
            _leftHover |= left;
            RaiseBars();
        }

        if ((_topHover && !top) || (_leftHover && !left)) StartConceal();
    }

    private void StartConceal()
    {
        _concealTimer ??= CreateConcealTimer();
        _concealTimer.Interval = ConcealDelay;
        if (!_concealTimer.IsEnabled) _concealTimer.Start();
    }

    private DispatcherTimer CreateConcealTimer()
    {
        var timer = new DispatcherTimer();
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var top = _topHover && !_topWant;
            var left = _leftHover && !_leftWant;
            if (top) _topHover = false;
            if (left) _leftHover = false;
            if (top || left) RaiseBars();
            if (_secondDockHover && !_secondDockWant)
            {
                _secondDockHover = false;
                RaiseSecondDock();
            }
        };
        return timer;
    }

    // ---- dok okruženja na drugom ekranu ----

    private bool _secondDockHover;
    private bool _secondDockWant;

    /// <summary>Miš je na spoljnoj ivici drugog ekrana ili na njegovom doku.</summary>
    public bool IsSecondDockHover => _secondDockHover;

    /// <summary>
    /// Dok okruženja na drugom ekranu je sakriven. Tamo je uvek iznad prozora i ne zauzima radnu površinu (kao na glavnom
    /// uz sakrivanje): pojavljuje se kad miš dođe do spoljne bočne ivice tog ekrana i ostaje dok je miš na njemu.
    /// </summary>
    public bool IsSecondDockConcealed => !_secondDockHover;

    /// <summary>Pogled javlja da li je miš u zoni doka drugog ekrana; pojavljuje se odmah, nestaje posle <see cref="ConcealDelay"/>.</summary>
    public void HoverSecondDock(bool over)
    {
        _secondDockWant = over;
        if (over && !_secondDockHover)
        {
            _secondDockHover = true;
            RaiseSecondDock();
        }

        if (_secondDockHover && !over) StartConceal();
    }

    private void RaiseSecondDock()
    {
        Raise(nameof(IsSecondDockConcealed));
        Raise(nameof(IsSecondDockHover));
    }

    private void RaiseBars()
    {
        Raise(nameof(IsTopConcealed));
        Raise(nameof(IsLeftConcealed));
        Raise(nameof(IsTopHover));
        Raise(nameof(IsLeftHover));
    }
}
