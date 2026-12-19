using System.Globalization;

namespace CloudAndBear.Ui.Editing;

/// <summary>
/// Računanje izraza za pretragu u pokretaču i za Kalkulator (uzor: KRunner). Podržano: <c>+ - * / ^</c>, zagrade, unarni
/// minus, procenat iza broja (<c>200*15%</c> je 30), <c>mod</c>, <c>sqrt(x)</c> i <c>pi</c>. Decimalni znak je tačka ili zarez;
/// množenje se piše i kao <c>x</c> ili <c>×</c>, deljenje i kao <c>÷</c> ili <c>:</c>. Računa se u decimalnim brojevima, pa je
/// 0.1 + 0.2 tačno 0.3. Ništa se ne izvršava: izraz se samo čita, znak po znak.
/// </summary>
public static class Calc
{
    /// <summary>Najdublje ugnežđene zagrade; dublji izraz se odbija (da čitanje ne ode u nedogled).</summary>
    private const int MaxDepth = 64;

    /// <summary>
    /// Tekst liči na račun: ima cifru i bar jedan znak operacije, zagradu ili funkciju. Sam broj ("2026") nije račun, da
    /// pretraga programa po broju u nazivu ne postane kalkulator.
    /// </summary>
    public static bool LooksLikeExpression(string text) =>
        text.Any(char.IsDigit) && (text.IndexOfAny(['+', '-', '*', '/', '^', '%', '(', '×', '÷', '−', ':']) >= 0
                                   || text.Contains("sqrt", StringComparison.OrdinalIgnoreCase)
                                   || text.Contains("mod", StringComparison.OrdinalIgnoreCase)
                                   || text.Contains('x', StringComparison.OrdinalIgnoreCase));

    /// <summary>Računa izraz; false kad nije ispravan (i kad se deli nulom ili je rezultat prevelik).</summary>
    public static bool TryEvaluate(string text, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 200) return false;

        var parser = new Parser(text);
        try
        {
            value = parser.Sum(0);
            return parser.AtEnd;
        }
        catch (Exception e) when (e is FormatException or OverflowException or DivideByZeroException)
        {
            return false;
        }
    }

    /// <summary>Rezultat za prikaz: najviše deset decimala, bez nula na kraju, sa tačkom.</summary>
    public static string Format(decimal value)
    {
        var text = Math.Round(value, 10).ToString("0.##########", CultureInfo.InvariantCulture);
        return text == "-0" ? "0" : text;
    }

    /// <summary>Izraz i rezultat u jednom koraku, za prikaz; null kad tekst nije ispravan račun.</summary>
    public static string? Result(string text) => TryEvaluate(text, out var value) ? Format(value) : null;

    private ref struct Parser(string text)
    {
        private readonly ReadOnlySpan<char> _text = text;
        private int _at;

        public bool AtEnd
        {
            get
            {
                SkipSpace();
                return _at >= _text.Length;
            }
        }

        private void SkipSpace()
        {
            while (_at < _text.Length && char.IsWhiteSpace(_text[_at])) _at++;
        }

        private char Peek()
        {
            SkipSpace();
            return _at < _text.Length ? _text[_at] : '\0';
        }

        private bool Take(char c)
        {
            if (Peek() != c) return false;

            _at++;
            return true;
        }

        private bool TakeWord(string word)
        {
            SkipSpace();
            if (!_text[_at..].StartsWith(word, StringComparison.OrdinalIgnoreCase)) return false;

            _at += word.Length;
            return true;
        }

        // zbir: članovi razdvojeni sa + i -
        public decimal Sum(int depth)
        {
            if (depth > MaxDepth) throw new FormatException();

            var value = Product(depth);
            while (true)
            {
                if (Take('+')) value += Product(depth);
                else if (Take('-') || Take('−')) value -= Product(depth);
                else return value;
            }
        }

        // proizvod: činioci razdvojeni sa *, /, mod
        private decimal Product(int depth)
        {
            var value = Unary(depth);
            while (true)
            {
                if (Take('*') || Take('×') || Take('·') || Take('x') || Take('X')) value *= Unary(depth);
                else if (Take('/') || Take('÷') || Take(':')) value /= Unary(depth);
                else if (TakeWord("mod")) value %= Unary(depth);
                else return value;
            }
        }

        // predznak; -2^2 je -(2^2), kao u matematici
        private decimal Unary(int depth)
        {
            if (Take('-') || Take('−')) return -Unary(depth);
            if (Take('+')) return Unary(depth);

            return Power(depth);
        }

        // stepen se čita zdesna: 2^3^2 je 2^(3^2)
        private decimal Power(int depth)
        {
            var value = Postfix(depth);
            if (!Take('^')) return value;

            var exponent = Unary(depth);
            var result = Math.Pow((double)value, (double)exponent);
            if (double.IsNaN(result) || double.IsInfinity(result)) throw new OverflowException();

            return (decimal)result;
        }

        // procenat iza vrednosti: 15% je 0.15
        private decimal Postfix(int depth)
        {
            var value = Primary(depth);
            while (Take('%')) value /= 100;
            return value;
        }

        private decimal Primary(int depth)
        {
            if (Take('('))
            {
                var inner = Sum(depth + 1);
                if (!Take(')')) throw new FormatException();

                return inner;
            }

            if (TakeWord("sqrt"))
            {
                if (!Take('(')) throw new FormatException();

                var inner = Sum(depth + 1);
                if (!Take(')') || inner < 0) throw new FormatException();

                return (decimal)Math.Sqrt((double)inner);
            }

            if (TakeWord("pi")) return (decimal)Math.PI;

            return Number();
        }

        private decimal Number()
        {
            SkipSpace();
            var start = _at;
            var separator = false;
            while (_at < _text.Length && (char.IsAsciiDigit(_text[_at]) || ((_text[_at] is '.' or ',') && !separator)))
            {
                separator |= _text[_at] is '.' or ',';
                _at++;
            }

            if (_at == start) throw new FormatException();

            var digits = _text[start.._at].ToString().Replace(',', '.');
            return decimal.Parse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }
    }
}
