using Avalonia.Logging;

/// <summary>Skuplja greške vezivanja koje bi na uređaju završile u dnevniku.</summary>
public sealed class BindingErrors : ILogSink
{
    private readonly List<string> _messages = [];

    public IReadOnlyList<string> Messages => _messages;

    public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning && area == LogArea.Binding;

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate)
    {
        if (IsEnabled(level, area)) _messages.Add(messageTemplate);
    }

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
    {
        if (IsEnabled(level, area)) _messages.Add(messageTemplate + " " + string.Join(" | ", propertyValues));
    }
}
