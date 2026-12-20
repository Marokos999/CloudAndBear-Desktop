using Avalonia;
using Avalonia.Threading;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

// Prevlačenje fajla iz naših Fajlova na prozor tuđeg programa (npr. u pregledač): desktop je izvor, a program ispod
// pokazivača dobija spisak adresa fajlova. Oznaka sa imenom prati pokazivač dok prevlačenje traje.
public partial class DesktopView
{
    private ClientSurfaceControl? _fileDragOver;

    /// <summary>Fajl iz Fajlova se upravo prevlači.</summary>
    internal bool IsFileDragging { get; private set; }

    internal void BeginFileDrag(IReadOnlyList<string> paths, string label, Point onDesktop)
    {
        if (IsFileDragging || paths.Count == 0) return;

        IsFileDragging = true;
        _fileDragOver = null;
        _desktop.Services.External.BeginFileDrag(paths, dropped => Dispatcher.UIThread.Post(() =>
        {
            if (dropped) _desktop.Notify($"Program je preuzeo: {label}");
        }));
        FileDragText.Text = label;
        FileDragChip.IsVisible = true;
        MoveFileDrag(onDesktop);
    }

    /// <summary>Pokazivač se pomerio: prozor programa ispod njega dobija prevlačenje (ostali ga gube).</summary>
    internal void MoveFileDrag(Point onDesktop)
    {
        if (!IsFileDragging) return;

        FileDragChip.Margin = new Thickness(onDesktop.X + 14, onDesktop.Y + 14, 0, 0);
        var target = Popups.SurfaceAt(onDesktop, this, surface => _desktop.Windows.FirstOrDefault(w => ReferenceEquals(w.Content, surface.Model))?.ZIndex ?? -1);
        if (target != _fileDragOver)
        {
            _fileDragOver?.Model?.Window.PointerLeave();
            _fileDragOver = target;
        }

        if (target?.Model is { } over && this.TranslatePoint(onDesktop, target) is { } at) over.Window.PointerMove(at.X, at.Y);
    }

    /// <summary>Dugme je pušteno (ili je prevlačenje prekinuto): nad prozorom programa fajl se spušta, inače ništa.</summary>
    internal void EndFileDrag(bool cancel = false)
    {
        if (!IsFileDragging) return;

        IsFileDragging = false;
        FileDragChip.IsVisible = false;
        _desktop.Services.External.EndDrag(drop: !cancel && _fileDragOver is not null);
        _fileDragOver = null;
    }
}
