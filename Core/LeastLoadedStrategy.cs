using System.Collections.Concurrent;
using Lab13.Interfaces;

namespace Lab13.Core;

public class LeastLoadedStrategy : ILoadBalancingStrategy
{
    public int GetNextTarget(IEnumerable<int> workerIds, ConcurrentDictionary<int, int> activeTasks)
    {
        var ids = workerIds.ToList();
        if (ids.Count == 0)
            return -1;

        return ids
            .OrderBy(id => activeTasks.GetValueOrDefault(id, 0))
            .First();
    }
}
