namespace Lab13.Models;

public record SearchResult
{
    public string Url { get; init; } = string.Empty;
    public int Depth { get; init; }
    public bool TextFound { get; init; }
    public long ProcessingTimeMs { get; init; }
    public long DownloadTimeMs { get; init; }
    public int ContentLength { get; init; }
    public List<string> Links { get; init; } = new();
}
