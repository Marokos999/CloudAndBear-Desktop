namespace CloudAndBear.Ui.Services;

/// <summary>
/// Spušta pozadinsko svetlo na najmanje dok je ekran "isključen" (crn) i vraća ga posle. Svetlina pre toga se upisuje
/// u fajl: ako desktop padne dok je ekran crn, pri sledećem pokretanju se svetlina vraća (<see cref="Restore"/>), pa
/// računar ne ostaje sa tamnim ekranom. Bez fajla (pregled na PC-u) se pamti samo u memoriji.
/// </summary>
public sealed class ScreenBlanker(IBrightnessService brightness, string? stateFile = null)
{
    private int? _saved;

    /// <summary>Ekran je sada crn (svetlina je spuštena).</summary>
    public bool IsBlank => Saved() is not null;

    public void Blank()
    {
        if (Saved() is not null) return;

        var now = brightness.Get();
        if (!now.Available) return;

        Save(now.Percent);
        brightness.Set(0);   // usluga ne ide ispod svog najmanjeg stepena, pa ekran ostaje tek neznatno osvetljen
    }

    /// <summary>Vraća svetlinu koja je bila pre gašenja; ne radi ništa kad ekran nije bio crn.</summary>
    public void Restore()
    {
        if (Saved() is not { } percent) return;

        brightness.Set(percent);
        Forget();
    }

    private int? Saved()
    {
        if (_saved is not null) return _saved;
        if (stateFile is null) return null;

        try
        {
            return int.TryParse(File.ReadAllText(stateFile).Trim(), out var percent) && percent > 0 ? Math.Clamp(percent, 1, 100) : null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private void Save(int percent)
    {
        _saved = percent;
        if (stateFile is null) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(stateFile)!);
            File.WriteAllText(stateFile, percent.ToString());
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void Forget()
    {
        _saved = null;
        if (stateFile is null) return;

        try
        {
            File.Delete(stateFile);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
