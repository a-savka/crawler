using Lab13.Core;
using Lab13.Infrastructure;

namespace Lab13;

internal static class Program
{
    private static readonly CancellationTokenSource GlobalCts = new();

    private static async Task<int> Main(string[] args)
    {
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Logger.Info("Program", "Interrupt received. Shutting down gracefully...");
            GlobalCts.Cancel();
        };

        var config = ParseArgs(args);

        if (config == null)
        {
            PrintHelp();
            return 1;
        }

        if (!config.IsValid())
        {
            Logger.Error("Program", "Arguments --url and --search are required.");
            PrintHelp();
            return 1;
        }

        Logger.Info("Program", $"Configuration: {config}");

        try
        {
            if (config.Benchmark)
            {
                Logger.Info("Program", "Benchmark mode enabled.");
                await RunBenchmarkAsync(config);
            }
            else
            {
                await RunCrawlAsync(config);
            }
        }
        catch (OperationCanceledException)
        {
            Logger.Info("Program", "Operation cancelled.");
        }

        return 0;
    }

    private static async Task RunCrawlAsync(Configuration config)
    {
        var perfMonitor = new PerformanceMonitor();
        var coordinator = new MasterCoordinator(config, perfMonitor, GlobalCts.Token);

        await coordinator.StartAsync();
        coordinator.PrintResults();
        perfMonitor.PrintReport();
    }

    private static async Task RunBenchmarkAsync(Configuration config)
    {
        var perfMonitor = new PerformanceMonitor();

        Logger.Info("Benchmark", "=== Running sequential mode ===");
        perfMonitor.Start();
        var sequentialCoordinator = new SequentialCoordinator(config, GlobalCts.Token);
        await sequentialCoordinator.StartAsync();
        sequentialCoordinator.PrintResults();
        perfMonitor.RecordRun("Sequential");

        Logger.Info("Benchmark", "=== Running parallel mode ===");
        var parallelCoordinator = new MasterCoordinator(config, perfMonitor, GlobalCts.Token);
        await parallelCoordinator.StartAsync();
        parallelCoordinator.PrintResults();
        perfMonitor.RecordRun("Parallel");

        perfMonitor.PrintReport();
    }

    private static Configuration? ParseArgs(string[] args)
    {
        if (args.Length == 0)
            return null;

        var config = new Configuration();

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--url":
                    config.Url = NextArg(args, ref i) ?? config.Url;
                    break;
                case "--depth":
                    if (int.TryParse(NextArg(args, ref i), out var depth))
                        config.Depth = depth;
                    break;
                case "--delay":
                    if (int.TryParse(NextArg(args, ref i), out var delay))
                        config.Delay = delay;
                    break;
                case "--search":
                    config.SearchText = NextArg(args, ref i) ?? config.SearchText;
                    break;
                case "--workers":
                    if (int.TryParse(NextArg(args, ref i), out var workers))
                        config.Workers = Math.Max(1, workers);
                    break;
                case "--strategy":
                    var strat = NextArg(args, ref i)?.ToLowerInvariant();
                    config.Strategy = strat switch
                    {
                        "leastloaded" => LoadBalancingStrategy.LeastLoaded,
                        _ => LoadBalancingStrategy.RoundRobin
                    };
                    break;
                case "--benchmark":
                    config.Benchmark = true;
                    break;
                case "--help":
                case "-h":
                    return null;
            }
        }

        return config;
    }

    private static string? NextArg(string[] args, ref int i)
    {
        if (i + 1 < args.Length)
        {
            i++;
            return args[i];
        }
        return null;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("Web Crawler - Distributed web data collection system");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  dotnet run -- [options]");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --url <url>         Starting URL for crawling (required)");
        Console.WriteLine("  --depth <n>         Maximum crawl depth (default: 3)");
        Console.WriteLine("  --delay <ms>        Delay between requests in ms (default: 200)");
        Console.WriteLine("  --search <text>     Text to search on pages (required)");
        Console.WriteLine("  --workers <n>       Number of parallel workers (default: 4)");
        Console.WriteLine("  --strategy <name>   Load balancing: roundrobin, leastloaded (default: roundrobin)");
        Console.WriteLine("  --benchmark         Run sequential and parallel comparison");
        Console.WriteLine("  --help, -h          Show this help message");
        Console.WriteLine();
        Console.WriteLine("Examples:");
        Console.WriteLine("  dotnet run -- --url https://example.com --search \"example\"");
        Console.WriteLine("  dotnet run -- --url https://example.com --search \"example\" --depth 2 --workers 8");
        Console.WriteLine("  dotnet run -- --url https://example.com --search \"example\" --benchmark");
    }
}
