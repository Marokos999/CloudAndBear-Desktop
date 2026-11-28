using System.ComponentModel;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Sadržaj koji sam daje naslov prozora (ime fajla); javlja promenu kroz PropertyChanged.</summary>
public interface IWindowTitle : INotifyPropertyChanged
{
    string WindowTitle { get; }
}

/// <summary>Sadržaj sa nesačuvanim radom: pre zatvaranja prozora sam pita korisnika.</summary>
public interface ICloseGuard
{
    bool HasUnsavedChanges { get; }

    /// <summary>Ime za poruke ("beleške.txt").</summary>
    string DocumentName { get; }

    /// <summary>True: prozor sme odmah da se zatvori. False: sadržaj je postavio pitanje i javiće se posle odgovora.</summary>
    bool TryClose();
}
