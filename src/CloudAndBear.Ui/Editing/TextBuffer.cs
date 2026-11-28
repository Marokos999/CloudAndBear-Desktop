using System.Text;
using CloudAndBear.Ui.Terminal;

namespace CloudAndBear.Ui.Editing;

/// <summary>Mesto u tekstu: red i znak u redu (od nule).</summary>
public readonly record struct TextPos(int Line, int Column) : IComparable<TextPos>
{
    public int CompareTo(TextPos other) => Line != other.Line ? Line.CompareTo(other.Line) : Column.CompareTo(other.Column);

    public static bool operator <(TextPos a, TextPos b) => a.CompareTo(b) < 0;

    public static bool operator >(TextPos a, TextPos b) => a.CompareTo(b) > 0;
}

/// <summary>
/// Tekst uređivača: redovi, kursor i izbor, izmene sa poništavanjem i pretraga. Nema veze sa crtanjem, pa se
/// proverava bez ekrana.
/// </summary>
public sealed class TextBuffer
{
    public const int TabSize = 4;

    private const int UndoLimit = 500;

    private readonly List<string> _lines = [""];
    private readonly List<Step> _undo = [];
    private readonly List<Step> _redo = [];
    private long _state;
    private long _saved;
    private long _lastState;
    private int _goal = -1;          // kolona na ekranu koju čuvaju strelice gore i dole
    private bool _mayJoin;           // sledeće kucano slovo sme da uđe u isti korak poništavanja

    public TextBuffer(string text = "") => Reset(text);

    private enum Kind { Other, Typing }

    private sealed record Edit(TextPos Start, string Removed, string Inserted);

    private sealed class Step
    {
        public required Kind Kind;
        public required List<Edit> Edits;
        public required (TextPos Caret, TextPos Anchor, long State) Before;
        public (TextPos Caret, TextPos Anchor, long State) After;
    }

    /// <summary>Promenjen je tekst, kursor ili izbor.</summary>
    public event Action? Changed;

    public int LineCount => _lines.Count;

    public string Line(int index) => _lines[index];

    public string Text => string.Join('\n', _lines);

    public TextPos Caret { get; private set; }

    /// <summary>Drugi kraj izbora; jednak kursoru kad ništa nije izabrano.</summary>
    public TextPos Anchor { get; private set; }

    public bool HasSelection => Caret != Anchor;

    public (TextPos Start, TextPos End) Selection => Caret < Anchor ? (Caret, Anchor) : (Anchor, Caret);

    public string SelectedText => TextBetween(Selection.Start, Selection.End);

    /// <summary>Čime Tab uvlači: razmaci (2 do 8) ili tabulator.</summary>
    public string IndentUnit { get; set; } = "    ";

    public bool IsModified => _state != _saved;

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>Raste sa svakom izmenom teksta (crtanje po njemu zna da li da ponovo meri).</summary>
    public int Version { get; private set; }

    /// <summary>Novi dokument: bez istorije, kursor na početku, uvlačenje prema tekstu.</summary>
    public void Reset(string text, string defaultIndent = "    ")
    {
        _lines.Clear();
        _lines.AddRange(text.Split('\n'));
        _undo.Clear();
        _redo.Clear();
        _state = _saved = _lastState = 0;
        _mayJoin = false;
        _goal = -1;
        Caret = Anchor = default;
        IndentUnit = DetectIndent(_lines, defaultIndent);
        Version++;
        Changed?.Invoke();
    }

    /// <summary>Oznaka stanja teksta: uzima se pre upisa, pa kucanje tokom upisa ostaje "izmenjeno".</summary>
    public long State => _state;

    public void MarkSaved(long state)
    {
        _saved = state;
        _mayJoin = false;
        Changed?.Invoke();
    }

    // ---------- izmene ----------

