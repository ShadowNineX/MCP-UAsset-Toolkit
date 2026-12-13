using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.Kismet.Bytecode;
using UAssetAPI.Kismet.Bytecode.Expressions;
using UAssetAPI.UnrealTypes;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

public sealed class KismetLinkTests
{
    private const string ExpressionsProperty = "expressions";
    private const string SourceName = "source";
    private const string FixturePath = "fixture";
    private const string ContextKind = "context";
    private const string LinksProperty = "links";
    private const string MemberProperty = "member";
    private const string TotalProperty = "total";
    private const string HasMoreProperty = "hasMore";
    private const string IssueProperty = "issue";
    private const string TargetIndexProperty = "targetIndex";

    private readonly StructExport function = new();
    private readonly UAsset asset;
    private readonly KismetAnalysisService analysis;

    public KismetLinkTests()
    {
        asset = new UAsset { ObjectVersion = ObjectVersion.VER_UE4_AUTOMATIC_VERSION, Imports = [], Exports = [function] };
        function.ObjectName = Name("Run");
        asset.Imports.Add(new Import { ObjectName = Name("ReadValue"), OuterIndex = new(-2) });
        asset.Imports.Add(new Import { ObjectName = Name("Sensor"), OuterIndex = new(0) });
        analysis = new KismetAnalysisService(_ => asset);
    }

    private FName Name(string value) => FName.DefineDummy(asset, value);
    private EX_Context Context() => new()
    {
        ObjectExpression = new EX_InstanceVariable { Variable = new(new FFieldPath([Name(SourceName)], new(1))) },
        ContextExpression = new EX_FinalFunction { StackNode = new(-1), Parameters = [] },
        RValuePointer = new(new FFieldPath()),
        Offset = 10
    };
    private async Task<JsonElement> Links(string kind = "all", string? query = null, int offset = 0, int limit = 25)
    {
        var json = await AssetAnalysisTools.GetKismetLinksAsync(analysis, FixturePath, 1, kind, query, offset, limit);
        using var result = JsonDocument.Parse(json);
        Assert.True(result.RootElement.GetProperty("success").GetBoolean(), json);
        return result.RootElement.GetProperty("data").Clone();
    }

    [Fact]
    public async Task EmptyResultPointerStillResolvesReceiverAndImportedCallWithNullBranch()
    {
        function.ScriptBytecode = [Context(), new EX_EndOfScript()];
        // Context opcode (1) + instance variable (9) + skip and property (12) + call (10) + end (1).
        function.ScriptBytecodeSize = 33;
        var result = await Links(ContextKind, "SOURCE.read");
        Assert.True(result.GetProperty("offsetsVerified").GetBoolean());
        var row = Assert.Single(result.GetProperty(LinksProperty).EnumerateArray());
        Assert.Equal(SourceName, row.GetProperty("receiver").GetString());
        Assert.Equal("ReadValue", row.GetProperty(MemberProperty).GetString());
        Assert.Equal("Sensor", row.GetProperty("owner").GetString());
        Assert.Equal(-1, row.GetProperty("packageIndex").GetInt32());
        Assert.False(row.TryGetProperty("resultField", out _));
        Assert.Equal(10, row.GetProperty("skipBytes").GetInt32());
        Assert.Equal(32, row.GetProperty("skipTargetOffset").GetInt32());
        Assert.Equal(1, row.GetProperty("skipTargetIndex").GetInt32());
        var compact = JsonSerializer.SerializeToElement(AssetAnalysisService.GetScript(asset, 1, 0, 1, false));
        var entry = compact.GetProperty(ExpressionsProperty)[0];
        Assert.Equal("source.ReadValue", entry.GetProperty("summary").GetString());
        Assert.False(entry.TryGetProperty("native", out _));
    }

