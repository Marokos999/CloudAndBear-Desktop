namespace CloudAndBear.Ui.Services.Remote;

/// <summary>
/// DES za VNC proveru lozinke (RFB traži baš njega). Sistemska biblioteka ga na novijim sistemima drži u "zastarelim"
/// algoritmima koji ne moraju biti učitani, pa je ovde ceo. Služi samo za odgovor na izazov, ne za čuvanje podataka.
/// </summary>
public static class VncDes
{
    private static readonly byte[] Ip =
    [
        58, 50, 42, 34, 26, 18, 10, 2, 60, 52, 44, 36, 28, 20, 12, 4, 62, 54, 46, 38, 30, 22, 14, 6, 64, 56, 48, 40, 32, 24, 16, 8,
        57, 49, 41, 33, 25, 17, 9, 1, 59, 51, 43, 35, 27, 19, 11, 3, 61, 53, 45, 37, 29, 21, 13, 5, 63, 55, 47, 39, 31, 23, 15, 7,
    ];

    private static readonly byte[] Fp =
    [
        40, 8, 48, 16, 56, 24, 64, 32, 39, 7, 47, 15, 55, 23, 63, 31, 38, 6, 46, 14, 54, 22, 62, 30, 37, 5, 45, 13, 53, 21, 61, 29,
        36, 4, 44, 12, 52, 20, 60, 28, 35, 3, 43, 11, 51, 19, 59, 27, 34, 2, 42, 10, 50, 18, 58, 26, 33, 1, 41, 9, 49, 17, 57, 25,
    ];

    private static readonly byte[] Expand =
    [
        32, 1, 2, 3, 4, 5, 4, 5, 6, 7, 8, 9, 8, 9, 10, 11, 12, 13, 12, 13, 14, 15, 16, 17,
        16, 17, 18, 19, 20, 21, 20, 21, 22, 23, 24, 25, 24, 25, 26, 27, 28, 29, 28, 29, 30, 31, 32, 1,
    ];

    private static readonly byte[] Permute =
    [
        16, 7, 20, 21, 29, 12, 28, 17, 1, 15, 23, 26, 5, 18, 31, 10, 2, 8, 24, 14, 32, 27, 3, 9, 19, 13, 30, 6, 22, 11, 4, 25,
    ];

    private static readonly byte[] Pc1 =
    [
        57, 49, 41, 33, 25, 17, 9, 1, 58, 50, 42, 34, 26, 18, 10, 2, 59, 51, 43, 35, 27, 19, 11, 3, 60, 52, 44, 36,
        63, 55, 47, 39, 31, 23, 15, 7, 62, 54, 46, 38, 30, 22, 14, 6, 61, 53, 45, 37, 29, 21, 13, 5, 28, 20, 12, 4,
    ];

    private static readonly byte[] Pc2 =
    [
        14, 17, 11, 24, 1, 5, 3, 28, 15, 6, 21, 10, 23, 19, 12, 4, 26, 8, 16, 7, 27, 20, 13, 2,
        41, 52, 31, 37, 47, 55, 30, 40, 51, 45, 33, 48, 44, 49, 39, 56, 34, 53, 46, 42, 50, 36, 29, 32,
    ];

    private static readonly byte[] Shifts = [1, 1, 2, 2, 2, 2, 2, 2, 1, 2, 2, 2, 2, 2, 2, 1];

    private static readonly byte[][] Boxes =
    [
        [14, 4, 13, 1, 2, 15, 11, 8, 3, 10, 6, 12, 5, 9, 0, 7, 0, 15, 7, 4, 14, 2, 13, 1, 10, 6, 12, 11, 9, 5, 3, 8,
         4, 1, 14, 8, 13, 6, 2, 11, 15, 12, 9, 7, 3, 10, 5, 0, 15, 12, 8, 2, 4, 9, 1, 7, 5, 11, 3, 14, 10, 0, 6, 13],
        [15, 1, 8, 14, 6, 11, 3, 4, 9, 7, 2, 13, 12, 0, 5, 10, 3, 13, 4, 7, 15, 2, 8, 14, 12, 0, 1, 10, 6, 9, 11, 5,
         0, 14, 7, 11, 10, 4, 13, 1, 5, 8, 12, 6, 9, 3, 2, 15, 13, 8, 10, 1, 3, 15, 4, 2, 11, 6, 7, 12, 0, 5, 14, 9],
        [10, 0, 9, 14, 6, 3, 15, 5, 1, 13, 12, 7, 11, 4, 2, 8, 13, 7, 0, 9, 3, 4, 6, 10, 2, 8, 5, 14, 12, 11, 15, 1,
         13, 6, 4, 9, 8, 15, 3, 0, 11, 1, 2, 12, 5, 10, 14, 7, 1, 10, 13, 0, 6, 9, 8, 7, 4, 15, 14, 3, 11, 5, 2, 12],
        [7, 13, 14, 3, 0, 6, 9, 10, 1, 2, 8, 5, 11, 12, 4, 15, 13, 8, 11, 5, 6, 15, 0, 3, 4, 7, 2, 12, 1, 10, 14, 9,
         10, 6, 9, 0, 12, 11, 7, 13, 15, 1, 3, 14, 5, 2, 8, 4, 3, 15, 0, 6, 10, 1, 13, 8, 9, 4, 5, 11, 12, 7, 2, 14],
        [2, 12, 4, 1, 7, 10, 11, 6, 8, 5, 3, 15, 13, 0, 14, 9, 14, 11, 2, 12, 4, 7, 13, 1, 5, 0, 15, 10, 3, 9, 8, 6,
         4, 2, 1, 11, 10, 13, 7, 8, 15, 9, 12, 5, 6, 3, 0, 14, 11, 8, 12, 7, 1, 14, 2, 13, 6, 15, 0, 9, 10, 4, 5, 3],
        [12, 1, 10, 15, 9, 2, 6, 8, 0, 13, 3, 4, 14, 7, 5, 11, 10, 15, 4, 2, 7, 12, 9, 5, 6, 1, 13, 14, 0, 11, 3, 8,
         9, 14, 15, 5, 2, 8, 12, 3, 7, 0, 4, 10, 1, 13, 11, 6, 4, 3, 2, 12, 9, 5, 15, 10, 11, 14, 1, 7, 6, 0, 8, 13],
        [4, 11, 2, 14, 15, 0, 8, 13, 3, 12, 9, 7, 5, 10, 6, 1, 13, 0, 11, 7, 4, 9, 1, 10, 14, 3, 5, 12, 2, 15, 8, 6,
         1, 4, 11, 13, 12, 3, 7, 14, 10, 15, 6, 8, 0, 5, 9, 2, 6, 11, 13, 8, 1, 4, 10, 7, 9, 5, 0, 15, 14, 2, 3, 12],
        [13, 2, 8, 4, 6, 15, 11, 1, 10, 9, 3, 14, 5, 0, 12, 7, 1, 15, 13, 8, 10, 3, 7, 4, 12, 5, 6, 11, 0, 14, 9, 2,
         7, 11, 4, 1, 9, 12, 14, 2, 0, 6, 10, 13, 15, 3, 5, 8, 2, 1, 14, 7, 4, 10, 8, 13, 15, 12, 9, 0, 3, 5, 6, 11],
    ];

