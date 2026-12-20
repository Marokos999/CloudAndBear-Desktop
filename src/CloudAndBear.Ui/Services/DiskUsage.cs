namespace CloudAndBear.Ui.Services;

/// <summary>Stavka u pregledu zauzeća: folder (sa svim što je u njemu) ili fajl.</summary>
public sealed record UsageEntry(string Name, string Path, long Bytes, bool IsFolder);

/// <summary>Koliko mesta zauzima sadržaj foldera, stavka po stavka (kao Baobab i Filelight).</summary>
public static class DiskUsage
{
    private static readonly EnumerationOptions Plain = new()
    {
        IgnoreInaccessible = true,                       // tuđi folderi se preskaču, bez greške
        AttributesToSkip = FileAttributes.ReparsePoint,  // prečice se ne prate (inače bi se isto brojalo dvaput ili ukrug)
        RecurseSubdirectories = false,
    };

    /// <summary>Stavke foldera sa veličinama, najveće prve.</summary>
    public static Task<IReadOnlyList<UsageEntry>> ScanAsync(string folder, CancellationToken stop = default) => Task.Run<IReadOnlyList<UsageEntry>>(() =>
    {
        var entries = new List<UsageEntry>();
        var root = new DirectoryInfo(folder);
        if (!root.Exists) return entries;

        try
        {
            foreach (var item in root.EnumerateFileSystemInfos("*", Plain))
            {
                stop.ThrowIfCancellationRequested();
                entries.Add(item is DirectoryInfo directory
                    ? new UsageEntry(item.Name, item.FullName, SizeOf(directory, stop), true)
                    : new UsageEntry(item.Name, item.FullName, ((FileInfo)item).Length, false));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // folder je nestao ili je zabranjen: ostaje ono što je pročitano
        }

        return [.. entries.OrderByDescending(e => e.Bytes).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)];
    }, stop);

    // bez rekurzije (duboka stabla), sa prekidom
    private static long SizeOf(DirectoryInfo directory, CancellationToken stop)
    {
        long total = 0;
        var pending = new Stack<DirectoryInfo>();
        pending.Push(directory);
        while (pending.Count > 0)
        {
            stop.ThrowIfCancellationRequested();
            var current = pending.Pop();
            try
            {
                foreach (var item in current.EnumerateFileSystemInfos("*", Plain))
                {
                    if (item is DirectoryInfo inner) pending.Push(inner);
                    else total += ((FileInfo)item).Length;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }

        return total;
    }

    /// <summary>"1.4 GB", "320 MB", "12 kB".</summary>
    public static string Size(long bytes)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        return bytes >= 1_000_000_000 ? (bytes / 1e9).ToString("0.0", culture) + " GB"
            : bytes >= 1_000_000 ? (bytes / 1e6).ToString("0", culture) + " MB"
            : bytes >= 1000 ? (bytes / 1e3).ToString("0", culture) + " kB"
            : bytes + " B";
    }
}
