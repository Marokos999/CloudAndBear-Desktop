using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace CloudAndBear.Ui.Views;

/// <summary>
/// Šta čitač ekrana kaže za kontrolu koja je dobila tastaturu: njen naziv (tekst, opis iz oblačića ili natpis pored
/// nje), vrsta i stanje. Lozinke se ne izgovaraju.
/// </summary>
public static class ScreenReaderText
{
    public static string Describe(Control control)
    {
        var name = NameOf(control);
        var text = control switch
        {
            TextBox box => Join(name.Length > 0 ? name : box.PlaceholderText, "polje za unos", box.PasswordChar != default(char) ? null : box.Text),
            ToggleSwitch toggle => Join(name, "prekidač", toggle.IsChecked == true ? "uključeno" : "isključeno"),
            CheckBox check => Join(name, "polje za potvrdu", check.IsChecked == true ? "označeno" : "nije označeno"),
            ToggleButton toggle => Join(name, "dugme", toggle.IsChecked == true ? "uključeno" : "isključeno"),
            Button => Join(name, "dugme", null),
            ComboBox combo => Join(name, "izbor", TextIn(combo)),
            Slider slider => Join(name, "klizač", Math.Round(slider.Value).ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ListBoxItem item => Join(TextIn(item), "stavka", null),
            TerminalControl => "Terminal",
            TextEditorControl => "Uređivač teksta, polje za tekst",
            _ => name,
        };
        return text;
    }

    private static string Join(string? name, string kind, string? state) =>
        string.Join(", ", new[] { name, kind, state }.Where(part => !string.IsNullOrWhiteSpace(part)));

    // naziv: zadat za pristupačnost, pa sopstveni tekst, pa oblačić, pa natpis u istom redu (podešavanja: natpis levo, kontrola desno)
    private static string NameOf(Control control)
    {
        if (AutomationProperties.GetName(control) is { Length: > 0 } given) return given;
        if (control is ContentControl { Content: string content } && content.Length > 0) return content;
        if (control is not (TextBox or ComboBox or Slider or ListBoxItem) && TextIn(control) is { Length: > 0 } inner) return inner;
        if (ToolTip.GetTip(control) is string tip && tip.Length > 0) return tip;

        return control.GetVisualParent() is Panel row
            ? row.Children.Where(child => child != control).Select(TextIn).FirstOrDefault(t => t.Length > 0) ?? ""
            : "";
    }

    // prvi tekst u kontroli (natpis dugmeta sa ikonom, izabrana stavka)
    private static string TextIn(Control control) =>
        control is TextBlock own ? own.Text ?? ""
        : control.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsVisible && !string.IsNullOrWhiteSpace(t.Text))?.Text ?? "";
}
