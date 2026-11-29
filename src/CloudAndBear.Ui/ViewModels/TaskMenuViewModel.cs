using System.Windows.Input;
using Avalonia;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Stavka menija: radnja, ili prozor koji se može i zatvoriti.</summary>
/// <param name="StartsGroup">Iznad stavke stoji crta.</param>
public sealed record TaskMenuEntry(string Text, ICommand Command, ICommand? Close = null, bool IsActive = false,
    bool StartsGroup = false)
{
    public bool HasClose => Close is not null;
}

/// <summary>Meni iznad trake (prozori aplikacije i šta se sa njom može), ili na desni klik.</summary>
/// <param name="Item">Dugme na traci iznad kog meni stoji.</param>
/// <param name="At">Inače tačka na ekranu (desni klik).</param>
/// <param name="AtPointer">Meni na desni klik, kao u Windows-u: od miša nadole i udesno, a uz ivicu na drugu stranu.</param>
public sealed record TaskMenuViewModel(string Title, IReadOnlyList<TaskMenuEntry> Windows, IReadOnlyList<TaskMenuEntry> Actions,
    TaskbarItemViewModel? Item = null, Point? At = null, bool AtPointer = false)
{
    public bool HasTitle => Title.Length > 0;

    public bool HasWindows => Windows.Count > 0;

    public bool HasActions => Actions.Count > 0;

    public bool HasSeparator => HasWindows && HasActions;
}
