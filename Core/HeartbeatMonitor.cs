using System.Collections.Concurrent;
using Lab13.Infrastructure;

namespace Lab13.Core;

public class HeartbeatMonitor
{
    private readonly ConcurrentDictionary<int, DateTime> _lastActivity = new();
    private readonly TimeSpan _timeout;
    private readonly CancellationToken _cancellationToken;
    private Task? _monitorTask;
    private readonly HashSet<int> _registeredWorkers = new();
    private readonly object _lock = new();

    public HeartbeatMonitor(CancellationToken cancellationToken, TimeSpan? timeout = null)
    {
        _cancellationToken = cancellationToken;
        _timeout = timeout ?? TimeSpan.FromSeconds(30);
    }

    public void RegisterWorker(int workerId)
    {
        lock (_lock)
        {
            _registeredWorkers.Add(workerId);
        }
        RecordActivity(workerId);
    }

    public void UnregisterWorker(int workerId)
    {
        lock (_lock)
        {
            _registeredWorkers.Remove(workerId);
        }
        _lastActivity.TryRemove(workerId, out _);
    }

    public void RecordActivity(int workerId)
    {
        _lastActivity[workerId] = DateTime.UtcNow;
    }

    public void Start()
    {
        _monitorTask = Task.Run(async () =>
        {
            var checkInterval = TimeSpan.FromSeconds(5);

            while (!_cancellationToken.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(checkInterval, _cancellationToken);
                    CheckWorkers();
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }
        }, _cancellationToken);
    }

    public async Task StopAsync()
    {
        if (_monitorTask != null)
        {
            try
            {
                await _monitorTask.WaitAsync(TimeSpan.FromSeconds(2));
            }
            catch (OperationCanceledException)
            {
            }
            catch (TimeoutException)
            {
            }
        }
    }

    private void CheckWorkers()
    {
        var now = DateTime.UtcNow;

        lock (_lastActivity)
        {
            foreach (var (workerId, lastTime) in _lastActivity)
            {
                var elapsed = now - lastTime;

                if (elapsed > _timeout)
                {
                    Logger.Warning("Heartbeat",
                        $"Worker-{workerId} appears stalled (no activity for {elapsed.TotalSeconds:F1}s)");
                }
            }
        }
    }

    public DateTime? GetLastActivity(int workerId)
    {
        return _lastActivity.TryGetValue(workerId, out var time) ? time : null;
    }

    public IReadOnlyCollection<int> GetActiveWorkers()
    {
        var now = DateTime.UtcNow;

        lock (_lastActivity)
        {
            return _lastActivity
                .Where(kvp => (now - kvp.Value) < _timeout)
                .Select(kvp => kvp.Key)
                .ToList()
                .AsReadOnly();
        }
    }
}
