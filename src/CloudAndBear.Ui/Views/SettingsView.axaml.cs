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
        InitNarrow();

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

    // ---- uzak prozor (pola ili četvrtina ekrana pri slaganju) ----

    /// <summary>Ispod ove širine pogleda bočna traka pokazuje samo ikone strana.</summary>
    public const double CompactBelow = 760;

    /// <summary>Ispod ove širine strane kontrola ide ispod svog natpisa (red "natpis + kontrola" se ne može suziti).</summary>
    public const double StackBelow = 520;

    private const double SidebarWidth = 230, CompactSidebarWidth = 56;

    // redovi "natpis levo, kontrola desno" i kontrole iz njihove desne kolone
    private readonly List<(Grid Row, (Control Control, Avalonia.Layout.HorizontalAlignment Alignment)[] Right)> _rows = [];
    private bool? _compact, _stacked;

    // ovaj pogled ima bočnu traku (OnePage u trenutku kad je napravljen; kasnija promena tog izbora ga ne menja)
    private readonly bool _hasSidebar = OnePage;

    /// <summary>Bočna traka je svedena na ikone.</summary>
    public bool IsCompact => _compact == true;

    /// <summary>Kontrole stoje ispod natpisa.</summary>
    public bool IsStacked => _stacked == true;

    private void InitNarrow()
    {
        foreach (var row in Pages.GetLogicalDescendants().OfType<Grid>())
        {
            if (row.ColumnDefinitions is not [{ Width.IsStar: true }, { Width.IsAuto: true }] || row.RowDefinitions.Count > 0) continue;

            var right = row.Children.Where(c => Grid.GetColumn(c) == 1).Select(c => (c, c.HorizontalAlignment)).ToArray();
            if (right.Length > 0) _rows.Add((row, right));
        }

        SizeChanged += (_, e) => ApplyWidth(e.NewSize.Width);
    }

    /// <summary>
    /// Prilagođava raspored širini prozora: u uskom prozoru bočna traka ostaje samo sa ikonama (naslov strane je u
    /// oblačiću i iznad strane), a u vrlo uskom kontrole silaze ispod svojih natpisa. Bez toga spisak strana zauzme
    /// skoro svu širinu, a kontrole stisnu natpis na jedno slovo po redu (nađeno u VM 2026-12-25).
    /// </summary>
    public void ApplyWidth(double width)
    {
        if (width <= 0) return;

        var compact = _hasSidebar && width < CompactBelow;
        if (compact != _compact)
        {
            _compact = compact;
            Sidebar.Width = compact ? CompactSidebarWidth : SidebarWidth;
            PageSearch.IsVisible = !compact;
            PageList.Classes.Set("compact", compact);
            Pages.Margin = new Avalonia.Thickness(compact ? 12 : 24);
            PageHeader.Padding = new Avalonia.Thickness(compact ? 12 : 24, 12);
        }

        var page = width - (_hasSidebar ? compact ? CompactSidebarWidth : SidebarWidth : 0);
        var stacked = page < StackBelow;
        if (stacked == _stacked) return;

        _stacked = stacked;
        foreach (var (row, right) in _rows)
        {
            if (row.RowDefinitions.Count == 0) row.RowDefinitions = new RowDefinitions("Auto,Auto");
            row.RowSpacing = stacked ? 6 : 0;
            foreach (var (control, alignment) in right)
            {
                Grid.SetColumn(control, stacked ? 0 : 1);
                Grid.SetRow(control, stacked ? 1 : 0);
                control.HorizontalAlignment = stacked ? Avalonia.Layout.HorizontalAlignment.Left : alignment;
            }
        }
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
