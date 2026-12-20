using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.VisualTree;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Meniji spoljnih programa iznad svih prozora (smeju da izađu iz svog prozora). Miša prima samo na menijima; ostalo
/// prolazi ispod. Tastatura ostaje na sadržaju prozora.
/// </summary>
public sealed class ClientPopupLayer : Control, ICustomHitTest
{
    private sealed class Owner(ClientSurfaceControl surface)
    {
        public ClientSurfaceControl Surface { get; } = surface;
        public ClientBitmaps Bitmaps { get; } = new(popups: true);
        public List<ClientBitmaps.Piece> Pieces { get; set; } = [];
    }

    private readonly List<Owner> _owners = [];
    private readonly ClientPointer _pointer = new();
    private Owner? _hovered;

    internal void Add(ClientSurfaceControl surface)
    {
        if (_owners.All(o => o.Surface != surface)) _owners.Add(new Owner(surface));
    }

    /// <summary>Sadržaj spoljnog prozora ispod tačke (u merama desktopa); od više njih onaj čiji je prozor najgornji.</summary>
    internal ClientSurfaceControl? SurfaceAt(Point onDesktop, Visual desktop, Func<ClientSurfaceControl, int> order) =>
        _owners.Select(o => o.Surface)
            .Where(s => s.IsEffectivelyVisible && s.TranslatePoint(default, desktop) is { } corner && new Rect(corner, s.Bounds.Size).Contains(onDesktop))
            .MaxBy(order);

    internal void Remove(ClientSurfaceControl surface)
    {
        foreach (var owner in _owners.Where(o => o.Surface == surface).ToList())
        {
            owner.Bitmaps.Dispose();
            _owners.Remove(owner);
            if (_hovered == owner) _hovered = null;
        }

        InvalidateVisual();
    }

    internal void Refresh(ClientSurfaceControl surface)
    {
        if (_owners.FirstOrDefault(o => o.Surface == surface) is not { Surface.Model: { } model } owner) return;

        var had = owner.Pieces.Count;
        owner.Pieces = owner.Bitmaps.Update(model.Window);
        if (had > 0 || owner.Pieces.Count > 0) InvalidateVisual();
    }

    internal void Invalidate()
    {
        if (_owners.Any(o => o.Pieces.Count > 0)) InvalidateVisual();
    }

    /// <summary>Broj menija na ekranu; za proveru.</summary>
    public int Count => _owners.Sum(o => o.Pieces.Count);

    /// <summary>Klik van programa: meniji se zatvaraju.</summary>
    internal void DismissAll()
    {
        foreach (var owner in _owners)
            if (owner.Pieces.Count > 0)
                owner.Surface.Model?.Window.DismissPopups();
    }

    // od najgornjeg prozora ka donjem
    private IEnumerable<(Owner Owner, Point Origin)> Visible() =>
        _owners.Where(o => o.Pieces.Count > 0 && o.Surface.IsEffectivelyVisible)
            .Select(o => (Owner: o, Z: (o.Surface.FindAncestorOfType<WindowFrame>()?.DataContext as WindowViewModel)?.ZIndex ?? 0,
                Origin: o.Surface.TranslatePoint(default, this)))
            .Where(o => o.Origin is not null)
            .OrderByDescending(o => o.Z)
            .Select(o => (o.Owner, o.Origin!.Value));

    private (Owner Owner, Point Origin)? At(Point point)
    {
        foreach (var (owner, origin) in Visible())
            if (owner.Pieces.Any(p => p.Target.Translate(origin).Contains(point)))
                return (owner, origin);
        return null;
    }

    public bool HitTest(Point point) => At(point) is not null;

    public override void Render(DrawingContext context)
    {
        foreach (var (owner, origin) in Visible().Reverse())
        foreach (var piece in owner.Pieces)
            piece.Draw(context, piece.Target.Translate(origin));
    }

    // ---------- miš ----------

    // prozor kome idu događaji (dok je dugme pritisnuto isti) i tačka od ugla njegovog sadržaja
    private (Owner Owner, Point At)? Target(PointerEventArgs e)
    {
        var point = e.GetPosition(this);
        var owner = _pointer.Pressed ? _hovered : At(point)?.Owner;
        if (owner is null || owner.Surface.TranslatePoint(default, this) is not { } origin) return null;

        _hovered = owner;
        return (owner, point - origin);
    }

    private void ShowCursor(Owner owner)
    {
        if (owner.Surface.Model is { } model) this.FindAncestorOfType<DesktopView>()?.ShowCursor(this, model.Window.Cursor);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Target(e) is not var (owner, at) || owner.Surface.Model is not { } model) return;

        model.Window.PointerMove(at.X, at.Y);
        ShowCursor(owner);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_pointer.Pressed) return;

        _hovered?.Surface.Model?.Window.PointerLeave();
        _hovered = null;
        this.FindAncestorOfType<DesktopView>()?.ClearCursor(this);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (ClientPointer.ButtonOf(e.GetCurrentPoint(this).Properties.PointerUpdateKind) is not { } button
            || Target(e) is not var (owner, at) || owner.Surface.Model is not { } model) return;

        _pointer.Press(model.Window, button, at);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (ClientPointer.ButtonOf(e.GetCurrentPoint(this).Properties.PointerUpdateKind) is not { } button
            || Target(e) is not var (owner, at) || owner.Surface.Model is not { } model || !_pointer.Release(model.Window, button, at)) return;

        if (!_pointer.Pressed) e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pointer.ReleaseAll(_hovered?.Surface.Model?.Window);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Target(e) is not var (owner, at) || owner.Surface.Model is not { } model) return;

        model.Window.PointerMove(at.X, at.Y);
        model.Window.PointerScroll(0 - e.Delta.X, 0 - e.Delta.Y);
        e.Handled = true;
    }
}
