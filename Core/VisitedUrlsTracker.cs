using System.Collections.Concurrent;
using Lab13.Infrastructure;

namespace Lab13.Core;

public class VisitedUrlsTracker
{
    private readonly ConcurrentDictionary<string, bool> _visited = new();

    public bool TryMarkVisited(string url)
    {
        if (string.IsNullOrEmpty(url))
            return false;

        return _visited.TryAdd(url, true);
    }

    public bool IsVisited(string url)
    {
        return _visited.ContainsKey(url);
    }

    public int Count => _visited.Count;

    public IReadOnlyCollection<string> GetVisitedUrls()
    {
        return _visited.Keys.ToList().AsReadOnly();
    }
}
