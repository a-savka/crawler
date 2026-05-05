using System.Collections.Concurrent;
using Lab13.Interfaces;

namespace Lab13.Core;

public class RoundRobinStrategy : ILoadBalancingStrategy
{
    private int _currentIndex;

    public int GetNextTarget(IEnumerable<int> workerIds, ConcurrentDictionary<int, int> activeTasks)
    {
        var ids = workerIds.ToList();
        if (ids.Count == 0)
            return -1;

        var index = Interlocked.Increment(ref _currentIndex) - 1;
        return ids[index % ids.Count];
    }
}
