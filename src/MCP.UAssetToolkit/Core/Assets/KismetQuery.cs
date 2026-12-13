using System.Runtime.CompilerServices;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.Kismet.Bytecode;
using UAssetAPI.Kismet.Bytecode.Expressions;
using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Services;

/// <summary>One read of a session's current script. Filters run before pagination.</summary>
internal sealed class KismetQuery(UAsset asset, int exportIndex, KismetSymbols? resolver = null)
{
    private readonly StructExport export = AssetInspectionService.GetExport(asset, exportIndex) as StructExport
        ?? throw new ArgumentException("Export must be a struct, class, or function export.");
    private readonly KismetSymbols symbols = resolver ?? new(asset);
    private string kind = "all";
    private string? query;

    internal static void ValidateFilter(string kind, string? query)
    {
        if (kind is not ("all" or "context" or "call" or "property" or "object" or "delegate" or "jump"))
            throw new ArgumentException("Choose all, context, call, property, object, delegate or jump.", nameof(kind));
        if (query is { Length: > 256 }) throw new ArgumentException("Query must not exceed 256 characters.", nameof(query));
    }

    internal KismetQuery Filter(string kind, string? query)
    {
        ValidateFilter(kind, query);
        this.kind = kind;
        this.query = query?.Trim();
        return this;
    }

    private static uint? JumpTarget(KismetExpression node) => node switch
    {
        EX_Jump jump => jump.CodeOffset,
        EX_JumpIfNot jump => jump.CodeOffset,
        EX_PushExecutionFlow push => push.PushingAddress,
        EX_SwitchValue value => value.EndGotoOffset,
        EX_ComputedJump { CodeOffsetExpression: EX_SkipOffsetConst value } => value.Value,
        EX_ComputedJump { CodeOffsetExpression: EX_IntConst { Value: >= 0 } value } => (uint)value.Value,
        _ => null
    };

    private bool Matches(string? text) => text?.Contains(query!, StringComparison.OrdinalIgnoreCase) == true;

    private static void PutName(Dictionary<string, object> row, string field, string? value)
    {
        if (value is null) return;
        var display = KismetSymbols.Display(value)!;
        if (value != display) row["nameTruncated"] = true;
        row[field] = display;
    }

    private bool Includes(string token, KismetSymbol receiver, KismetSymbol symbol, string? memberToken, string? resultField)
    {
        if (string.IsNullOrEmpty(query) || Matches(token) || Matches(receiver.Name) || Matches(symbol.Name) ||
            Matches(symbol.Owner) || Matches(memberToken) || Matches(resultField)) return true;
        return receiver.Name is not null && symbol.Name is not null && Matches($"{receiver.Name}.{symbol.Name}");
    }

    private bool TryDescribe(KismetExpression node, string category, int index, bool countOnly,
        out Dictionary<string, object>? row)
    {
        row = null;
        var symbol = node switch
        {
            EX_CastBase cast => symbols.Package(cast.ClassPtr),
            EX_StructConst structure => symbols.Package(structure.Struct),
            EX_Context context => symbols.Resolve(context.ContextExpression),
            _ => symbols.Resolve(node)
        };
        var receiver = node switch
        {
            EX_Context context => symbols.Resolve(context.ObjectExpression),
            EX_BindDelegate bind => symbols.Resolve(bind.ObjectTerm),
            _ => default
        };
        var token = node.Token.ToString();
        var contextNode = node as EX_Context;
        var memberToken = contextNode?.ContextExpression?.Token.ToString();
        var resultField = contextNode is null ? null : symbols.Field(contextNode.RValuePointer).Name;
        if (!Includes(token, receiver, symbol, memberToken, resultField)) return false;
        if (countOnly) return true;

        row = new Dictionary<string, object> { ["expressionIndex"] = index, ["kind"] = category, ["token"] = token };
        PutName(row, "receiver", receiver.Name);
        if (receiver.Issue is { } reason) row["receiverIssue"] = reason;
        PutName(row, "member", symbol.Name);
        if (symbol.PackageIndex is { } packageIndex) row["packageIndex"] = packageIndex;
        PutName(row, "owner", symbol.Owner);
        if (symbol.OwnerIndex is { } ownerIndex) row["ownerIndex"] = ownerIndex;
        if (symbol.Issue is { } issue) row["issue"] = issue;
        if (node is EX_Context ctx)
        {
            // Offset skips the body on a null receiver. RValuePointer describes the result to clear.
            row["skipBytes"] = ctx.Offset;
            row["memberToken"] = memberToken ?? "missing";
            PutName(row, "resultField", resultField);
        }
        if (category == "jump")
        {
            if (JumpTarget(node) is { } target) row["targetOffset"] = target;
            else row["dynamic"] = true;
        }
        else if (symbol.Name is null) row.TryAdd("issue", "no static name");
        return true;
    }

    internal object Page(int offset, int limit)
    {
        AssetAnalysisService.ValidatePage(offset, limit);
        var result = Scan(offset, limit, 250_000);
        var nextOffset = offset + result.Links.Length;
        return new { exportIndex, parsed = export.ScriptBytecode is not null, expressionCount = export.ScriptBytecode?.Length ?? 0,
            rawByteCount = export.ScriptBytecodeRaw?.Length ?? 0, offsetsVerified = result.Verified, incomplete = result.Incomplete,
            offset, limit, total = result.Total, count = result.Links.Length, hasMore = nextOffset < result.Total, nextOffset,
            links = result.Links };
    }

