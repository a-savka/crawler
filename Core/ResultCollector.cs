using System.Collections.Concurrent;
using Lab13.Models;

namespace Lab13.Core;

public class ResultCollector
{
    private readonly ConcurrentBag<string> _foundUrls = new();
    private readonly ConcurrentDictionary<string, SearchResult> _stats = new();

    private int _totalPages;
    private int _totalFound;
    private int _totalErrors;
    private long _totalProcessingTimeMs;
    private long _totalDownloadTimeMs;
    private int _totalLinksFound;

    public void AddFound(string url)
    {
        _foundUrls.Add(url);
        Interlocked.Increment(ref _totalFound);
    }

    public void AddStats(string url, SearchResult result)
    {
        _stats[url] = result;
        Interlocked.Increment(ref _totalPages);
        Interlocked.Add(ref _totalProcessingTimeMs, result.ProcessingTimeMs);
        Interlocked.Add(ref _totalLinksFound, result.Links.Count);

        if (result.TextFound)
        {
            AddFound(url);
        }
    }

    public void RecordError()
    {
        Interlocked.Increment(ref _totalErrors);
    }

    public void AddDownloadTime(long ms)
    {
        Interlocked.Add(ref _totalDownloadTimeMs, ms);
    }

    public List<string> GetFoundUrls()
    {
        return _foundUrls
            .AsParallel()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(url => url, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public IReadOnlyDictionary<string, SearchResult> GetStats()
    {
        return _stats;
    }

    public int TotalPagesProcessed => Volatile.Read(ref _totalPages);
    public int TotalFound => Volatile.Read(ref _totalFound);
    public int TotalErrors => Volatile.Read(ref _totalErrors);

    public long TotalProcessingTimeMs => Volatile.Read(ref _totalProcessingTimeMs);
    public long TotalDownloadTimeMs => Volatile.Read(ref _totalDownloadTimeMs);
    public int TotalLinksFound => Volatile.Read(ref _totalLinksFound);

    public double AverageProcessingTimeMs
    {
        get
        {
            var pages = TotalPagesProcessed;
            if (pages == 0) return 0;
            return (double)TotalProcessingTimeMs / pages;
        }
    }
}