    /// <summary>Šifruje jedan blok od 8 bajtova ključem od 8 bajtova.</summary>
    public static byte[] EncryptBlock(ReadOnlySpan<byte> key, ReadOnlySpan<byte> block)
    {
        var keys = Subkeys(ToBits(key));
        var data = Pick(ToBits(block), Ip, 64);
        var left = (uint)(data >> 32);
        var right = (uint)data;
        for (var round = 0; round < 16; round++)
        {
            var next = left ^ Feistel(right, keys[round]);
            left = right;
            right = next;
        }

        var joined = ((ulong)right << 32) | left;
        var result = Pick(joined, Fp, 64);
        var bytes = new byte[8];
        for (var i = 0; i < 8; i++) bytes[i] = (byte)(result >> (56 - 8 * i));
        return bytes;
    }

    /// <summary>
    /// Odgovor na VNC izazov: lozinka (do 8 znakova, dopunjena nulama) je ključ, sa obrnutim redosledom bitova u svakom
    /// bajtu, a izazov od 16 bajtova se šifruje kao dva bloka.
    /// </summary>
    public static byte[] Response(string password, ReadOnlySpan<byte> challenge)
    {
        Span<byte> key = stackalloc byte[8];
        var text = System.Text.Encoding.Latin1.GetBytes(password);
        for (var i = 0; i < 8 && i < text.Length; i++) key[i] = Reverse(text[i]);

        var response = new byte[16];
        EncryptBlock(key, challenge[..8]).CopyTo(response, 0);
        EncryptBlock(key, challenge[8..16]).CopyTo(response, 8);
        return response;
    }

    private static byte Reverse(byte value)
    {
        var reversed = 0;
        for (var bit = 0; bit < 8; bit++)
            if ((value & (1 << bit)) != 0) reversed |= 0x80 >> bit;
        return (byte)reversed;
    }

    private static ulong ToBits(ReadOnlySpan<byte> bytes)
    {
        ulong bits = 0;
        for (var i = 0; i < 8; i++) bits = (bits << 8) | bytes[i];
        return bits;
    }

    // tabela bira bitove brojeći od 1 sleva, u ulazu širine "width"
    private static ulong Pick(ulong input, byte[] table, int width)
    {
        ulong output = 0;
        foreach (var position in table) output = (output << 1) | ((input >> (width - position)) & 1);
        return output;
    }

    private static ulong[] Subkeys(ulong key)
    {
        var chosen = Pick(key, Pc1, 64);
        var c = (uint)(chosen >> 28) & 0x0FFFFFFF;
        var d = (uint)chosen & 0x0FFFFFFF;
        var keys = new ulong[16];
        for (var round = 0; round < 16; round++)
        {
            c = ((c << Shifts[round]) | (c >> (28 - Shifts[round]))) & 0x0FFFFFFF;
            d = ((d << Shifts[round]) | (d >> (28 - Shifts[round]))) & 0x0FFFFFFF;
            keys[round] = Pick(((ulong)c << 28) | d, Pc2, 56);
        }

        return keys;
    }

    private static uint Feistel(uint half, ulong subkey)
    {
        var mixed = Pick(half, Expand, 32) ^ subkey;
        uint output = 0;
        for (var box = 0; box < 8; box++)
        {
            var six = (int)(mixed >> (42 - 6 * box)) & 0x3F;
            var row = ((six & 0x20) >> 4) | (six & 1);
            var column = (six >> 1) & 0xF;
            output = (output << 4) | Boxes[box][row * 16 + column];
        }

        return (uint)Pick(output, Permute, 32);
    }
}
