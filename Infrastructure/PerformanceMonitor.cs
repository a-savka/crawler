using System.Diagnostics;

namespace Lab13.Infrastructure;

public class PerformanceMonitor
{
    private readonly Stopwatch _stopwatch = new();
    private readonly Dictionary<string, TimeSpan> _runs = new();

    public void Start()
    {
        _stopwatch.Restart();
    }

    public void Stop()
    {
        _stopwatch.Stop();
    }

    public TimeSpan GetElapsed()
    {
        return _stopwatch.Elapsed;
    }

    public void RecordRun(string name)
    {
        _runs[name] = _stopwatch.Elapsed;
        _stopwatch.Reset();
    }

    public TimeSpan GetRunTime(string name)
    {
        return _runs.GetValueOrDefault(name, TimeSpan.Zero);
    }

    public double CalculateSpeedup(string baseline, string parallel)
    {
        var baselineTime = GetRunTime(baseline).TotalSeconds;
        var parallelTime = GetRunTime(parallel).TotalSeconds;

        if (parallelTime == 0) return 0;
        return baselineTime / parallelTime;
    }

    public double CalculateEfficiency(string baseline, string parallel, int workers)
    {
        var speedup = CalculateSpeedup(baseline, parallel);
        if (workers == 0) return 0;
        return speedup / workers;
    }

    public void PrintReport()
    {
        Console.WriteLine();
        Console.WriteLine("=== Performance Report ===");

        if (_runs.Count == 0)
        {
            Console.WriteLine("  No runs recorded.");
        }
        else
        {
            foreach (var (name, time) in _runs)
            {
                Console.WriteLine($"  {name,-12}: {time.TotalMilliseconds:F2} ms ({time.TotalSeconds:F2}s)");
            }

            if (_runs.ContainsKey("Sequential") && _runs.ContainsKey("Parallel"))
            {
                var speedup = CalculateSpeedup("Sequential", "Parallel");
                var workers = 4; // default
                var efficiency = CalculateEfficiency("Sequential", "Parallel", workers);

                Console.WriteLine();
                Console.WriteLine($"  Speedup:    {speedup:F2}x");
                Console.WriteLine($"  Efficiency: {efficiency:F2} ({efficiency * 100:F0}%)");
            }
        }
        Console.WriteLine("==========================");
        Console.WriteLine();
    }
}