    /// <summary>Ubacuje tekst na mesto kursora (ili umesto izbora).</summary>
    public void Insert(string text)
    {
        text = text.Replace("\r\n", "\n").Replace('\r', '\n');
        if (text.Length == 0 && !HasSelection) return;

        var typed = !HasSelection && text.Length is 1 or 2 && !text.Contains('\n') && (text.Length == 1 || char.IsSurrogatePair(text, 0));
        var (start, end) = Selection;

        // slova otkucana jedno za drugim poništavaju se zajedno (do kraja reči)
        if (typed && _mayJoin && _undo.Count > 0 && _undo[^1] is { Kind: Kind.Typing } last && _redo.Count == 0)
        {
            var edit = last.Edits[^1];
            if (EndOf(edit.Start, edit.Inserted) == start && !(char.IsWhiteSpace(text[0]) && !char.IsWhiteSpace(edit.Inserted[^1])))
            {
                var after = Replace(start, start, text);
                last.Edits[^1] = edit with { Inserted = edit.Inserted + text };
                Caret = Anchor = after;
                _state = ++_lastState;
                last.After = (Caret, Anchor, _state);
                Finish();
                return;
            }
        }

        Change(typed ? Kind.Typing : Kind.Other, () => Caret = Anchor = Apply(start, end, text));
        _mayJoin = typed;
    }

    /// <summary>Enter: novi red sa istim uvlačenjem.</summary>
    public void NewLine()
    {
        var start = Selection.Start;
        var line = _lines[start.Line];
        var indent = 0;
        while (indent < start.Column && line[indent] is ' ' or '\t') indent++;
        Insert("\n" + line[..indent]);
    }

    public void Backspace(bool word = false)
    {
        if (HasSelection)
        {
            Remove(Selection.Start, Selection.End);
            return;
        }

        var to = Caret;
        TextPos from;
        var before = _lines[to.Line][..to.Column];
        if (word) from = WordLeft(to);
        else if (before.Length > 0 && IndentUnit[0] == ' ' && before.All(c => c == ' '))
            from = to with { Column = (before.Length - 1) / IndentUnit.Length * IndentUnit.Length };   // ceo korak uvlačenja
        else from = Previous(to);

        Remove(from, to);
    }

    public void Delete(bool word = false)
    {
        if (HasSelection) Remove(Selection.Start, Selection.End);
        else Remove(Caret, word ? WordRight(Caret) : Next(Caret));
    }

    /// <summary>Tab: uvlači izabrane redove, ili ubacuje razmake do sledećeg koraka. Sa Shift uvlačenje se smanjuje.</summary>
    public void Tab(bool back = false)
    {
        var (start, end) = Selection;
        if (!back && start.Line == end.Line)
        {
            if (IndentUnit == "\t") Insert("\t");
            else
            {
                var at = VisualColumn(_lines[start.Line], start.Column);
                Insert(new string(' ', IndentUnit.Length - at % IndentUnit.Length));
            }

            return;
        }

        // izbor koji se završava na početku reda taj red ne obuhvata
        var last = end.Line > start.Line && end.Column == 0 ? end.Line - 1 : end.Line;
        var caret = Caret;
        var anchor = Anchor;
        var changed = false;
        var step = Open(Kind.Other);
        for (var i = start.Line; i <= last; i++)
        {
            var line = _lines[i];
            int delta;
            if (back)
            {
                var cut = line.StartsWith('\t') ? 1 : Math.Min(IndentUnit == "\t" ? TabSize : IndentUnit.Length, line.Length - line.TrimStart(' ').Length);
                if (cut == 0) continue;
                Apply(new TextPos(i, 0), new TextPos(i, cut), "");
                delta = -cut;
            }
            else
            {
                if (line.Length == 0) continue;
                Apply(new TextPos(i, 0), new TextPos(i, 0), IndentUnit);
                delta = IndentUnit.Length;
            }

            changed = true;
            // početak reda ostaje početak (izbor celih redova ostaje ceo)
            if (caret.Line == i && (caret.Column > 0 || !HasRange(anchor, caret))) caret = caret with { Column = Math.Max(0, caret.Column + delta) };
            if (anchor.Line == i && (anchor.Column > 0 || !HasRange(anchor, caret))) anchor = anchor with { Column = Math.Max(0, anchor.Column + delta) };
        }

        if (!changed)
        {
            _undo.Remove(step);
            return;
        }

        Caret = Snap(caret);
        Anchor = Snap(anchor);
        Close(step);

        static bool HasRange(TextPos a, TextPos b) => a.Line != b.Line;
    }

    public bool Undo()
    {
        if (_undo.Count == 0) return false;

        var step = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        for (var i = step.Edits.Count - 1; i >= 0; i--)
        {
            var edit = step.Edits[i];
            Replace(edit.Start, EndOf(edit.Start, edit.Inserted), edit.Removed);
        }

        (Caret, Anchor, _state) = step.Before;
        _redo.Add(step);
        _mayJoin = false;
        Finish();
        return true;
    }

