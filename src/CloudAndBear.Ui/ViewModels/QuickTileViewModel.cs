using System.Windows.Input;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Pločica u brzim podešavanjima: klik uključuje ili isključuje, a strelica otvara aplikaciju.</summary>
public sealed class QuickTileViewModel : ViewModelBase
{
    private string _title;
    private string _detail = "";
    private string _iconData;
    private bool _isOn;
    private bool _isVisible = true;

    public QuickTileViewModel(string key, string title, string iconData, Action toggle, Action? open = null)
    {
        Key = key;
        _title = title;
        _iconData = iconData;
        Command = new RelayCommand(toggle);
        OpenCommand = open is null ? null : new RelayCommand(open);
    }

    /// <summary>Stalna oznaka pločice (naslov se menja: "Wi-Fi" ili "Mreža").</summary>
    public string Key { get; }

    public string Title
    {
        get => _title;
        set => Set(ref _title, value);
    }

    /// <summary>Oblačić: šta je sada.</summary>
    public string Detail
    {
        get => _detail;
        set => Set(ref _detail, value);
    }

    public string IconData
    {
        get => _iconData;
        set => Set(ref _iconData, value);
    }

    public bool IsOn
    {
        get => _isOn;
        set => Set(ref _isOn, value);
    }

    public bool IsVisible
    {
        get => _isVisible;
        set => Set(ref _isVisible, value);
    }

    public ICommand Command { get; }

    public ICommand? OpenCommand { get; }

    public bool CanOpen => OpenCommand is not null;
}
