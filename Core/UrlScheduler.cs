using System.Collections.Concurrent;
using System.Collections;
using Lab13.Models;

namespace Lab13.Core;

public class UrlScheduler
{
    private readonly BlockingCollection<UrlTask> _taskQueue;

    public UrlScheduler(int? boundedCapacity = null)
    {
        _taskQueue = boundedCapacity.HasValue
            ? new BlockingCollection<UrlTask>(boundedCapacity.Value)
            : new BlockingCollection<UrlTask>();
    }

    public void Enqueue(UrlTask task)
    {
        if (task == null)
            throw new ArgumentNullException(nameof(task));

        _taskQueue.Add(task);
    }

    public bool TryDequeue(out UrlTask? task, int timeoutMs = 100)
    {
        return _taskQueue.TryTake(out task, timeoutMs);
    }

    public void CompleteAdding()
    {
        _taskQueue.CompleteAdding();
    }

    public bool IsCompleted => _taskQueue.IsCompleted;

    public int PendingCount => _taskQueue.Count;

    public void Reset()
    {
        if (!_taskQueue.IsCompleted)
        {
            while (_taskQueue.TryTake(out _)) { }
        }
    }
}
