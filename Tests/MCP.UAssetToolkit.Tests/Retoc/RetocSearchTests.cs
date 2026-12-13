using System.Text;
using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Models;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using Xunit;
using Xunit.Sdk;

namespace MCP.UAssetToolkit.Tests;

public sealed class RetocSearchTests
{
    private const string MissingUtoc = "missing.utoc";
    [Fact]
    public async Task StreamedSearchReachesResultsBeyondTheOldOutputCapAndPaginates()
    {
        RequireWindows();
        var root = CreateRoot();
        try
        {
            var input = Path.Combine(root, "input.utoc");
            await File.WriteAllTextAsync(input, "fake", TestContext.Current.CancellationToken);
            var arguments = Path.Combine(root, "args.txt");
            var helper = CreateHelper(root, $"> \"{arguments}\" echo %*\r\nfor /L %%i in (1,1,9000) do echo Record-%%i\r\necho Rare-Needle\r\n");
            var options = new RetocOptions { RetocPath = helper, TimeoutSeconds = 30 };

            using var response = JsonDocument.Parse(await RetocTools.SearchIoStoreEntriesAsync(input, "needle", options: options, cancellationToken: TestContext.Current.CancellationToken));
            Assert.True(response.RootElement.GetProperty("success").GetBoolean());
            var found = response.RootElement.GetProperty("data");
            Assert.Equal(1, found.GetProperty("totalCount").GetInt64());
            Assert.Equal("Rare-Needle", found.GetProperty("entries")[0].GetString());
            Assert.False(found.GetProperty("hasMore").GetBoolean());

            using var page = JsonDocument.Parse(await RetocTools.SearchIoStoreEntriesAsync(input, "record", offset: 8000, limit: 2, options: options, cancellationToken: TestContext.Current.CancellationToken));
            var data = page.RootElement.GetProperty("data");
            Assert.Equal(9000, data.GetProperty("totalCount").GetInt64());
            Assert.Equal(new[] { "Record-8001", "Record-8002" }, data.GetProperty("entries").EnumerateArray().Select(item => item.GetString()));
            Assert.True(data.GetProperty("hasMore").GetBoolean());
            Assert.Equal(8002, data.GetProperty("nextOffset").GetInt64());
            var captured = await File.ReadAllTextAsync(arguments, TestContext.Current.CancellationToken);
            Assert.Contains("list", captured);
            Assert.Contains("--path", captured);
            Assert.Contains(input, captured);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task PageReaderSkipsOversizedLinesAndSupportsCrLfAndBoundaryOffsets()
    {
        var longLine = new string('x', 4097);
        var exactLine = new string('e', 4096);
        var input = $"Alpha\r\n{longLine}\n{exactLine}\r\nBeta";
        using var reader = new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes(input)));
        var page = await RetocService.ReadEntryPageAsync(reader, null, 1, 2);
        Assert.Equal(3, page.TotalCount);
        Assert.Equal(1, page.OversizedLineCount);
        Assert.Equal(new[] { exactLine, "Beta" }, page.Entries);
        Assert.False(page.HasMore);
        Assert.Equal(3, page.NextOffset);

        using var largeOffsetReader = new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes(input)));
        var beyond = await RetocService.ReadEntryPageAsync(largeOffsetReader, "a", long.MaxValue, 25);
        Assert.Empty(beyond.Entries);
        Assert.False(beyond.HasMore);
        Assert.Equal(long.MaxValue, beyond.NextOffset);
    }

    [Fact]
    public async Task ResponseBudgetKeepsFirstUnreadEntryForNextPage()
    {
        var input = string.Join("\n", Enumerable.Range(0, 40).Select(index => $"{index:D2}:" + new string('x', 2045)));
        using var firstReader = new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes(input)));
        var first = await RetocService.ReadEntryPageAsync(firstReader, null, 0, 100);
        Assert.True(first.ResponseLimitReached);
        Assert.True(first.HasMore);
        Assert.InRange(first.Count, 1, 39);
        Assert.Equal(first.Count, first.NextOffset);
        Assert.Equal(40, first.TotalCount);
        using var secondReader = new StreamReader(new MemoryStream(Encoding.UTF8.GetBytes(input)));
        var second = await RetocService.ReadEntryPageAsync(secondReader, null, first.NextOffset, 100);
        Assert.StartsWith($"{first.Count:D2}:", second.Entries[0]);
    }

    [Fact]
    public async Task EncryptedSearchIsRejectedBeforeHelperCanEmitKeyFragments()
    {
        RequireWindows();
        var root = CreateRoot();
        try
        {
            var marker = Path.Combine(root, "ran.txt");
            var helper = CreateHelper(root, $"> \"{marker}\" echo ran\r\necho split-key-part\r\n");
            var input = Path.Combine(root, "input.utoc");
            await File.WriteAllTextAsync(input, "fake", TestContext.Current.CancellationToken);
            const string key = "split-key-part-secret";
            using var response = JsonDocument.Parse(await RetocTools.SearchIoStoreEntriesAsync(input, options: new() { RetocPath = helper, AesKey = key }, cancellationToken: TestContext.Current.CancellationToken));
            Assert.False(response.RootElement.GetProperty("success").GetBoolean());
            Assert.Contains("inspect_iostore", response.RootElement.GetProperty("error").GetString());
            Assert.DoesNotContain(key, response.RootElement.ToString());
            Assert.False(File.Exists(marker));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task SearchValidatesBoundsOptionsAndPreCancelledRequests()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RetocService.SearchEntriesAsync(MissingUtoc, cancellationToken: cancelled.Token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => RetocService.SearchEntriesAsync(MissingUtoc, cancellationToken: TestContext.Current.CancellationToken, offset: -1));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => RetocService.SearchEntriesAsync(MissingUtoc, cancellationToken: TestContext.Current.CancellationToken, limit: 0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => RetocService.SearchEntriesAsync(MissingUtoc, cancellationToken: TestContext.Current.CancellationToken, limit: 101));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => RetocService.SearchEntriesAsync(MissingUtoc, cancellationToken: TestContext.Current.CancellationToken, query: new string('x', 1025)));
        await Assert.ThrowsAsync<ArgumentException>(() => RetocService.SearchEntriesAsync(MissingUtoc, cancellationToken: TestContext.Current.CancellationToken, options: new() { ListHash = true }));
    }

    [Fact]
    public async Task SearchStopsTimedOutHelperAndReportsStructuredFailure()
    {
        RequireWindows();
        var root = CreateRoot();
        try
        {
            var input = Path.Combine(root, "input.utoc");
            await File.WriteAllTextAsync(input, "fake", TestContext.Current.CancellationToken);
            var helper = CreateHelper(root, ":loop\r\ngoto loop\r\n");
            using var response = JsonDocument.Parse(await RetocTools.SearchIoStoreEntriesAsync(input, options: new() { RetocPath = helper, TimeoutSeconds = 1 }, cancellationToken: TestContext.Current.CancellationToken));
            Assert.False(response.RootElement.GetProperty("success").GetBoolean());
            Assert.Equal("TimeoutException", response.RootElement.GetProperty("exceptionType").GetString());
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static string CreateRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"retoc-search-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        return root;
    }

    private static string CreateHelper(string root, string body)
    {
        var path = Path.Combine(root, "retoc-test.cmd");
        File.WriteAllText(path, "@echo off\r\n" + body + "exit /b 0\r\n");
        return path;
    }

    private static void RequireWindows()
    {
        if (!OperatingSystem.IsWindows()) throw SkipException.ForSkip("The retoc helper requires Windows command scripts.");
    }
}
