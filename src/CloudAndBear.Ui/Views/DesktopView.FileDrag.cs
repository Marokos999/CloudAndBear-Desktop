using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Mesto u našim Fajlovima na koje se fajlovi spuštaju: prozor i folder. Folder je red foldera (ili mesto u bočnoj traci)
/// pod pokazivačem, inače folder koji prozor pokazuje.
/// </summary>
internal sealed record FileDropTarget(FilesView View, FilesViewModel Files, string Folder, bool IsTrash = false)
{
    /// <summary>Ime foldera za oznaku uz pokazivač.</summary>
    public string Name => Path.GetFileName(Folder) is { Length: > 0 } name ? name : Folder;
}

// Prevlačenje fajlova. Tri smera: iz naših Fajlova na prozor tuđeg programa (desktop je izvor, program dobija spisak
// adresa), iz programa u naše Fajlove (desktop je odredište) i unutar Fajlova (na folder u spisku ili u drugi prozor
// Fajlova; tu program ne učestvuje). Oznaka uz pokazivač kaže šta se prevlači i gde će završiti.
public partial class DesktopView
{
    private ClientSurfaceControl? _fileDragOver;
    private FileDropTarget? _fileDropOver;
    private IReadOnlyList<string> _fileDragPaths = [];
    private string _fileDragLabel = "";
    private bool _fileDragCopy;

    /// <summary>Fajl iz Fajlova se upravo prevlači.</summary>
    internal bool IsFileDragging { get; private set; }

    internal void BeginFileDrag(IReadOnlyList<string> paths, string label, Point onDesktop)
    {
        if (IsFileDragging || paths.Count == 0) return;

        IsFileDragging = true;
        _fileDragOver = null;
        _fileDropOver = null;
        _fileDragPaths = paths;
        _fileDragLabel = label;
        _fileDragCopy = false;
        _desktop.Services.External.BeginFileDrag(paths, dropped => Dispatcher.UIThread.Post(() =>
        {
            if (dropped) _desktop.Notify($"Program je preuzeo: {label}");
        }));
        FileDragText.Text = label;
        FileDragChip.IsVisible = true;
        MoveFileDrag(onDesktop);
    }

    /// <summary>
    /// Pokazivač se pomerio. Nad folderom u Fajlovima (red foldera, mesto u bočnoj traci, drugi prozor Fajlova) fajlovi
    /// će se tu premestiti, a uz Ctrl kopirati; inače prozor programa ispod pokazivača dobija prevlačenje.
    /// </summary>
    internal void MoveFileDrag(Point onDesktop, bool copy = false)
    {
        if (!IsFileDragging) return;

        FileDragChip.Margin = new Thickness(onDesktop.X + 14, onDesktop.Y + 14, 0, 0);
        var drop = FilesTargetAt(onDesktop) is { } folder && FilesViewModel.CanDropInto(_fileDragPaths, folder.Folder) ? folder : null;
        if (drop != _fileDropOver || copy != _fileDragCopy)
        {
            _fileDropOver = drop;
            _fileDragCopy = copy;
            FileDragText.Text = drop is null ? _fileDragLabel
                : drop.IsTrash ? $"U korpu: {_fileDragLabel}"
                : $"{(copy ? "Kopiraj" : "Premesti")} u {drop.Name}: {_fileDragLabel}";
        }

        var target = drop is not null
            ? null
            : Popups.SurfaceAt(onDesktop, this, surface => _desktop.Windows.FirstOrDefault(w => ReferenceEquals(w.Content, surface.Model))?.ZIndex ?? -1);
        if (target != _fileDragOver)
        {
            _fileDragOver?.Model?.Window.PointerLeave();
            _fileDragOver = target;
        }

        if (target?.Model is { } over && this.TranslatePoint(onDesktop, target) is { } at) over.Window.PointerMove(at.X, at.Y);
    }

    /// <summary>
    /// Dugme je pušteno (ili je prevlačenje prekinuto): nad folderom u Fajlovima fajlovi se premeštaju ili kopiraju tu,
    /// nad prozorom programa se spuštaju njemu, inače ništa.
    /// </summary>
    internal void EndFileDrag(bool cancel = false)
    {
        if (!IsFileDragging) return;

        IsFileDragging = false;
        FileDragChip.IsVisible = false;
        var drop = cancel ? null : _fileDropOver;
        _desktop.Services.External.EndDrag(drop: !cancel && drop is null && _fileDragOver is not null);
        if (drop is { IsTrash: true }) _ = drop.Files.TrashPathsAsync(_fileDragPaths);
        else if (drop is not null) _ = drop.Files.ReceiveAsync(_fileDragPaths, move: !_fileDragCopy, drop.Folder);
        _fileDragOver = null;
        _fileDropOver = null;
        _fileDragPaths = [];
    }

    /// <summary>
    /// Folder u našim Fajlovima ispod pokazivača; null kad tu nije prozor Fajlova (ili je preko njega nešto drugo), kad
    /// prozor ne prima (prikazana korpa, folder koji se ne čita). Korpa u bočnoj traci je odredište sa oznakom IsTrash.
    /// </summary>
    private FileDropTarget? FilesTargetAt(Point onDesktop)
    {
        if (this.InputHitTest(onDesktop) is not Visual hit
            || hit.FindAncestorOfType<FilesView>(includeSelf: true) is not { DataContext: FilesViewModel { AcceptsDrop: true } files } view) return null;

        return hit.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext switch
        {
            FileRow { IsDirectory: true } row => new FileDropTarget(view, files, row.Entry.FullPath),
            // korpa u bočnoj traci: red prevučen na nju ide u korpu (fajlovi iz programa ne, vidi DropTargetAt)
            Place place => new FileDropTarget(view, files, place.Path, files.IsTrashPath(place.Path)),
            _ => new FileDropTarget(view, files, files.Path),
        };
    }

    // ---- program prevlači fajlove, a prima ih naš prozor Fajlovi (kopija u folder pod pokazivačem) ----

    private FileDropTarget? _dropOver;

    /// <summary>Folder u našim Fajlovima koji može da primi fajlove koje program upravo prevlači; null kad program ne prevlači fajlove.</summary>
    internal FileDropTarget? DropTargetAt(Point onDesktop) =>
        _desktop.Services.External.DragHasFiles && FilesTargetAt(onDesktop) is { IsTrash: false } target ? target : null;

    /// <summary>Pokazivač sa fajlovima programa je nad Fajlovima (ili ih je napustio): program to saznaje, a oznaka kaže gde će fajlovi završiti.</summary>
    internal void ClientDragOver(FileDropTarget? target, Point onDesktop)
    {
        if (target != _dropOver)
        {
            if ((target is null) != (_dropOver is null)) _desktop.Services.External.DragOverDesktop(target is not null);
            _dropOver = target;
            FileDragChip.IsVisible = target is not null;
            if (target is not null) FileDragText.Text = $"Spusti u: {target.Name}";
        }

        if (target is not null) FileDragChip.Margin = new Thickness(onDesktop.X + 14, onDesktop.Y + 14, 0, 0);
    }

    /// <summary>Dugme je pušteno: nad Fajlovima desktop preuzima fajlove od programa i kopira ih u taj folder.</summary>
    internal void ClientDragDrop()
    {
        if (_dropOver is not { } target)
        {
            ClientDragCancel();
            return;
        }

        _dropOver = null;
        FileDragChip.IsVisible = false;
        _desktop.Services.External.DropOnDesktop((paths, move) => Dispatcher.UIThread.Post(() => _ = target.Files.ReceiveAsync(paths, move, target.Folder)));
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
