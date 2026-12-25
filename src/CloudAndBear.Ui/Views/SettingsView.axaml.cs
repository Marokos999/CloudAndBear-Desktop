using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using CloudAndBear.Ui.Services;
using CloudAndBear.Ui.ViewModels;

namespace CloudAndBear.Ui.Views;

/// <summary>Strana Podešavanja u bočnoj traci: naslov kartice, ikona i sav njen tekst (za pretragu).</summary>
public sealed record SettingsPage(string Title, Avalonia.Media.Geometry Icon, Border Card, string Text);

public partial class SettingsView : UserControl
{
    /// <summary>
    /// Jedna strana odjednom, sa bočnom trakom (kao Podešavanja sistema u KDE-u). Provere koje pregledaju sve kartice
    /// zajedno ga isključuju: tada su sve kartice jedna ispod druge, bez bočne trake.
    /// </summary>
    public static bool OnePage { get; set; } = true;

    private List<SettingsPage> _pages = [];

    public SettingsView()
    {
        InitializeComponent();
        InitPages();

        // strana tražena spolja (pretraga u meniju): odmah, ili čim je pogled dobio model
        void ShowRequested()
        {
            if (DataContext is SettingsViewModel { RequestedPage: { } page }) OpenPage(page);
        }

        DataContextChanged += (_, _) =>
        {
            if (DataContext is not SettingsViewModel model) return;

            model.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(SettingsViewModel.RequestedPage)) ShowRequested();
            };
            ShowRequested();
        };

        // provera miša i tastature: sve što stigne se ispiše i tu ostaje
        InputArea.PointerPressed += (_, e) =>
        {
            Report(e.GetCurrentPoint(InputArea).Properties.PointerUpdateKind switch
            {
                PointerUpdateKind.LeftButtonPressed => "Miš: levi taster",
                PointerUpdateKind.RightButtonPressed => "Miš: desni taster",
                PointerUpdateKind.MiddleButtonPressed => "Miš: srednji taster (točkić)",
                PointerUpdateKind.XButton1Pressed => "Miš: bočni taster „nazad“",
                PointerUpdateKind.XButton2Pressed => "Miš: bočni taster „napred“",
                _ => "Miš: drugi taster",
            });
            InputArea.Focus();
            e.Handled = true;
        };
        InputArea.PointerWheelChanged += (_, e) =>
        {
            var (x, y) = (e.Delta.X, e.Delta.Y);
            Report("Točkić: " + (Math.Abs(y) >= Math.Abs(x) ? y > 0 ? "nagore" : "nadole" : x > 0 ? "ulevo" : "udesno"));
            e.Handled = true;
        };
        InputArea.KeyDown += (_, e) =>
        {
            var written = e.KeySymbol is { Length: > 0 } symbol && !char.IsControl(symbol[0]) && symbol != " " ? $" (piše „{symbol}“)" : "";
            Report($"Taster: {e.PhysicalKey}{written}");
            // Tab i dalje vodi na sledeću kontrolu
            if (e.Key != Key.Tab) e.Handled = true;
        };
    }

    private static string IconFor(string title) => title switch
    {
        "Ekran" or "Spoljni monitor" => Icons.Computer,
        "Izgled i pristupačnost" => Icons.Style,
        "Miš" => Icons.Mouse,
        "Dodirna tabla (touchpad)" => Icons.Touchpad,
        "Tastatura" => Icons.Keyboard,
        "Provera miša i tastature" => Icons.Check,
        "Napajanje" => Icons.Bolt,
        "Zvuk" => Icons.SoundHigh,
        "Štampači" => Icons.Printer,
        "Telefon" or "Udaljeni desktop" => Icons.Network,
        "Nalozi i SSH" => Icons.User,
        "Bezbednost" or "Dozvole programa" => Icons.EnvSecurity,
        "Zaključavanje ekrana" => Icons.Lock,
        "Datum i vreme" => Icons.Clock,
        _ => Icons.Settings,
    };

    // Kartice iz XAML-a postaju strane: naslov je prvi sitan tekst kartice, a u bočnoj traci stoji sa ikonom.
    private void InitPages()
    {
        if (!OnePage)
        {
            Sidebar.IsVisible = false;
            PageHeader.IsVisible = false;
            return;
        }

        foreach (var card in Pages.Children.OfType<Border>().Where(b => b.Classes.Contains("card")))
        {
            var texts = card.GetLogicalDescendants().OfType<TextBlock>().ToList();
            if (texts.FirstOrDefault(t => t.Classes.Contains("caption")) is not { Text: { Length: > 0 } title } caption) continue;

            caption.IsVisible = false;   // naslov stoji iznad strane
            var words = string.Join(" ", texts.Select(t => t.Text).Append(title)).ToLowerInvariant();
            _pages.Add(new SettingsPage(title, Avalonia.Media.Geometry.Parse(IconFor(title)), card, words));
        }

        PageList.SelectionChanged += (_, _) => ShowPage(PageList.SelectedItem as SettingsPage);
        PageSearch.TextChanged += (_, _) => FilterPages();
        // strelica nadole iz pretrage vodi u spisak
        PageSearch.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Down || PageList.ItemCount == 0) return;

            PageList.Focus();
            e.Handled = true;
        };
        FilterPages();
    }

    private void FilterPages()
    {
        var query = (PageSearch.Text ?? "").Trim().ToLowerInvariant();
        var shown = query.Length == 0 ? _pages : _pages.Where(p => TextSearch.Matches(p.Text, query)).ToList();
        var current = PageList.SelectedItem as SettingsPage;
        PageList.ItemsSource = shown;
        NoPages.IsVisible = shown.Count == 0;
        PageList.SelectedItem = current is not null && shown.Contains(current) ? current : shown.FirstOrDefault();
        if (shown.Count == 0) ShowPage(null);
    }

    private void ShowPage(SettingsPage? page)
    {
        // dok pretraga menja spisak, izbor na trenutak nestane: strana ostaje dok se ne izabere druga
        if (page is null && PageList.ItemCount > 0) return;

        foreach (var other in _pages) other.Card.IsVisible = other == page;
        PageTitle.Text = page?.Title ?? "";
        PageScroll.Offset = default;
    }

    /// <summary>Otvara stranu po naslovu (npr. iz brzih podešavanja); false kad takve nema.</summary>
    public bool OpenPage(string title)
    {
        if (_pages.FirstOrDefault(p => p.Title == title) is not { } page) return false;

        PageSearch.Text = "";
        PageList.SelectedItem = page;
        return true;
    }

    private void Report(string what) => (DataContext as SettingsViewModel)?.ReportInput(what);
}