    internal sealed record ScanResult(Dictionary<string, object>[] Links, int Total, int Visited, bool Verified, bool Incomplete);

    private sealed record Link(uint Position, Dictionary<string, object> Row)
    {
        internal long? SkipTarget { get; set; }

        internal void AttachOffsets(bool verified, uint scriptSize, Dictionary<uint, int> roots)
        {
            if (verified) Row["byteOffset"] = Position;
            if (Row.TryGetValue("targetOffset", out var target))
            {
                if (!verified) Row["targetResolution"] = "unverified layout";
                else if (roots.TryGetValue((uint)target, out var destination)) Row["targetIndex"] = destination;
                else Row["targetResolution"] = (uint)target >= scriptSize ? "outside script" : "not a top-level expression";
            }
            if (!verified || SkipTarget is not { } skip) return;
            if (skip > scriptSize) { Row["skipIssue"] = "outside script"; return; }
            Row["skipTargetOffset"] = skip;
            if (roots.TryGetValue((uint)skip, out var resume)) Row["skipTargetIndex"] = resume;
        }
    }

    internal ScanResult Scan(int offset, int limit, int maxNodes)
    {
        var script = export.ScriptBytecode ?? [];
        var roots = new Dictionary<uint, int>();
        var scan = new LinkCollector(this, offset, limit, maxNodes);
        uint position = 0;
        var incomplete = false;
        Action<KismetExpression, uint> visit = scan.Visit;
        for (var index = 0; index < script.Length; index++)
        {
            roots[position] = index;
            scan.Index = index;
            try { script[index].Visit(asset, ref position, visit); }
            catch (Exception ex) when (ex is NullReferenceException or IndexOutOfRangeException or InsufficientExecutionStackException)
            {
                // A partially decoded node cannot establish trustworthy offsets for the remaining script.
                incomplete = true;
            }
        }

        // UAssetAPI.Visit measures VM bytes. Its legacy Context/Let layouts can differ from the engine's.
        var verified = !incomplete && position > 0 && position == export.ScriptBytecodeSize &&
            asset.ObjectVersion > ObjectVersion.VER_UE4_SERIALIZE_BLUEPRINT_EVENTGRAPH_FASTCALLS_IN_UFUNCTION;
        foreach (var link in scan.Page) link.AttachOffsets(verified, position, roots);
        return new(scan.Page.Select(entry => entry.Row).ToArray(), scan.Total, scan.Visited, verified, incomplete);
    }

    private sealed class LinkCollector(KismetQuery filter, int offset, int limit, int maxNodes)
    {
        private readonly Dictionary<KismetExpression, Link> pendingBodies = new(ReferenceEqualityComparer.Instance);
        internal List<Link> Page { get; } = new(limit);
        internal int Index { get; set; }
        internal int Total { get; private set; }
        internal int Visited { get; private set; }

        private static string? Kind(KismetExpression node) => node switch
        {
            EX_Context => "context",
            EX_FinalFunction or EX_VirtualFunction => "call",
            EX_VariableBase or EX_StructMemberContext or EX_PropertyConst or EX_BitFieldConst or EX_LetValueOnPersistentFrame => "property",
            EX_BindDelegate or EX_InstanceDelegate => "delegate",
            EX_ObjectConst or EX_CastBase or EX_StructConst => "object",
            EX_Jump or EX_JumpIfNot or EX_ComputedJump or EX_PushExecutionFlow or EX_SwitchValue => "jump",
            _ => null
        };

        internal void Visit(KismetExpression node, uint pc)
        {
            if (++Visited > maxNodes) throw new InvalidOperationException("Script scan limit reached. Use get_kismet_links on individual exports or page get_kismet_expressions.");
            RuntimeHelpers.EnsureSufficientExecutionStack();
            if (pendingBodies.Remove(node, out var context)) context.SkipTarget = (long)pc + (uint)context.Row["skipBytes"];
            if (Kind(node) is not { } category || (filter.kind != "all" && filter.kind != category)) return;
            if (node is EX_SwitchValue choice)
            {
                AddSwitch(choice, pc);
                return;
            }
            var countOnly = Total < offset || Page.Count >= limit;
            if (countOnly && string.IsNullOrEmpty(filter.query)) { Total++; return; }
            if (!filter.TryDescribe(node, category, Index, countOnly, out var row)) return;
            Total++;
            if (row is null) return;
            var link = new Link(pc, row);
            Page.Add(link);
            if (node is EX_Context { ContextExpression: { } body }) pendingBodies[body] = link;
        }

        private void AddSwitch(EX_SwitchValue choice, uint pc)
        {
            var token = choice.Token.ToString();
            if (!string.IsNullOrEmpty(filter.query) && !filter.Matches(token)) return;
            // EndGotoOffset is the join point. Each case has a separate false-branch target.
            for (var i = -1; i < choice.Cases.Length; i++)
            {
                if (Total++ < offset || Page.Count >= limit) continue;
                var row = new Dictionary<string, object> { ["expressionIndex"] = Index, ["kind"] = "jump",
                    ["token"] = token, ["targetOffset"] = i < 0 ? choice.EndGotoOffset : choice.Cases[i].NextOffset };
                if (i >= 0) row["caseIndex"] = i;
                Page.Add(new Link(pc, row));
            }
        }
    }
}
