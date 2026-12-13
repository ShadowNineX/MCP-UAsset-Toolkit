using UAssetAPI;
using UAssetAPI.Kismet.Bytecode;
using UAssetAPI.Kismet.Bytecode.Expressions;
using UAssetAPI.UnrealTypes;

namespace MCP_UAsset_Toolkit.Source.Services;

// All indices are signed FPackageIndex values. An FFieldPath's owner is not the field itself.
internal readonly record struct KismetSymbol(string? Name, int? PackageIndex = null, string? Owner = null,
    string? Issue = null, int? OwnerIndex = null);

internal sealed class KismetSymbols(UAsset asset)
{
    private readonly Dictionary<int, KismetSymbol> packages = [];
    private const int MaxDepth = 32;

    internal static string? Display(string? value) => value is { Length: > 256 } ? value[..255] + "…" : value;

    internal KismetSymbol Package(FPackageIndex? pointer)
    {
        var index = pointer?.Index ?? 0;
        if (index == 0) return new(null, index, Issue: "null reference");
        if (packages.TryGetValue(index, out var cached)) return cached;

        int next = index;
        var seen = new HashSet<int>();
        var names = new List<string>();
        string? issue = null;
        while (next != 0)
        {
            if (names.Count >= MaxDepth) { issue = "outer depth limit"; break; }
            if (!seen.Add(next)) { issue = "outer cycle"; break; }
            if (Entry(next) is not { } entry)
            {
                issue = names.Count == 0 ? "invalid package index" : "invalid outer";
                break;
            }
            var text = entry.Name?.ToString();
            if (string.IsNullOrEmpty(text)) { issue = "missing name"; break; }
            names.Add(text);
            next = entry.Outer;
        }
        var owner = names.Count > 1 ? string.Join('.', names.Skip(1).Reverse()) : null;
        var symbol = new KismetSymbol(names.FirstOrDefault(), index, owner, issue);
        packages.Add(index, symbol);
        return symbol;
    }

    private (FName? Name, int Outer)? Entry(int index)
    {
        if (index < 0 && asset.Imports is { } imports && -(long)index <= imports.Count)
        {
            var item = imports[-index - 1];
            return (item.ObjectName, item.OuterIndex?.Index ?? 0);
        }
        if (index > 0 && asset.Exports is { } exports && index <= exports.Count)
        {
            var item = exports[index - 1];
            return (item.ObjectName, item.OuterIndex?.Index ?? 0);
        }
        return null;
    }

    internal KismetSymbol Field(KismetPropertyPointer? pointer)
    {
        if (pointer?.New is not { } field) return Package(pointer?.Old);
        var owner = field.ResolvedOwner?.Index is null or 0 ? default : Package(field.ResolvedOwner);
        if (field.Path is not { Length: > 0 })
            return new(null, Owner: Qualify(owner.Owner, owner.Name), Issue: "empty field path", OwnerIndex: owner.PackageIndex);
        var name = string.Join('.', field.Path.Take(MaxDepth).Reverse().Select(part => part?.ToString()));
        return new(name, Owner: Qualify(owner.Owner, owner.Name),
            Issue: field.Path.Length > MaxDepth ? "field depth limit" : owner.Issue, OwnerIndex: owner.PackageIndex);
    }

    private static string? Qualify(string? receiver, string? member) =>
        receiver is null || member is null ? member : $"{receiver}.{member}";

    internal KismetSymbol Resolve(KismetExpression? expression, int depth = 0)
    {
        if (depth >= MaxDepth) return new(null, Issue: "expression depth limit");
        KismetSymbol Inner(KismetExpression? node) => Resolve(node, depth + 1);
        return expression switch
        {
            EX_Context context => Combine(Inner(context.ObjectExpression), Inner(context.ContextExpression)),
            EX_StructMemberContext member => Combine(Inner(member.StructExpression), Field(member.StructMemberExpression)),
            EX_VariableBase variable => Field(variable.Variable),
            EX_PropertyConst property => Field(property.Property),
            EX_BitFieldConst bit => Field(bit.Property),
            EX_LetValueOnPersistentFrame frame => Field(frame.DestinationProperty),
            EX_ObjectConst obj => Package(obj.Value),
            EX_FinalFunction call => Package(call.StackNode),
            EX_VirtualFunction call => new(call.VirtualFunctionName?.ToString()),
            EX_BindDelegate bind => new(bind.FunctionName?.ToString()),
            EX_InstanceDelegate instance => new(instance.FunctionName?.ToString()),
            EX_Self => new("self"),
            EX_InterfaceContext context => Inner(context.InterfaceValue),
            EX_CastBase cast => Inner(cast.Target),
            EX_Let let => Inner(let.Variable),
            EX_LetBase let => Inner(let.VariableExpression),
            EX_Return ret => Inner(ret.ReturnExpression),
            _ => default
        };
    }

    private static KismetSymbol Combine(KismetSymbol receiver, KismetSymbol member) =>
        member with { Name = Qualify(receiver.Name, member.Name), Issue = member.Issue ?? receiver.Issue };
}
