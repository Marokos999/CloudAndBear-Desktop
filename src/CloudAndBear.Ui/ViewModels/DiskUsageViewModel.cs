using CloudAndBear.Ui.Services;

namespace CloudAndBear.Ui.ViewModels;

/// <summary>Red u pregledu zauzeća: ime, veličina i udeo u folderu koji se gleda.</summary>
public sealed class UsageRow(UsageEntry entry, double share, Action<UsageRow> open)
{
    public UsageEntry Entry { get; } = entry;

    public string Name => Entry.Name;

    public string SizeText => DiskUsage.Size(Entry.Bytes);

    public bool IsFolder => Entry.IsFolder;

    /// <summary>Udeo u ukupnoj veličini foldera, 0–100.</summary>
    public double Percent { get; } = share * 100;

    public Avalonia.Media.Geometry IconData { get; } = Avalonia.Media.Geometry.Parse(entry.IsFolder ? Icons.Folder : Icons.File);

    public System.Windows.Input.ICommand OpenCommand => new RelayCommand(() => open(this));
}

/// <summary>
/// Zauzeće diska: šta u folderu zauzima mesto, najveće prvo. Klik na folder ulazi u njega, "Nagore" se vraća. Počinje od
/// kućnog foldera; tuđi folderi koje nalog ne sme da čita se preskaču.
/// </summary>
public sealed class DiskUsageViewModel : ViewModelBase
{
    private readonly Action<string>? _openFolder;
    private IReadOnlyList<UsageRow> _rows = [];
    private string _folder, _status = "";
    private bool _busy;
    private CancellationTokenSource? _scan;

    public DiskUsageViewModel(string home, Action<string>? openFolder = null)
    {
        _folder = home;
        _openFolder = openFolder;
        Up = new RelayCommand(() => Go(Path.GetDirectoryName(_folder)!), () => Path.GetDirectoryName(_folder) is { Length: > 0 });
        Refresh = new RelayCommand(() => Go(_folder));
        ShowInFiles = new RelayCommand(() => _openFolder?.Invoke(_folder));
        Ready = ScanAsync();
    }

    /// <summary>Završeno poslednje čitanje; služi testu.</summary>
    public Task Ready { get; private set; }

    public RelayCommand Up { get; }

    public RelayCommand Refresh { get; }

    public RelayCommand ShowInFiles { get; }

    public string Folder
    {
        get => _folder;
        private set
        {
            if (Set(ref _folder, value)) Up.RaiseCanExecuteChanged();
        }
    }

    public IReadOnlyList<UsageRow> Rows
    {
        get => _rows;
        private set
        {
            if (Set(ref _rows, value)) Raise(nameof(IsEmpty));
        }
    }

    public bool IsEmpty => !Busy && _rows.Count == 0;

    public string Status { get => _status; private set => Set(ref _status, value); }

    public bool Busy
    {
        get => _busy;
        private set
        {
            if (Set(ref _busy, value)) Raise(nameof(IsEmpty));
        }
    }

    /// <summary>Prelazi u folder i čita ga; čitanje prethodnog se prekida.</summary>
    public void Go(string folder)
    {
        Folder = folder;
        Ready = ScanAsync();
    }

    private void Open(UsageRow row)
    {
        if (row.IsFolder) Go(row.Entry.Path);
    }

    private async Task ScanAsync()
    {
        _scan?.Cancel();
        var scan = _scan = new CancellationTokenSource();
        var folder = _folder;
        Busy = true;
        Status = "Merim…";
        try
        {
            var entries = await DiskUsage.ScanAsync(folder, scan.Token);
            if (scan.IsCancellationRequested || folder != _folder) return;

            var total = entries.Sum(e => e.Bytes);
            Rows = [.. entries.Select(e => new UsageRow(e, total > 0 ? (double)e.Bytes / total : 0, Open))];
            Status = entries.Count == 0 ? "Folder je prazan ili ne može da se pročita." : $"Ukupno {DiskUsage.Size(total)} u {entries.Count} stavki. Klik na folder ulazi u njega.";
        }
        catch (OperationCanceledException)
        {
            // prešlo se u drugi folder
        }
        finally
        {
            if (ReferenceEquals(_scan, scan)) Busy = false;
        }
    }
}
