namespace Lab13.Models;

public record UrlTask
{
    public string Url { get; init; } = string.Empty;
    public int Depth { get; init; }

    public UrlTask(string url, int depth)
    {
        Url = url;
        Depth = depth;
    }

    public UrlTask WithDepth(int depth)
    {
        return new UrlTask(Url, depth);
    }
}
