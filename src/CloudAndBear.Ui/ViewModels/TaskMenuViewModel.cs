using System.Windows.Input;
using Avalonia;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Stavka menija na traci: radnja, ili prozor koji se može i zatvoriti.</summary>
public sealed record TaskMenuEntry(string Text, ICommand Command, ICommand? Close = null, bool IsActive = false)
{
    public bool HasClose => Close is not null;
}

/// <summary>Meni iznad trake: prozori aplikacije i šta se sa njom može.</summary>
/// <param name="Item">Dugme na traci iznad kog meni stoji.</param>
/// <param name="At">Inače tačka na ekranu (desni klik u pokretaču).</param>
public sealed record TaskMenuViewModel(string Title, IReadOnlyList<TaskMenuEntry> Windows, IReadOnlyList<TaskMenuEntry> Actions,
    TaskbarItemViewModel? Item = null, Point? At = null)
{
    public bool HasWindows => Windows.Count > 0;

    public bool HasActions => Actions.Count > 0;

    public bool HasSeparator => HasWindows && HasActions;
}