    [Fact]
    public async Task NestedReferencesFilterBeforePagingAndRetainRootIndex()
    {
        var second = Context();
        second.ContextExpression = new EX_LocalVirtualFunction { VirtualFunctionName = Name("Refresh"), Parameters = [] };
        second.RValuePointer = new(new FFieldPath([Name("ReturnValue")], new(1)));
        function.ScriptBytecode = [new EX_IntZero(), new EX_FinalFunction { StackNode = new(1), Parameters = [Context(), second] }];
        var first = await Links(ContextKind, SourceName, limit: 1);
        Assert.Equal(2, first.GetProperty(TotalProperty).GetInt32());
        Assert.True(first.GetProperty(HasMoreProperty).GetBoolean());
        var next = await Links(ContextKind, SourceName, first.GetProperty("nextOffset").GetInt32(), 1);
        Assert.False(next.GetProperty(HasMoreProperty).GetBoolean());
        var row = Assert.Single(next.GetProperty(LinksProperty).EnumerateArray());
        Assert.Equal(1, row.GetProperty("expressionIndex").GetInt32());
        Assert.Equal("Refresh", row.GetProperty(MemberProperty).GetString());
        Assert.Equal("ReturnValue", row.GetProperty("resultField").GetString());
        var local = await Links("call", "Run");
        Assert.Equal(1, local.GetProperty(LinksProperty)[0].GetProperty("packageIndex").GetInt32());
        var end = await Links(offset: int.MaxValue);
        Assert.Equal(0, end.GetProperty("count").GetInt32());
        Assert.False(end.GetProperty(HasMoreProperty).GetBoolean());
    }

    [Fact]
    public async Task SymbolFilteringUsesCompleteNamesAndDisplayedContextFields()
    {
        var call = new EX_VirtualFunction { VirtualFunctionName = Name(new string('L', 300) + "FindSuffix"), Parameters = [] };
        var context = Context();
        context.RValuePointer = new(new FFieldPath([Name("TargetResult")], new(1)));
        function.ScriptBytecode = [call, context, new EX_Jump { CodeOffset = 0 }];
        var row = Assert.Single((await Links("call", "findsuffix")).GetProperty(LinksProperty).EnumerateArray());
        Assert.True(row.GetProperty("nameTruncated").GetBoolean());
        Assert.Equal(256, row.GetProperty(MemberProperty).GetString()!.Length);
        Assert.Equal(1, (await Links(ContextKind, "EX_FinalFunction")).GetProperty(TotalProperty).GetInt32());
        Assert.Equal(1, (await Links(ContextKind, "TargetResult")).GetProperty(TotalProperty).GetInt32());
        Assert.Equal(0, (await Links("jump", ".")).GetProperty(TotalProperty).GetInt32());
    }

    [Fact]
    public async Task AssetWideSearchPagesAcrossExportsAndReportsRawFunctions()
    {
        function.ScriptBytecode = [Context()];
        asset.Exports.Add(new RawExport());
        asset.Exports.Add(new StructExport { ObjectName = Name("Update"), ScriptBytecode = [Context()] });
        asset.Exports.Add(new StructExport { ScriptBytecodeRaw = [42] });
        using var result = JsonDocument.Parse(await AssetAnalysisTools.SearchKismetReferencesAsync(
            analysis, FixturePath, "source.ReadValue", ContextKind, 1, 1));
        var data = result.RootElement.GetProperty("data");
        Assert.True(data.GetProperty("incomplete").GetBoolean());
        Assert.Equal(1, data.GetProperty("rawScripts").GetInt32());
        Assert.Equal(2, data.GetProperty(TotalProperty).GetInt32());
        Assert.False(data.GetProperty(HasMoreProperty).GetBoolean());
        var link = Assert.Single(data.GetProperty(LinksProperty).EnumerateArray());
        Assert.Equal(3, link.GetProperty("exportIndex").GetInt32());
        Assert.Equal("Update", link.GetProperty("exportName").GetString());
        Assert.Equal(0, link.GetProperty("expressionIndex").GetInt32());
        function.ScriptBytecode = [];
        var updated = JsonSerializer.SerializeToElement(analysis.Search(FixturePath, "source.ReadValue", ContextKind, 0, 10));
        Assert.Equal(1, updated.GetProperty(TotalProperty).GetInt32());
        Assert.Throws<ArgumentException>(() => analysis.Search(FixturePath, " ", ContextKind, 0, 25));
    }

