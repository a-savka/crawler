using System.Collections.Concurrent;

namespace Lab13.Interfaces;

public interface ILoadBalancingStrategy
{
    int GetNextTarget(IEnumerable<int> workerIds, ConcurrentDictionary<int, int> activeTasks);
}
