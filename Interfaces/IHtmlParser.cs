namespace Lab13.Interfaces;

public interface IHtmlParser
{
    List<string> ExtractLinks(string html);
    string ExtractText(string html);
    string? NormalizeUrl(string url, string baseUrl);
}