    public bool Redo()
    {
        if (_redo.Count == 0) return false;

        var step = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        foreach (var edit in step.Edits) Replace(edit.Start, EndOf(edit.Start, edit.Removed), edit.Inserted);

        (Caret, Anchor, _state) = step.After;
        _undo.Add(step);
        _mayJoin = false;
        Finish();
        return true;
    }

    private void Remove(TextPos from, TextPos to)
    {
        if (from == to) return;

        Change(Kind.Other, () => Caret = Anchor = Apply(from, to, ""));
    }

    private void Change(Kind kind, Action action)
    {
        var step = Open(kind);
        action();
        Close(step);
    }

    private Step Open(Kind kind)
    {
        var step = new Step { Kind = kind, Edits = [], Before = (Caret, Anchor, _state) };
        _undo.Add(step);
        return step;
    }

    private void Close(Step step)
    {
        _redo.Clear();
        if (_undo.Count > UndoLimit) _undo.RemoveAt(0);
        _state = ++_lastState;
        step.After = (Caret, Anchor, _state);
        _mayJoin = false;
        Finish();
    }

    // izmena upisana u tekući korak poništavanja; vraća kraj ubačenog teksta
    private TextPos Apply(TextPos start, TextPos end, string text)
    {
        _undo[^1].Edits.Add(new Edit(start, TextBetween(start, end), text));
        return Replace(start, end, text);
    }

    private TextPos Replace(TextPos start, TextPos end, string text)
    {
        var head = _lines[start.Line][..start.Column];
        var tail = _lines[end.Line][end.Column..];
        var parts = text.Split('\n');
        var after = EndOf(start, text);
        parts[0] = head + parts[0];
        parts[^1] += tail;
        _lines.RemoveRange(start.Line, end.Line - start.Line + 1);
        _lines.InsertRange(start.Line, parts);
        Version++;
        return after;
    }

    private void Finish()
    {
        _goal = -1;
        Changed?.Invoke();
    }

    private static TextPos EndOf(TextPos start, string text)
    {
        var last = text.LastIndexOf('\n');
        return last < 0
            ? start with { Column = start.Column + text.Length }
            : new TextPos(start.Line + text.Count(c => c == '\n'), text.Length - last - 1);
    }

    public string TextBetween(TextPos start, TextPos end)
    {
        if (start.Line == end.Line) return _lines[start.Line][start.Column..end.Column];

        var text = new StringBuilder(_lines[start.Line][start.Column..]);
        for (var i = start.Line + 1; i < end.Line; i++) text.Append('\n').Append(_lines[i]);
        return text.Append('\n').Append(_lines[end.Line][..end.Column]).ToString();
    }

    // ---------- kursor i izbor ----------

    public void SetCaret(TextPos position, bool select = false)
    {
        Move(Snap(position), select);
        _goal = -1;
        Changed?.Invoke();
    }

    public void MoveLeft(bool select = false, bool word = false)
    {
        // bez Shift-a strelica prvo skuplja izbor na njegov kraj
        if (HasSelection && !select) SetCaret(Selection.Start);
        else SetCaret(word ? WordLeft(Caret) : Previous(Caret), select);
    }

    public void MoveRight(bool select = false, bool word = false)
    {
        if (HasSelection && !select) SetCaret(Selection.End);
        else SetCaret(word ? WordRight(Caret) : Next(Caret), select);
    }

    /// <summary>Gore ili dole za zadati broj redova; kolona na ekranu se čuva i preko kraćih redova.</summary>
    public void MoveVertical(int lines, bool select = false)
    {
        var goal = _goal >= 0 ? _goal : VisualColumn(_lines[Caret.Line], Caret.Column);
        var line = Caret.Line + lines;
        var target = line < 0 ? default
            : line >= _lines.Count ? End
            : new TextPos(line, ColumnAt(_lines[line], goal));
        Move(target, select);
        _goal = goal;
        Changed?.Invoke();
    }

    /// <summary>Home: prvo na početak teksta u redu, pa na sam početak reda.</summary>
    public void MoveHome(bool select = false)
    {
        var line = _lines[Caret.Line];
        var text = line.Length - line.TrimStart().Length;
        SetCaret(Caret with { Column = Caret.Column == text ? 0 : text }, select);
    }

    public void MoveEnd(bool select = false) => SetCaret(Caret with { Column = _lines[Caret.Line].Length }, select);

