namespace CloudAndBear.Ui.Input;

/// <summary>
/// Raspored tastature: koje slovo daje koji taster. US je osnova (tabela u uređaju); ostali rasporedi zamenjuju samo
/// tastere koji se razlikuju. AltGr je desni Alt. Brojevi su Linux kodovi tastera: 2..11 cifre, 16.. gornji red, 30.. srednji, 44.. donji.
/// </summary>
public sealed class KeyboardLayout
{
    /// <summary>Slova koja taster daje: bez Shift-a, sa Shift-om, sa AltGr i sa AltGr+Shift (kad nije zadato, važi AltGr).</summary>
    public readonly record struct Letters(string Normal, string Shifted, string? AltGr = null, string? ShiftAltGr = null);

    private readonly Dictionary<int, Letters> _keys;

    private KeyboardLayout(string name, Dictionary<int, Letters> keys)
    {
        Name = name;
        Label = name;
        _keys = keys;
    }

    /// <summary>Ime po kome se raspored pamti: "US", "SR", "SR-US", a za ostale oznaka iz xkeyboard-config-a (<c>de(nodeadkeys)</c>).</summary>
    public string Name { get; }

    /// <summary>Kratka oznaka za traku ("DE").</summary>
    public string Label { get; private init; }

    /// <summary>Oznaka rasporeda u xkeyboard-config-u kad je preuzet odatle; null za ručne tabele (US, SR, SR-US).</summary>
    public string? XkbId { get; private init; }

    private static readonly Dictionary<string, KeyboardLayout> FromXkbCache = [];

    /// <summary>
    /// Raspored iz xkeyboard-config-a (na primer <c>de</c>, <c>fr</c>, <c>ru</c>, <c>rs(latinyz)</c>); isti objekat za istu oznaku.
    /// Null kad ga xkbcommon ne poznaje. Oznaka <c>us</c> je naš US.
    /// </summary>
    public static KeyboardLayout? FromXkb(string id)
    {
        if (id == "us") return Us;

        lock (FromXkbCache)
        {
            if (FromXkbCache.TryGetValue(id, out var known)) return known;

            var keys = XkbTables.Build(id);
            if (keys is null) return null;

            var (layout, _) = XkbTables.Split(id);
            return FromXkbCache[id] = new KeyboardLayout(id, keys) { XkbId = id, Label = layout.ToUpperInvariant() };
        }
    }

    /// <summary>Raspored po imenu kako se pamti (<see cref="Name"/>); null kad ga nema.</summary>
    public static KeyboardLayout? Find(string name) => All.FirstOrDefault(l => l.Name == name) ?? FromXkb(name);

    public bool TryGet(int code, out Letters letters) => _keys.TryGetValue(code, out letters);

    /// <summary>Slova kao na američkoj tastaturi.</summary>
    public static readonly KeyboardLayout Us = new("US", new());

    /// <summary>Srpska latinica kao na Windowsu (QWERTZ): z i y zamenjuju mesta, š đ č ć ž su na [ ] ; ' \, a interpunkcija je drugačija.</summary>
    public static readonly KeyboardLayout Serbian = new("SR", new()
    {
        [2] = new("1", "!", "~"),
        [3] = new("2", "\""),
        [4] = new("3", "#", "^"),
        [5] = new("4", "$"),
        [6] = new("5", "%"),
        [7] = new("6", "&"),
        [8] = new("7", "/", "`"),
        [9] = new("8", "("),
        [10] = new("9", ")"),
        [11] = new("0", "="),
        [12] = new("'", "?"),
        [13] = new("+", "*"),
        [16] = new("q", "Q", "\\"),
        [17] = new("w", "W", "|"),
        [18] = new("e", "E", "€"),
        [21] = new("z", "Z"),
        [26] = new("š", "Š", "÷"),
        [27] = new("đ", "Đ", "×"),
        [33] = new("f", "F", "["),
        [34] = new("g", "G", "]"),
        [39] = new("č", "Č"),
        [40] = new("ć", "Ć", "ß"),
        [43] = new("ž", "Ž", "¤"),
        [44] = new("y", "Y"),
        [47] = new("v", "V", "@"),
        [48] = new("b", "B", "{"),
        [49] = new("n", "N", "}"),
        [50] = new("m", "M", "§"),
        [51] = new(",", ";", "<"),
        [52] = new(".", ":", ">"),
        [53] = new("-", "_"),
        [86] = new("<", ">"),
    });

    /// <summary>Američka tastatura sa srpskim slovima: sve je kao na US, samo [ ] ; ' \ daju š đ č ć ž, a AltGr vraća staro značenje.</summary>
    public static readonly KeyboardLayout SerbianUs = new("SR-US", new()
    {
        [26] = new("š", "Š", "[", "{"),
        [27] = new("đ", "Đ", "]", "}"),
        [39] = new("č", "Č", ";", ":"),
        [40] = new("ć", "Ć", "'", "\""),
        [43] = new("ž", "Ž", "\\", "|"),
    });

    /// <summary>Podrazumevani rasporedi (uključeni dok korisnik ne izabere druge) i oni sa ručnim tabelama.</summary>
    public static IReadOnlyList<KeyboardLayout> All { get; } = [Us, Serbian, SerbianUs];
}