    [Fact]
    public async Task SeparatesLegacyPointersNewFieldPathsAndNamedDelegates()
    {
        function.ScriptBytecode = [
            new EX_LocalVariable { Variable = new(new FPackageIndex(-2)) },
            new EX_InstanceVariable { Variable = new(new FFieldPath([Name("X"), Name("Position")], new(1))) },
            new EX_InstanceDelegate { FunctionName = Name("OnChange") }
        ];
        var fields = (await Links("property")).GetProperty(LinksProperty);
        Assert.Equal("Sensor", fields[0].GetProperty(MemberProperty).GetString());
        Assert.Equal("Position.X", fields[1].GetProperty(MemberProperty).GetString());
        Assert.Equal("Run", fields[1].GetProperty("owner").GetString());
        Assert.Equal(1, fields[1].GetProperty("ownerIndex").GetInt32());
        var handlers = await Links("delegate");
        Assert.Equal("OnChange", handlers.GetProperty(LinksProperty)[0].GetProperty(MemberProperty).GetString());
    }

    [Fact]
    public async Task InvalidAndCyclicReferencesAreExplicitAndDoNotBreakOtherRows()
    {
        asset.Imports[1].OuterIndex = new(-1);
        function.ScriptBytecode = [
            new EX_ObjectConst { Value = new(int.MinValue) }, new EX_ObjectConst { Value = new(99) },
            new EX_ObjectConst { Value = new(-1) }, new EX_ObjectConst { Value = new(0) }
        ];
        var rows = (await Links("object")).GetProperty(LinksProperty);
        Assert.Equal("invalid package index", rows[0].GetProperty(IssueProperty).GetString());
        Assert.Equal("invalid package index", rows[1].GetProperty(IssueProperty).GetString());
        Assert.Equal("outer cycle", rows[2].GetProperty(IssueProperty).GetString());
        Assert.Equal("null reference", rows[3].GetProperty(IssueProperty).GetString());
    }

    [Fact]
    public async Task SwitchCasesHaveTheirOwnPagedTargetsAfterTheJoinPoint()
    {
        function.ScriptBytecode = [new EX_SwitchValue
        {
            IndexTerm = new EX_IntZero(), DefaultTerm = new EX_IntOne(), EndGotoOffset = 15,
            Cases = [new FKismetSwitchCase(new EX_IntOne(), 14, new EX_IntZero())]
        }, new EX_EndOfScript()];
        function.ScriptBytecodeSize = 16;
        var first = await Links("jump", limit: 1);
        Assert.Equal(2, first.GetProperty(TotalProperty).GetInt32());
        Assert.Equal(1, first.GetProperty(LinksProperty)[0].GetProperty(TargetIndexProperty).GetInt32());
        var branch = (await Links("jump", offset: 1, limit: 1)).GetProperty(LinksProperty)[0];
        Assert.Equal(0, branch.GetProperty("caseIndex").GetInt32());
        Assert.Equal(14, branch.GetProperty("targetOffset").GetInt32());
        Assert.False(branch.TryGetProperty(TargetIndexProperty, out _));
    }

