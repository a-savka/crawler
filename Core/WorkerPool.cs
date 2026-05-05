using System.Collections.Concurrent;
using Lab13.Infrastructure;

namespace Lab13.Core;

public class WorkerPool
{
    private readonly List<Task> _workers = new();
    private readonly CancellationTokenSource _cts;
    private readonly Func<int, CancellationToken, Task> _workerFactory;
    private long _activeWorkers;

    public WorkerPool(CancellationTokenSource cts, Func<int, CancellationToken, Task> workerFactory)
    {
        _cts = cts;
        _workerFactory = workerFactory;
    }

    public void Start(int count)
    {
        _workers.Clear();

        for (int i = 0; i < count; i++)
        {
            var workerId = i;
            var task = Task.Run(async () =>
            {
                Interlocked.Increment(ref _activeWorkers);
                try
                {
                    Logger.Info("WorkerPool", $"Worker-{workerId} starting");
                    await _workerFactory(workerId, _cts.Token);
                }
                finally
                {
                    Interlocked.Decrement(ref _activeWorkers);
                    Logger.Info("WorkerPool", $"Worker-{workerId} stopped (active: {Interlocked.Read(ref _activeWorkers)})");
                }
            }, _cts.Token);

            _workers.Add(task);
        }

        Logger.Info("WorkerPool", $"Started {count} workers");
    }

    public async Task WaitAllAsync()
    {
        await Task.WhenAll(_workers);
    }

    public void Cancel()
    {
        if (!_cts.IsCancellationRequested)
        {
            Logger.Info("WorkerPool", "Cancelling all workers");
            _cts.Cancel();
        }
    }

    public int ActiveWorkers => (int)Interlocked.Read(ref _activeWorkers);

    public int TotalWorkers => _workers.Count;

    public bool AllCompleted => _workers.All(t => t.IsCompleted);
}
