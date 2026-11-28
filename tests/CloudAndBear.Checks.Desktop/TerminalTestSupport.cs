using System.Text;
using CloudAndBear.Ui.Terminal;

/// <summary>Sesija koja samo beleži šta joj terminal šalje, a izlaz se ubacuje iz testa.</summary>
public sealed class RecordingService : ITerminalService
{
    public RecordingSession? Last { get; private set; }

    public ITerminalSession Create(int cols, int rows) => Last = new RecordingSession(cols, rows);

    /// <summary>Poslednji pokrenut program sa argumentima (za terminal sa naredbom).</summary>
    public string Command { get; private set; } = "";

    public ITerminalSession Run(int cols, int rows, string program, IReadOnlyList<string> arguments)
    {
        Command = program + " " + string.Join(' ', arguments);
        return Last = new RecordingSession(cols, rows);
    }
}

public sealed class RecordingSession : ITerminalSession
{
    private readonly List<byte> _written = new();

    public RecordingSession(int cols, int rows)
    {
        Cols = cols;
        Rows = rows;
    }

    public int Cols { get; private set; }
    public int Rows { get; private set; }
    public bool Disposed { get; private set; }

    public event Action<byte[]>? Output;
    public event Action<int>? Exited;

    public void Start()
    {
    }

    public void Write(ReadOnlySpan<byte> data) => _written.AddRange(data.ToArray());

    public void Resize(int cols, int rows)
    {
        Cols = cols;
        Rows = rows;
    }

    public void Dispose() => Disposed = true;

    public void Emit(string text) => Output?.Invoke(Encoding.UTF8.GetBytes(text));

    public void Exit(int code) => Exited?.Invoke(code);

    /// <summary>Šta je terminal poslao programu od prošlog poziva (ESC se piše kao ^[).</summary>
    public string Take()
    {
        var text = Encoding.UTF8.GetString(_written.ToArray()).Replace("\x1b", "^[");
        _written.Clear();
        return text;
    }
}
