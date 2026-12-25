using System.Text;

namespace CloudAndBear.Ui.Services;

/// <summary>
/// Pretraga koja ne zavisi od velikih slova ni od kvačica: "mreza" nalazi "Mreža", "podesavanja" nalazi "Podešavanja".
/// Na američkom rasporedu tastature (podrazumevanom) š, đ, č, ć i ž se ne kucaju, pa bi pretraga po tačnim slovima
/// bila neupotrebljiva (nađeno probom u VM 2026-12-25: pokretač nije nalazio "Mreza").
/// </summary>
public static class TextSearch
{
    // Slova sa znacima i njihova osnovna slova. Sopstvena tabela, jer je u projektu isključena kulturna podrška
    // (InvariantGlobalization), pa sistemsko rastavljanje slova (Normalize) na uređaju ne radi.
    private const string Marked = "šžčćáàâäãåāéèêëēěíìîïīóòôöõōúùûüūůýÿñńňçřťďľĺśźżłőű";
    private const string Plain = "szccaaaaaaaeeeeeeiiiiioooooouuuuuuyynnncrtdllszzlou";

    /// <summary>Da li <paramref name="text"/> sadrži <paramref name="query"/>, bez obzira na velika slova i kvačice.</summary>
    public static bool Matches(string text, string query)
    {
        var wanted = query.Trim();
        if (wanted.Length == 0) return true;

        // "đ" se bez kvačica piše i kao "dj" i kao "d": tekst se poredi na oba načina
        return Fold(text, "dj").Contains(Fold(wanted, "dj"), StringComparison.Ordinal)
               || Fold(text, "d").Contains(Fold(wanted, "d"), StringComparison.Ordinal);
    }

    /// <summary>Mala slova bez kvačica; "đ" postaje <paramref name="dj"/>.</summary>
    public static string Fold(string text, string dj = "dj")
    {
        var folded = new StringBuilder(text.Length);
        foreach (var letter in text)
        {
            var lower = char.ToLowerInvariant(letter);
            if (lower == 'đ') folded.Append(dj);
            else if (lower < 128) folded.Append(lower);
            else folded.Append(Marked.IndexOf(lower) is var at and >= 0 ? Plain[at] : lower);
        }

        return folded.ToString();
    }
}
