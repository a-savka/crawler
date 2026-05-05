using System.Collections.Concurrent;
using System.Net;
using System.Text.RegularExpressions;
using Lab13.Infrastructure;
using Lab13.Interfaces;

namespace Lab13.Core;

public partial class HtmlParser : IHtmlParser
{
    private static readonly ConcurrentDictionary<string, Regex> RegexCache = new();

    private static Regex LinkRegex =>
        RegexCache.GetOrAdd("links", _ => new Regex(
            @"<a\s+[^>]*href=[""']([^""']+)[""']",
            RegexOptions.IgnoreCase | RegexOptions.Compiled));

    private static Regex TagRegex =>
        RegexCache.GetOrAdd("tags", _ => new Regex(
            @"<[^>]+>",
            RegexOptions.Compiled));

    private static readonly HashSet<string> InvalidSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "javascript:", "mailto:", "tel:", "data:", "vbscript:"
    };

    public List<string> ExtractLinks(string html)
    {
        var links = new List<string>();
        var matches = LinkRegex.Matches(html);

        foreach (Match match in matches)
        {
            if (match.Success && match.Groups.Count > 1)
            {
                var rawUrl = match.Groups[1].Value.Trim();
                if (IsValidLink(rawUrl))
                {
                    links.Add(rawUrl);
                }
            }
        }

        return links.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public string ExtractText(string html)
    {
        if (string.IsNullOrEmpty(html))
            return string.Empty;

        var text = TagRegex.Replace(html, " ");
        text = WebUtility.HtmlDecode(text);
        text = Regex.Replace(text, @"\s+", " ").Trim();
        return text;
    }

    public string? NormalizeUrl(string url, string baseUrl)
    {
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(baseUrl))
            return null;

        url = url.Trim();

        if (url.StartsWith('#') || url.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            if (Uri.TryCreate(new Uri(baseUrl), url, out var absoluteUri))
            {
                if (!IsAllowedScheme(absoluteUri.Scheme))
                    return null;

                return absoluteUri.ToString().TrimEnd('#');
            }
        }
        catch (UriFormatException)
        {
            Logger.Warning("HtmlParser", $"Failed to normalize URL: {url} (base: {baseUrl})");
        }

        return null;
    }

    private static bool IsValidLink(string url)
    {
        if (string.IsNullOrEmpty(url))
            return false;

        if (url.StartsWith('#'))
            return false;

        foreach (var scheme in InvalidSchemes)
        {
            if (url.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        return true;
    }

    private static bool IsAllowedScheme(string scheme)
    {
        return scheme.Equals("http", StringComparison.OrdinalIgnoreCase)
            || scheme.Equals("https", StringComparison.OrdinalIgnoreCase);
    }
}
