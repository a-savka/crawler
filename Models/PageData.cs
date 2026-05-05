namespace Lab13.Models;

public record PageData
{
    public string Url { get; init; } = string.Empty;
    public int Depth { get; init; }
    public string HtmlContent { get; init; } = string.Empty;
    public long DownloadTimeMs { get; init; }
}
