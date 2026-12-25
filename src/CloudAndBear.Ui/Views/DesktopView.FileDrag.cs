using Avalonia;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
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

    // ---- obrnut smer: program prevlači fajlove, a prima ih naš prozor Fajlovi (kopija u folder koji pokazuje) ----

    private FilesView? _dropOver;

    /// <summary>
    /// Naš prozor Fajlovi ispod pokazivača koji može da primi fajlove koje program upravo prevlači; null kad ga nema,
    /// kad je preko njega nešto drugo, ili kad program ne prevlači fajlove.
    /// </summary>
    internal FilesView? DropTargetAt(Point onDesktop) =>
        _desktop.Services.External.DragHasFiles
        && (this.InputHitTest(onDesktop) as Visual)?.FindAncestorOfType<FilesView>(includeSelf: true)
            is { DataContext: FilesViewModel { AcceptsDrop: true } } view
            ? view
            : null;

    /// <summary>Pokazivač sa fajlovima programa je nad Fajlovima (ili ih je napustio): program to saznaje, a oznaka kaže gde će fajlovi završiti.</summary>
    internal void ClientDragOver(FilesView? files, Point onDesktop)
    {
        if (files != _dropOver)
        {
            _dropOver = files;
            _desktop.Services.External.DragOverDesktop(files is not null);
            FileDragChip.IsVisible = files is not null;
            if (files?.DataContext is FilesViewModel folder) FileDragText.Text = $"Spusti u: {folder.FolderName}";
        }

        if (files is not null) FileDragChip.Margin = new Thickness(onDesktop.X + 14, onDesktop.Y + 14, 0, 0);
    }

    /// <summary>Dugme je pušteno: nad Fajlovima desktop preuzima fajlove od programa i kopira ih u taj folder.</summary>
    internal void ClientDragDrop()
    {
        if (_dropOver?.DataContext is not FilesViewModel files)
        {
            ClientDragCancel();
            return;
        }

        _dropOver = null;
        FileDragChip.IsVisible = false;
        _desktop.Services.External.DropOnDesktop((paths, move) => Dispatcher.UIThread.Post(() => _ = files.ReceiveAsync(paths, move)));
    }

    /// <summary>Prevlačenje programa je prekinuto dok je bilo nad Fajlovima.</summary>
    internal void ClientDragCancel()
    {
        if (_dropOver is null) return;

        _dropOver = null;
        FileDragChip.IsVisible = false;
        _desktop.Services.External.DragOverDesktop(false);
    }
}
