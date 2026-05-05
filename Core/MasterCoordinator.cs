using System.Collections.Concurrent;
using System.Diagnostics;
using Lab13.Infrastructure;
using Lab13.Models;

namespace Lab13.Core;

public class MasterCoordinator
{
    private readonly Configuration _config;
    private readonly VisitedUrlsTracker _visitedTracker;
    private readonly ResultCollector _resultCollector;
    private readonly UrlScheduler _urlScheduler;
    private readonly HeartbeatMonitor _heartbeatMonitor;
    private readonly CancellationTokenSource _cts;
    private readonly PerformanceMonitor _performanceMonitor;
    private WorkerPool? _workerPool;
    private long _tasksCurrentlyProcessing;

    public MasterCoordinator(
        Configuration config,
        PerformanceMonitor performanceMonitor,
        CancellationToken? externalToken = null)
    {
        _config = config;
        _performanceMonitor = performanceMonitor;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(externalToken ?? CancellationToken.None);
        _visitedTracker = new VisitedUrlsTracker();
        _resultCollector = new ResultCollector();
        _urlScheduler = new UrlScheduler();
        _heartbeatMonitor = new HeartbeatMonitor(_cts.Token, TimeSpan.FromSeconds(30));
    }

    public async Task StartAsync()
    {
        Logger.Info("Coordinator", $"Starting crawl: {_config.Url} (depth={_config.Depth}, workers={_config.Workers})");
        _performanceMonitor.Start();

        var initialTask = new UrlTask(_config.Url, _config.Depth);
        _urlScheduler.Enqueue(initialTask);

        _heartbeatMonitor.Start();

        _workerPool = new WorkerPool(_cts, (workerId, ct) =>
        {
            _heartbeatMonitor.RegisterWorker(workerId);

            var worker = new CrawlerWorker(
                workerId,
                _urlScheduler,
                _visitedTracker,
                _resultCollector,
                _config,
                ct,
                new ConcurrentDictionary<int, int>(),
                _heartbeatMonitor,
                OnTaskProcessingStarted,
                OnTaskProcessingCompleted
            );

            return worker.RunAsync();
        });

        _workerPool.Start(_config.Workers);

        await WaitForCompletionAsync();

        _urlScheduler.CompleteAdding();

        if (_workerPool != null)
        {
            await _workerPool.WaitAllAsync();
        }

        await _heartbeatMonitor.StopAsync();
        _cts.Cancel();

        _performanceMonitor.Stop();
    }

    private void OnTaskProcessingStarted()
    {
        Interlocked.Increment(ref _tasksCurrentlyProcessing);
    }

    private void OnTaskProcessingCompleted()
    {
        Interlocked.Decrement(ref _tasksCurrentlyProcessing);
    }

    private async Task WaitForCompletionAsync()
    {
        var idleCounter = 0;
        var maxIdleCycles = 20;
        var idleCheckInterval = TimeSpan.FromMilliseconds(200);
        var lastProcessedCount = 0;
        var timeout = TimeSpan.FromMinutes(5);
        var sw = Stopwatch.StartNew();

        while (!_cts.Token.IsCancellationRequested && sw.Elapsed < timeout)
        {
            await Task.Delay(idleCheckInterval, _cts.Token);

            if (_urlScheduler.IsCompleted && _workerPool!.AllCompleted)
            {
                Logger.Info("Coordinator", "All workers completed and queue is empty.");
                break;
            }

            var currentProcessed = _resultCollector.TotalPagesProcessed;
            var processingNow = Interlocked.Read(ref _tasksCurrentlyProcessing);

            if (_urlScheduler.PendingCount == 0
                && currentProcessed == lastProcessedCount
                && processingNow == 0)
            {
                idleCounter++;
                if (idleCounter >= maxIdleCycles)
                {
                    Logger.Info("Coordinator", $"No new work for {idleCounter * idleCheckInterval.TotalMilliseconds:F0}ms, completing.");
                    _urlScheduler.CompleteAdding();
                    break;
                }
            }
            else
            {
                idleCounter = 0;
                lastProcessedCount = currentProcessed;
            }
        }

        if (sw.Elapsed >= timeout)
        {
            Logger.Warning("Coordinator", "Timeout reached, forcing completion.");
            _urlScheduler.CompleteAdding();
        }
    }

    public List<string> GetResults()
    {
        return _resultCollector.GetFoundUrls();
    }

    public void PrintResults()
    {
        var foundUrls = GetResults();
        var elapsed = _performanceMonitor.GetElapsed();
        var totalPages = _resultCollector.TotalPagesProcessed;
        var avgTime = _resultCollector.AverageProcessingTimeMs;
        var totalDownloadMs = _resultCollector.TotalDownloadTimeMs;
        var totalLinks = _resultCollector.TotalLinksFound;

        Console.WriteLine();
        Console.WriteLine("=== Crawl Results ===");
        Console.WriteLine($"  Start URL: {_config.Url}");
        Console.WriteLine($"  Max depth: {_config.Depth}");
        Console.WriteLine($"  Search text: \"{_config.SearchText}\"");
        Console.WriteLine($"  Workers: {_config.Workers}");
        Console.WriteLine();
        Console.WriteLine($"  Pages visited:     {_visitedTracker.Count}");
        Console.WriteLine($"  Pages processed:   {totalPages}");
        Console.WriteLine($"  Pages with matches: {_resultCollector.TotalFound}");
        Console.WriteLine($"  Links discovered:  {totalLinks}");
        Console.WriteLine($"  Errors:            {_resultCollector.TotalErrors}");
        Console.WriteLine();
        Console.WriteLine($"  Total time:        {elapsed.TotalSeconds:F2}s");
        Console.WriteLine($"  Download time:     {TimeSpan.FromMilliseconds(totalDownloadMs).TotalSeconds:F2}s");
        Console.WriteLine($"  Avg page time:     {avgTime:F0}ms");
        if (totalPages > 0)
        {
            Console.WriteLine($"  Pages per second:  {totalPages / elapsed.TotalSeconds:F1}");
        }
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

    public int GetVisitedCount() => _visitedTracker.Count;
    public int GetFoundCount() => _resultCollector.TotalFound;
    public int GetProcessedCount() => _resultCollector.TotalPagesProcessed;
    public int GetErrorCount() => _resultCollector.TotalErrors;
}
