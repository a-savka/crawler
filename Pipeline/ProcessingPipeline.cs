using System.Diagnostics;
using System.Net.Http;
using System.Threading.Tasks.Dataflow;
using Lab13.Infrastructure;
using Lab13.Interfaces;
using Lab13.Models;

namespace Lab13.Pipeline;

public class ProcessingPipeline : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly IHtmlParser _htmlParser;
    private readonly string _searchText;
    private readonly int _delayMs;
    private readonly CancellationToken _cancellationToken;

    private readonly TransformBlock<string, PageData> _downloadBlock;
    private readonly TransformBlock<PageData, ParsedPage> _parseBlock;
    private readonly TransformBlock<ParsedPage, SearchResult> _searchBlock;
    private readonly ActionBlock<SearchResult> _outputBlock;

    private readonly Func<string, List<string>, Task>? _onLinksFound;
    private readonly Func<SearchResult, Task>? _onResult;

    public ProcessingPipeline(
        HttpClient httpClient,
        IHtmlParser htmlParser,
        string searchText,
        int delayMs,
        CancellationToken cancellationToken,
        Func<string, List<string>, Task>? onLinksFound = null,
        Func<SearchResult, Task>? onResult = null)
    {
        _httpClient = httpClient;
        _htmlParser = htmlParser;
        _searchText = searchText;
        _delayMs = delayMs;
        _cancellationToken = cancellationToken;
        _onLinksFound = onLinksFound;
        _onResult = onResult;

        _downloadBlock = new TransformBlock<string, PageData>(
            async url => await DownloadAsync(url),
            new ExecutionDataflowBlockOptions
            {
                MaxDegreeOfParallelism = 1,
                CancellationToken = _cancellationToken,
                BoundedCapacity = DataflowBlockOptions.Unbounded
            });

        _parseBlock = new TransformBlock<PageData, ParsedPage>(
            page => ParsePage(page),
            new ExecutionDataflowBlockOptions
            {
                MaxDegreeOfParallelism = 1,
                CancellationToken = _cancellationToken,
                BoundedCapacity = DataflowBlockOptions.Unbounded
            });

        _searchBlock = new TransformBlock<ParsedPage, SearchResult>(
            page => SearchText(page),
            new ExecutionDataflowBlockOptions
            {
                MaxDegreeOfParallelism = 1,
                CancellationToken = _cancellationToken,
                BoundedCapacity = DataflowBlockOptions.Unbounded
            });

        _outputBlock = new ActionBlock<SearchResult>(
            async result => await HandleResult(result),
            new ExecutionDataflowBlockOptions
            {
                MaxDegreeOfParallelism = 1,
                CancellationToken = _cancellationToken,
                BoundedCapacity = DataflowBlockOptions.Unbounded
            });

        _downloadBlock.LinkTo(_parseBlock, new DataflowLinkOptions { PropagateCompletion = true });
        _parseBlock.LinkTo(_searchBlock, new DataflowLinkOptions { PropagateCompletion = true });
        _searchBlock.LinkTo(_outputBlock, new DataflowLinkOptions { PropagateCompletion = true });
    }

    public async Task PostAsync(string url)
    {
        await _downloadBlock.SendAsync(url, _cancellationToken);
    }

    public async Task WaitCompletionAsync()
    {
        _downloadBlock.Complete();
        await _outputBlock.Completion;
    }

    public int PendingCount => _downloadBlock.InputCount;

    public int ProcessedCount => _outputBlock.InputCount;

    private async Task<PageData> DownloadAsync(string url)
    {
        var sw = Stopwatch.StartNew();

        try
        {
            await Task.Delay(_delayMs, _cancellationToken);

            var response = await _httpClient.GetAsync(url, _cancellationToken);
            response.EnsureSuccessStatusCode();

            var html = await response.Content.ReadAsStringAsync(_cancellationToken);
            sw.Stop();

            Logger.Info("Pipeline", $"Downloaded: {url} ({sw.ElapsedMilliseconds}ms, {html.Length} bytes)");

            return new PageData
            {
                Url = url,
                Depth = 0,
                HtmlContent = html,
                DownloadTimeMs = sw.ElapsedMilliseconds
            };
        }
        catch (HttpRequestException ex)
        {
            sw.Stop();
            Logger.Warning("Pipeline", $"Failed to download {url}: {ex.Message}");
            return new PageData
            {
                Url = url,
                Depth = 0,
                HtmlContent = string.Empty,
                DownloadTimeMs = sw.ElapsedMilliseconds
            };
        }
        catch (TaskCanceledException)
        {
            sw.Stop();
            Logger.Warning("Pipeline", $"Download cancelled: {url}");
            return new PageData
            {
                Url = url,
                Depth = 0,
                HtmlContent = string.Empty,
                DownloadTimeMs = sw.ElapsedMilliseconds
            };
        }
    }

    private ParsedPage ParsePage(PageData pageData)
    {
        var links = string.IsNullOrEmpty(pageData.HtmlContent)
            ? new List<string>()
            : _htmlParser.ExtractLinks(pageData.HtmlContent);

        var text = string.IsNullOrEmpty(pageData.HtmlContent)
            ? string.Empty
            : _htmlParser.ExtractText(pageData.HtmlContent);

        Logger.Info("Pipeline", $"Parsed: {pageData.Url} ({links.Count} links, {text.Length} chars)");

        return new ParsedPage
        {
            Url = pageData.Url,
            Depth = pageData.Depth,
            Links = links,
            TextContent = text,
            DownloadTimeMs = pageData.DownloadTimeMs,
            ContentLength = pageData.HtmlContent.Length
        };
    }

    private SearchResult SearchText(ParsedPage page)
    {
        var sw = Stopwatch.StartNew();

        var found = !string.IsNullOrEmpty(_searchText)
            && page.TextContent.Contains(_searchText, StringComparison.OrdinalIgnoreCase);

        sw.Stop();

        Logger.Info("Pipeline", $"Search: {page.Url} -> {(found ? "FOUND" : "not found")}");

        return new SearchResult
        {
            Url = page.Url,
            Depth = page.Depth,
            TextFound = found,
            ProcessingTimeMs = sw.ElapsedMilliseconds,
            DownloadTimeMs = page.DownloadTimeMs,
            ContentLength = page.ContentLength,
            Links = page.Links
        };
    }

    private async Task HandleResult(SearchResult result)
    {
        if (_onResult != null)
        {
            await _onResult(result);
        }

        if (result.Links.Count > 0 && _onLinksFound != null)
        {
            await _onLinksFound(result.Url, result.Links);
        }
    }

    public void Dispose()
    {
        _downloadBlock.Complete();
    }
}
