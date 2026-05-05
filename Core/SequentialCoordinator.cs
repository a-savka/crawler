using System.Diagnostics;
using System.Net.Http;
using Lab13.Infrastructure;
using Lab13.Models;

namespace Lab13.Core;

public class SequentialCoordinator
{
    private readonly Configuration _config;
    private readonly VisitedUrlsTracker _visitedTracker;
    private readonly ResultCollector _resultCollector;
    private readonly Queue<UrlTask> _taskQueue;
    private readonly HtmlParser _htmlParser;
    private readonly HttpClient _httpClient;
    private readonly CancellationToken _cancellationToken;

    public SequentialCoordinator(Configuration config, CancellationToken? token = null)
    {
        _config = config;
        _cancellationToken = token ?? CancellationToken.None;
        _visitedTracker = new VisitedUrlsTracker();
        _resultCollector = new ResultCollector();
        _taskQueue = new Queue<UrlTask>();
        _htmlParser = new HtmlParser();
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    }

    public async Task StartAsync()
    {
        Logger.Info("Sequential", $"Starting sequential crawl: {_config.Url} (depth={_config.Depth})");

        _taskQueue.Enqueue(new UrlTask(_config.Url, _config.Depth));
        _visitedTracker.TryMarkVisited(_config.Url);

        while (_taskQueue.Count > 0)
        {
            var task = _taskQueue.Dequeue();

            if (task.Depth <= 0)
                continue;

            try
            {
                await ProcessTaskAsync(task);
            }
            catch (HttpRequestException ex)
            {
                Logger.Warning("Sequential", $"Failed to download {task.Url}: {ex.Message}");
                _resultCollector.RecordError();
            }
            catch (TaskCanceledException)
            {
                Logger.Info("Sequential", "Cancelled.");
                break;
            }
        }
    }

    private async Task ProcessTaskAsync(UrlTask task)
    {
        var sw = Stopwatch.StartNew();

        await Task.Delay(_config.Delay, _cancellationToken);

        var response = await _httpClient.GetAsync(task.Url, _cancellationToken);
        response.EnsureSuccessStatusCode();

        var html = await response.Content.ReadAsStringAsync(_cancellationToken);
        sw.Stop();

        var downloadTimeMs = sw.ElapsedMilliseconds;

        Logger.Info("Sequential", $"Downloaded: {task.Url} ({downloadTimeMs}ms, {html.Length} bytes)");

        var links = _htmlParser.ExtractLinks(html);
        var text = _htmlParser.ExtractText(html);
        var found = text.Contains(_config.SearchText, StringComparison.OrdinalIgnoreCase);

        var searchResult = new SearchResult
        {
            Url = task.Url,
            Depth = task.Depth,
            TextFound = found,
            ProcessingTimeMs = downloadTimeMs,
            DownloadTimeMs = downloadTimeMs,
            ContentLength = html.Length,
            Links = links
        };

        _resultCollector.AddDownloadTime(downloadTimeMs);

        _resultCollector.AddStats(task.Url, searchResult);

        if (found)
        {
            Logger.Info("Sequential", $"FOUND text at: {task.Url}");
        }

        if (links.Count > 0 && task.Depth > 1)
        {
            var enqueued = 0;
            var normalizedBaseUrl = NormalizeBase(task.Url);

            foreach (var rawLink in links)
            {
                var normalizedUrl = _htmlParser.NormalizeUrl(rawLink, normalizedBaseUrl);
                if (normalizedUrl != null && _visitedTracker.TryMarkVisited(normalizedUrl))
                {
                    _taskQueue.Enqueue(new UrlTask(normalizedUrl, task.Depth - 1));
                    enqueued++;
                }
            }

            if (enqueued > 0)
            {
                Logger.Info("Sequential", $"Enqueued {enqueued} new links at depth {task.Depth - 1}");
            }
        }
    }

    private static string NormalizeBase(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return $"{uri.Scheme}://{uri.Authority}/";
        }
        return url;
    }

    public void PrintResults()
    {
        var foundUrls = _resultCollector.GetFoundUrls();

        Console.WriteLine();
        Console.WriteLine("=== Sequential Crawl Results ===");
        Console.WriteLine($"  Start URL: {_config.Url}");
        Console.WriteLine($"  Max depth: {_config.Depth}");
        Console.WriteLine($"  Search text: \"{_config.SearchText}\"");
        Console.WriteLine();
        Console.WriteLine($"  Pages visited:     {_visitedTracker.Count}");
        Console.WriteLine($"  Pages processed:   {_resultCollector.TotalPagesProcessed}");
        Console.WriteLine($"  Pages with matches: {_resultCollector.TotalFound}");
        Console.WriteLine($"  Links discovered:  {_resultCollector.TotalLinksFound}");
        Console.WriteLine($"  Errors:            {_resultCollector.TotalErrors}");
        Console.WriteLine();
        Console.WriteLine($"  Avg page time:     {_resultCollector.AverageProcessingTimeMs:F0}ms");
        Console.WriteLine($"  Download time:     {TimeSpan.FromMilliseconds(_resultCollector.TotalDownloadTimeMs).TotalSeconds:F2}s");
        Console.WriteLine();

        if (foundUrls.Count > 0)
        {
            Console.WriteLine($"URLs containing \"{_config.SearchText}\":");
            foreach (var url in foundUrls)
            {
                Console.WriteLine($"  {url}");
            }
        }
        else
        {
            Console.WriteLine($"No pages found containing \"{_config.SearchText}\".");
        }

        Console.WriteLine();
    }
}