    public void MoveToStart(bool select = false) => SetCaret(default, select);

    public void MoveToEnd(bool select = false) => SetCaret(End, select);

    public TextPos End => new(_lines.Count - 1, _lines[^1].Length);

    public void SelectAll()
    {
        Anchor = default;
        Caret = End;
        _mayJoin = false;
        _goal = -1;
        Changed?.Invoke();
    }

    /// <summary>Dvoklik: reč (ili niz istih znakova) oko mesta.</summary>
    public void SelectWord(TextPos position)
    {
        position = Snap(position);
        var line = _lines[position.Line];
        if (line.Length == 0)
        {
            SetCaret(position);
            return;
        }

        var at = Math.Min(position.Column, line.Length - 1);
        var group = Group(line[at]);
        var from = at;
        var to = at + 1;
        while (from > 0 && Group(line[from - 1]) == group) from--;
        while (to < line.Length && Group(line[to]) == group) to++;
        Anchor = position with { Column = from };
        SetCaret(position with { Column = to }, select: true);
    }

    /// <summary>Izbor celog reda (sa prelaskom u sledeći).</summary>
    public void SelectLine(int line)
    {
        line = Math.Clamp(line, 0, _lines.Count - 1);
        Anchor = new TextPos(line, 0);
        SetCaret(line + 1 < _lines.Count ? new TextPos(line + 1, 0) : new TextPos(line, _lines[line].Length), select: true);
    }

    private void Move(TextPos position, bool select)
    {
        Caret = position;
        if (!select) Anchor = position;
        _mayJoin = false;
    }

    /// <summary>Mesto unutar teksta, nikad usred para surogata (znaka od dva koda).</summary>
    public TextPos Snap(TextPos position)
    {
        var line = Math.Clamp(position.Line, 0, _lines.Count - 1);
        var text = _lines[line];
        var column = Math.Clamp(position.Column, 0, text.Length);
        if (column > 0 && column < text.Length && char.IsSurrogatePair(text[column - 1], text[column])) column--;
        return new TextPos(line, column);
    }

    private TextPos Previous(TextPos p)
    {
        if (p.Column == 0) return p.Line == 0 ? p : new TextPos(p.Line - 1, _lines[p.Line - 1].Length);

        var text = _lines[p.Line];
        var step = p.Column >= 2 && char.IsSurrogatePair(text[p.Column - 2], text[p.Column - 1]) ? 2 : 1;
        return p with { Column = p.Column - step };
    }

    private TextPos Next(TextPos p)
    {
        var text = _lines[p.Line];
        if (p.Column >= text.Length) return p.Line + 1 >= _lines.Count ? p : new TextPos(p.Line + 1, 0);

        var step = p.Column + 1 < text.Length && char.IsSurrogatePair(text[p.Column], text[p.Column + 1]) ? 2 : 1;
        return p with { Column = p.Column + step };
    }

    // 0 razmak, 1 slovo ili cifra, 2 ostalo
    private static int Group(char c) => char.IsWhiteSpace(c) ? 0 : char.IsLetterOrDigit(c) || c == '_' || char.IsSurrogate(c) ? 1 : 2;

    private TextPos WordLeft(TextPos p)
    {
        if (p.Column == 0) return Previous(p);

        var text = _lines[p.Line];
        var at = p.Column;
        while (at > 0 && Group(text[at - 1]) == 0) at--;
        if (at > 0)
        {
            var group = Group(text[at - 1]);
            while (at > 0 && Group(text[at - 1]) == group) at--;
        }

        return p with { Column = at };
    }

    private TextPos WordRight(TextPos p)
    {
        var text = _lines[p.Line];
        if (p.Column >= text.Length) return Next(p);

        var at = p.Column;
        while (at < text.Length && Group(text[at]) == 0) at++;
        if (at < text.Length)
        {
            var group = Group(text[at]);
            while (at < text.Length && Group(text[at]) == group) at++;
        }

        return p with { Column = at };
    }

    // ---------- pretraga i zamena (ne razlikuje velika i mala slova) ----------

