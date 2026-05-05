using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http;
using Lab13.Core;
using Lab13.Infrastructure;
using Lab13.Models;
using Lab13.Pipeline;

namespace Lab13.Core;

public class CrawlerWorker
{
    private readonly int _workerId;
    private readonly UrlScheduler _scheduler;
    private readonly VisitedUrlsTracker _visitedTracker;
    private readonly ResultCollector _resultCollector;
    private readonly Configuration _config;
    private readonly CancellationToken _cancellationToken;
    private readonly HtmlParser _htmlParser;
    private readonly HttpClient _httpClient;
    private readonly ConcurrentDictionary<int, int> _activeTasks;
    private readonly HeartbeatMonitor? _heartbeatMonitor;
    private readonly Action? _onTaskProcessingStarted;
    private readonly Action? _onTaskProcessingCompleted;

    private static long _totalProcessed;
    private static long _totalFound;
    private static long _totalErrors;

    public CrawlerWorker(
        int workerId,
        UrlScheduler scheduler,
        VisitedUrlsTracker visitedTracker,
        ResultCollector resultCollector,
        Configuration config,
        CancellationToken cancellationToken,
        ConcurrentDictionary<int, int> activeTasks,
        HeartbeatMonitor? heartbeatMonitor = null,
        Action? onTaskProcessingStarted = null,
        Action? onTaskProcessingCompleted = null)
    {
        _workerId = workerId;
        _scheduler = scheduler;
        _visitedTracker = visitedTracker;
        _resultCollector = resultCollector;
        _config = config;
        _cancellationToken = cancellationToken;
        _activeTasks = activeTasks;
        _heartbeatMonitor = heartbeatMonitor;
        _onTaskProcessingStarted = onTaskProcessingStarted;
        _onTaskProcessingCompleted = onTaskProcessingCompleted;
        _htmlParser = new HtmlParser();
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    public async Task RunAsync()
    {
        Logger.Info($"Worker-{_workerId}", "Started");

        var processingCount = 0;
        var baseUrl = _config.Url;

        while (!_cancellationToken.IsCancellationRequested && !_scheduler.IsCompleted)
        {
            if (_scheduler.TryDequeue(out var task, 100))
            {
                if (task == null || task.Depth <= 0)
                    continue;

                _visitedTracker.TryMarkVisited(task.Url);

                _onTaskProcessingStarted?.Invoke();
                Interlocked.Increment(ref processingCount);
                _activeTasks.AddOrUpdate(_workerId, 1, (_, v) => v + 1);
                RecordActivity();

                try
                {
                    await ProcessTaskAsync(task, baseUrl);
                }
                catch (OperationCanceledException)
                {
                    Logger.Info($"Worker-{_workerId}", "Cancelled");
                    break;
                }
                catch (Exception ex)
                {
                    Logger.Error($"Worker-{_workerId}", $"Error processing {task.Url}: {ex.Message}");
                    _resultCollector.RecordError();
                    Interlocked.Increment(ref _totalErrors);
                }
                finally
                {
                    _activeTasks.AddOrUpdate(_workerId, 0, (_, v) => Math.Max(0, v - 1));
                    Interlocked.Decrement(ref processingCount);
                    _onTaskProcessingCompleted?.Invoke();
                }
            }
        }

        Logger.Info($"Worker-{_workerId}", $"Stopped (processed {Interlocked.Read(ref _totalProcessed)} pages)");
    }

    private async Task ProcessTaskAsync(UrlTask task, string baseUrl)
    {
        var normalizedBaseUrl = NormalizeBase(baseUrl);

        var pipeline = new ProcessingPipeline(
            _httpClient,
            _htmlParser,
            _config.SearchText,
            _config.Delay,
            _cancellationToken,
            onLinksFound: (url, links) => EnqueueNewLinks(links, task.Depth, normalizedBaseUrl),
            onResult: (result) => HandleResult(result)
        );

        await pipeline.PostAsync(task.Url);
        await pipeline.WaitCompletionAsync();
    }

    private Task EnqueueNewLinks(List<string> links, int currentDepth, string normalizedBaseUrl)
    {
        var newDepth = currentDepth - 1;

        if (newDepth <= 0 || string.IsNullOrEmpty(normalizedBaseUrl))
            return Task.CompletedTask;

        var enqueued = 0;

        foreach (var rawLink in links)
        {
            var normalizedUrl = _htmlParser.NormalizeUrl(rawLink, normalizedBaseUrl);
            if (normalizedUrl == null)
                continue;

            if (!_visitedTracker.IsVisited(normalizedUrl))
            {
                if (_visitedTracker.TryMarkVisited(normalizedUrl))
                {
                    _scheduler.Enqueue(new UrlTask(normalizedUrl, newDepth));
                    enqueued++;
                }
            }
        }

        if (enqueued > 0)
        {
            Logger.Info($"Worker-{_workerId}", $"Enqueued {enqueued} new links at depth {newDepth}");
        }

        return Task.CompletedTask;
    }

    private Task HandleResult(SearchResult result)
    {
        _resultCollector.AddDownloadTime(result.DownloadTimeMs);
        _resultCollector.AddStats(result.Url, result);
        Interlocked.Increment(ref _totalProcessed);

        if (result.TextFound)
        {
            Interlocked.Increment(ref _totalFound);
            Logger.Info($"Worker-{_workerId}", $"FOUND text at: {result.Url}");
        }

        return Task.CompletedTask;
    }

    private void RecordActivity()
    {
        _heartbeatMonitor?.RecordActivity(_workerId);
    }

    public static long GetTotalProcessed() => Interlocked.Read(ref _totalProcessed);
    public static long GetTotalFound() => Interlocked.Read(ref _totalFound);
    public static long GetTotalErrors() => Interlocked.Read(ref _totalErrors);

    public static void ResetCounters()
    {
        Interlocked.Exchange(ref _totalProcessed, 0);
        Interlocked.Exchange(ref _totalFound, 0);
        Interlocked.Exchange(ref _totalErrors, 0);
    }

    private static string NormalizeBase(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return $"{uri.Scheme}://{uri.Authority}/";
        }
        return url;
    }
}
