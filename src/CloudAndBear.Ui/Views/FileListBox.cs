using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Spisak fajlova: prima tastaturu kad prozor postane aktivan, i predaje je izabranom redu (strelice i Enter odmah rade).
/// </summary>
public sealed class FileListBox : ListBox, IWindowFocusTarget
{
    public FileListBox() => Focusable = true;   // spisak prima tastaturu i dok nema redova (folder se još čita)

    protected override Type StyleKeyOverride => typeof(ListBox);

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        if (ReferenceEquals(e.Source, this)) FocusSelected();
    }

    // novi spisak (drugi folder, osvežavanje) uklanja redove, pa i onaj koji ima tastaturu: ona mora da ostane u spisku
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        var keep = change.Property == ItemsSourceProperty && IsKeyboardFocusWithin;
        base.OnPropertyChanged(change);
        if (keep) FocusSelected();
    }

    /// <summary>Tastatura na izabrani (ili prvi) red, kad se spisak iscrta; prazan spisak je zadržava sam.</summary>
    public void FocusSelected() => Dispatcher.UIThread.Post(() =>
    {
        if (ItemCount == 0)
        {
            if (!IsFocused) Focus();
            return;
        }

        var index = Math.Max(0, SelectedIndex);
        ScrollIntoView(index);
        UpdateLayout();
        (ContainerFromIndex(index) as Control)?.Focus();
    }, DispatcherPriority.Background);
}