    /// <summary>Bira sledeći (ili prethodni) pogodak od izbora, u krug kroz ceo tekst.</summary>
    public bool Find(string query, bool backwards = false)
    {
        if (query.Length == 0 || query.Contains('\n')) return false;

        var from = backwards ? Selection.Start : Selection.End;
        var count = _lines.Count;
        // krug: red kursora se gleda dvaput (od kursora, i na kraju ceo)
        for (var i = 0; i <= count; i++)
        {
            var line = ((from.Line + (backwards ? -i : i)) % count + count) % count;
            var text = _lines[line];
            int at;
            if (backwards)
            {
                var limit = i == 0 ? from.Column - query.Length : text.Length - query.Length;
                at = limit < 0 ? -1 : text.LastIndexOf(query, limit + query.Length - 1, StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                var start = i == 0 ? from.Column : 0;
                at = text.IndexOf(query, start, StringComparison.OrdinalIgnoreCase);
            }

            if (at < 0) continue;

            Anchor = new TextPos(line, at);
            SetCaret(new TextPos(line, at + query.Length), select: true);
            return true;
        }

        return false;
    }

    /// <summary>Zamenjuje izabran pogodak (ako je izbor baš traženi tekst) i bira sledeći.</summary>
    public bool ReplaceCurrent(string query, string replacement)
    {
        var replaced = query.Length > 0 && HasSelection && string.Equals(SelectedText, query, StringComparison.OrdinalIgnoreCase);
        if (replaced) Insert(replacement);
        Find(query);
        return replaced;
    }

    /// <summary>Zamenjuje sve pogotke jednim korakom poništavanja; vraća njihov broj.</summary>
    public int ReplaceAll(string query, string replacement)
    {
        if (query.Length == 0 || query.Contains('\n')) return 0;

        replacement = replacement.Replace("\r", "").Replace("\n", "");
        var total = 0;
        Step? step = null;
        for (var i = 0; i < _lines.Count; i++)
        {
            var text = _lines[i];
            var at = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (at < 0) continue;

            var result = new StringBuilder();
            var from = 0;
            while (at >= 0)
            {
                result.Append(text, from, at - from).Append(replacement);
                from = at + query.Length;
                total++;
                at = text.IndexOf(query, from, StringComparison.OrdinalIgnoreCase);
            }

            result.Append(text, from, text.Length - from);
            step ??= Open(Kind.Other);
            Apply(new TextPos(i, 0), new TextPos(i, text.Length), result.ToString());
        }

        if (step is null) return 0;

        Caret = Anchor = Snap(Caret);
        Close(step);
        return total;
    }

    // ---------- kolone na ekranu ----------

    /// <summary>Širina znaka na mestu <paramref name="at"/> u ćelijama, i koliko kodova zauzima.</summary>
    public static (int Cells, int Length) Measure(string line, int at, int visual)
    {
        var c = line[at];
        if (c == '\t') return (TabSize - visual % TabSize, 1);
        if (char.IsHighSurrogate(c) && at + 1 < line.Length && char.IsLowSurrogate(line[at + 1]))
            return (CharWidth.Of(char.ConvertToUtf32(c, line[at + 1])), 2);

        return (CharWidth.Of(c), 1);
    }

    /// <summary>Kolona na ekranu za mesto u redu (tabulator i široki znaci zauzimaju više ćelija).</summary>
    public static int VisualColumn(string line, int column)
    {
        var visual = 0;
        for (var at = 0; at < column && at < line.Length;)
        {
            var (cells, length) = Measure(line, at, visual);
            visual += cells;
            at += length;
        }

        return visual;
    }

    /// <summary>Mesto u redu najbliže zadatoj koloni na ekranu.</summary>
    public static int ColumnAt(string line, double visual)
    {
        var current = 0;
        for (var at = 0; at < line.Length;)
        {
            var (cells, length) = Measure(line, at, current);
            if (cells > 0 && visual < current + cells / 2.0) return at;
            current += cells;
            at += length;
        }

        return line.Length;
    }

    // ---------- uvlačenje ----------

    // tabulator ako njime počinje više redova nego razmacima; inače najmanje uvlačenje razmacima (2 do 8)
    private static string DetectIndent(List<string> lines, string fallback)
    {
        var tabs = 0;
        var spaces = 0;
        var smallest = int.MaxValue;
        foreach (var line in lines.Take(2000))
        {
            if (line.StartsWith('\t')) tabs++;
            else if (line.StartsWith("  ", StringComparison.Ordinal) && line.Trim().Length > 0)
            {
                spaces++;
                smallest = Math.Min(smallest, line.Length - line.TrimStart(' ').Length);
            }
        }

        if (tabs > spaces) return "\t";
        return spaces == 0 ? fallback : new string(' ', Math.Min(smallest, 8));
    }
}
