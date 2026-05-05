namespace Lab13.Models;

public record ParsedPage
{
    public string Url { get; init; } = string.Empty;
    public int Depth { get; init; }
    public List<string> Links { get; init; } = new();
    public string TextContent { get; init; } = string.Empty;
    public long DownloadTimeMs { get; init; }
    public int ContentLength { get; init; }
}