    [Fact]
    public async Task JumpDestinationsRequireVerifiedLayoutAndMatchingBoundary()
    {
        function.ScriptBytecode = [new EX_Jump { CodeOffset = 5 }, new EX_Jump { CodeOffset = 4 }, new EX_EndOfScript()];
        function.ScriptBytecodeSize = 11;
        var jumps = (await Links("jump")).GetProperty(LinksProperty);
        Assert.Equal(1, jumps[0].GetProperty(TargetIndexProperty).GetInt32());
        Assert.False(jumps[1].TryGetProperty(TargetIndexProperty, out _));
        Assert.Equal("not a top-level expression", jumps[1].GetProperty("targetResolution").GetString());
        function.ScriptBytecodeSize = 12;
        var mismatch = await Links("jump");
        Assert.False(mismatch.GetProperty("offsetsVerified").GetBoolean());
        Assert.False(mismatch.GetProperty(LinksProperty)[0].TryGetProperty(TargetIndexProperty, out _));
        function.ScriptBytecode = [new EX_ComputedJump { CodeOffsetExpression = new EX_Self() }];
        Assert.True((await Links("jump")).GetProperty(LinksProperty)[0].GetProperty("dynamic").GetBoolean());
    }

    [Fact]
    public async Task OpaqueBytecodeAndMalformedTreesNeverClaimCompleteLinks()
    {
        function.ScriptBytecodeRaw = [1, 2, 3];
        var raw = await Links();
        Assert.False(raw.GetProperty("parsed").GetBoolean());
        Assert.Equal(3, raw.GetProperty("rawByteCount").GetInt32());
        function.ScriptBytecode = [new EX_Context(), Context()];
        var partial = await Links();
        Assert.True(partial.GetProperty("incomplete").GetBoolean());
        Assert.False(partial.GetProperty("offsetsVerified").GetBoolean());
        Assert.Contains(partial.GetProperty(LinksProperty).EnumerateArray(), entry => entry.GetProperty("expressionIndex").GetInt32() == 1);
    }

    [Theory]
    [InlineData(-1, 1, "all")]
    [InlineData(0, 101, "all")]
    [InlineData(0, 0, "all")]
    [InlineData(0, 1, "unknown")]
    public async Task InvalidLinkRequestReturnsToolError(int offset, int limit, string kind)
    {
        using var result = JsonDocument.Parse(await AssetAnalysisTools.GetKismetLinksAsync(analysis, FixturePath, 1, kind, offset: offset, limit: limit));
        Assert.False(result.RootElement.GetProperty("success").GetBoolean());
        Assert.NotEmpty(result.RootElement.GetProperty("error").GetString()!);
    }

    [Fact]
    public void NativePagesResumeAtTheFirstUnreturnedExpressionAndOversizedItemsAdvance()
    {
        function.ScriptBytecode = [.. Enumerable.Range(0, 8).Select(i => new EX_StringConst { Value = new string('a', i == 0 ? 9000 : 6000) })];
        var first = JsonSerializer.SerializeToElement(AssetAnalysisService.GetScript(asset, 1, 0, 10));
        Assert.True(first.GetProperty("truncated").GetBoolean());
        Assert.True(first.GetProperty(HasMoreProperty).GetBoolean());
        Assert.Equal(JsonValueKind.Null, first.GetProperty(ExpressionsProperty)[0].GetProperty("native").ValueKind);
        Assert.Equal("/Exports/0/ScriptBytecode/0", first.GetProperty(ExpressionsProperty)[0].GetProperty("documentPointer").GetString());
        var focused = JsonSerializer.SerializeToElement(AssetAnalysisService.GetScript(asset, 1, 0, 1));
        Assert.False(focused.GetProperty("truncated").GetBoolean());
        Assert.Equal(9000, focused.GetProperty(ExpressionsProperty)[0].GetProperty("native").GetProperty("Value").GetString()!.Length);
        var next = first.GetProperty("nextOffset").GetInt32();
        Assert.InRange(next, 2, 7);
        var last = JsonSerializer.SerializeToElement(AssetAnalysisService.GetScript(asset, 1, next, 10));
        Assert.Equal(next, last.GetProperty(ExpressionsProperty)[0].GetProperty("index").GetInt32());
        Assert.Equal(8, last.GetProperty("nextOffset").GetInt32());
        Assert.False(last.GetProperty(HasMoreProperty).GetBoolean());
        Assert.False(last.GetProperty("truncated").GetBoolean());
    }
}
