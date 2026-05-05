namespace Lab13.Core;

public enum LoadBalancingStrategy
{
    RoundRobin,
    LeastLoaded
}

public class Configuration
{
    public string Url { get; set; } = string.Empty;
    public int Depth { get; set; } = 3;
    public int Delay { get; set; } = 200;
    public string SearchText { get; set; } = string.Empty;
    public int Workers { get; set; } = 4;
    public LoadBalancingStrategy Strategy { get; set; } = LoadBalancingStrategy.RoundRobin;
    public bool Benchmark { get; set; } = false;

    public bool IsValid()
    {
        return !string.IsNullOrEmpty(Url) && !string.IsNullOrEmpty(SearchText);
    }

    public override string ToString()
    {
        return $"Url={Url}, Depth={Depth}, Delay={Delay}ms, Search=\"{SearchText}\", Workers={Workers}, Strategy={Strategy}";
    }
}
