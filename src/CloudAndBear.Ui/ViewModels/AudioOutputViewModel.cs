using System.Windows.Input;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Stavka za izbor izlaza zvuka u prozoru sa klizačima.</summary>
public sealed record AudioOutputViewModel(string Name, bool IsSelected, ICommand SelectCommand);
