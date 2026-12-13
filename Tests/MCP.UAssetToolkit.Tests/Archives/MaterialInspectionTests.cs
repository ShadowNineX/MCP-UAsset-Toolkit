using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using Newtonsoft.Json.Linq;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public sealed class MaterialInspectionTests
{
    private const string SuccessProperty = "success";
    private const string ParametersProperty = "parameters";
    private const string NodesProperty = "nodes";
    private const string PropertiesProperty = "Properties";
    private const string HasMoreProperty = "hasMore";
    private const string CustomExpressionClass = "MaterialExpressionCustom";
    private const string PropertiesOmittedProperty = "PropertiesOmitted";
    private const string NextOffsetProperty = "nextOffset";
    private readonly MaterialInspectionService inspection = new(ArchiveService.Get);

    [Fact]
    public void ReadsFlattenedCachedParametersWithExactAlignment()
    {
        var fixture = JObject.Parse("""
        {"CachedExpressionData":{"Parameters":{
          "RuntimeEntries":{"ParameterInfos":[{"Name":"beat","Association":"GlobalParameter","Index":-1},{"Name":"glow","Association":"LayerParameter","Index":2}],"ExpressionGuids":["guid-a","guid-b"]},
          "RuntimeEntries[1]":{"ParameterInfos":[{"Name":"color"}],"ExpressionGuids":["guid-c"]},
          "RuntimeEntries[2]":{"ParameterInfos":[{"Name":"noise"}],"ExpressionGuids":["guid-d"]},
          "ScalarValues":[1.0,2.0],"VectorValues":[{"R":0.5}],"TextureValues":[{"ObjectName":"T_Noise"}]
        }}}
        """);
        var items = MaterialInspectionService.ExtractParameters(fixture);
        Assert.Equal(4, items.Count);
        Assert.Equal("cached-default", items[0].Source);
        Assert.Equal("scalar", items[0].Type);
        Assert.Equal("beat", items[0].Name);
        Assert.Equal("GlobalParameter", items[0].Association);
        Assert.Equal(-1, items[0].LayerIndex);
        Assert.Equal("guid-a", items[0].ExpressionGuid);
        Assert.True(items[0].GuidAligned);
        Assert.True(items[0].ValueAligned);
        Assert.False(items[0].ValueOmitted);
        Assert.Equal(1.0, items[0].Value!.Value.GetDouble());
        Assert.Equal(2, items[1].LayerIndex);
        Assert.Equal(0.5, items[2].Value!.Value.GetProperty("R").GetDouble());
        Assert.Equal("T_Noise", items[3].Value!.Value.GetProperty("ObjectName").GetString());
    }

    [Fact]
    public void SupportsArrayRuntimeEntriesAndRefusesMisalignedValues()
    {
        var fixture = JObject.Parse("""
        {"CachedExpressionData":{"RuntimeEntries":[{"ParameterInfoSet":[{"Name":"beat"},{"Name":"glow"}],"ExpressionGuids":["only-one"]}],"ScalarValues":[1.0]}}
        """);
        var items = MaterialInspectionService.ExtractParameters(fixture);
        Assert.Equal(2, items.Count);
        Assert.All(items, item => { Assert.False(item.GuidAligned); Assert.False(item.ValueAligned); Assert.Null(item.Value); Assert.Null(item.ExpressionGuid); });
        Assert.Empty(MaterialInspectionService.ExtractParameters(new JObject()));
    }

    [Fact]
    public void ModernTextureParametersUseFourthRuntimeEntry()
    {
        var fixture = JObject.Parse("""
        {"CachedExpressionData":{"RuntimeEntries":[{}, {}, {"ParameterInfoSet":[{"Name":"not-texture"}]}, {"ParameterInfoSet":[{"Name":"texture"}],"ExpressionGuids":["g"]}],"TextureValues":["/Game/T"]}}
        """);
        var item = Assert.Single(MaterialInspectionService.ExtractParameters(fixture));
        Assert.Equal("texture", item.Type);
        Assert.Equal("texture", item.Name);
        Assert.Equal("/Game/T", item.Value!.Value.GetString());
    }

    [Fact]
    public void ReadsInstanceOverridesSeparatelyFromCachedDefaults()
    {
        var fixture = JObject.Parse("""
        {"ScalarParameterValues":[{"ParameterInfo":{"Name":"beat","Association":"GlobalParameter","Index":-1},"ParameterValue":1.0,"ExpressionGUID":"scalar-guid"}],
         "VectorParameterValues":[{"ParameterInfo":{"Name":"glowColor","Association":"LayerParameter","Index":2},"ParameterValue":{"R":0.5},"ExpressionGUID":"vector-guid"}],
         "TextureParameterValues":[{"ParameterName":"legacyTexture","ParameterValue":{"ObjectName":"Texture2D'T_Noise'"}}]}
        """);
        var items = MaterialInspectionService.ExtractOverrides(fixture);
        Assert.Equal(3, items.Count);
        Assert.All(items, item => Assert.Equal("instance-override", item.Source));
        Assert.Equal("scalar", items[0].Type);
        Assert.Equal("beat", items[0].Name);
        Assert.Equal("scalar-guid", items[0].ExpressionGuid);
        Assert.Equal(1.0, items[0].Value!.Value.GetDouble());
        Assert.Equal("LayerParameter", items[1].Association);
        Assert.Equal(2, items[1].LayerIndex);
        Assert.Equal(0.5, items[1].Value!.Value.GetProperty("R").GetDouble());
        Assert.Equal("legacyTexture", items[2].Name);
        Assert.Equal("Texture2D'T_Noise'", items[2].Value!.Value.GetProperty("ObjectName").GetString());
        Assert.False(items[2].GuidAligned);
        Assert.Empty(MaterialInspectionService.ExtractOverrides(new JObject()));
    }

    [Fact]
    public void OversizedValuesAndUnusualLayerIndicesAreReportedSafely()
    {
        var fixture = new JObject
        {
            ["CachedExpressionData"] = new JObject
            {
                ["Parameters"] = new JObject
                {
                    ["RuntimeEntries"] = new JObject { ["ParameterInfos"] = new JArray(new JObject { ["Name"] = "large", ["Index"] = long.MaxValue }) },
                    ["ScalarValues"] = new JArray(new string('x', 9000))
                }
            }
        };
        var item = Assert.Single(MaterialInspectionService.ExtractParameters(fixture));
        Assert.Null(item.LayerIndex);
        Assert.True(item.ValueAligned);
        Assert.True(item.ValueOmitted);
        Assert.Null(item.Value);
    }

    [Fact]
    public async Task InspectsActualMaterialThroughMcpTool()
    {
        var fixtureDirectory = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var materialSession = ArchiveService.Open(fixtureDirectory, "GAME_UE4_27");
        try
        {
            var path = materialSession.Provider.Files.Keys.Single(key => key.EndsWith("TestMaterial.uasset", StringComparison.OrdinalIgnoreCase));
            using var result = JsonDocument.Parse(await MaterialInspectionTools.GetArchiveMaterialExpressionsAsync(inspection, materialSession.Id, path, "TestMaterial"));
            Assert.True(result.RootElement.GetProperty(SuccessProperty).GetBoolean(), result.RootElement.ToString());
            var data = result.RootElement.GetProperty("data");
            Assert.Equal("TestMaterial", data.GetProperty("objectName").GetString());
            Assert.Equal("available", data.GetProperty("graph").GetString());
            Assert.Equal(1, data.GetProperty("graphNodeCount").GetInt32());
            Assert.Equal(ParametersProperty, data.GetProperty("kind").GetString());
            Assert.Equal(0, data.GetProperty("page").GetProperty("offset").GetInt32());
            using var nodes = JsonDocument.Parse(await MaterialInspectionTools.GetArchiveMaterialExpressionsAsync(inspection, materialSession.Id, path, "TestMaterial", kind: NodesProperty));
            Assert.True(nodes.RootElement.GetProperty(SuccessProperty).GetBoolean(), nodes.RootElement.ToString());
            var node = Assert.Single(nodes.RootElement.GetProperty("data").GetProperty("page").GetProperty(NodesProperty).EnumerateArray());
            Assert.Equal("MaterialExpressionConstant3Vector_0", node.GetProperty("Name").GetString());
            Assert.Equal("MaterialExpressionConstant3Vector", node.GetProperty("ClassName").GetString());
            Assert.Equal("Material'TestMaterial'", node.GetProperty(PropertiesProperty).GetProperty("Material").GetProperty("ObjectName").GetString());
        }
        finally { ArchiveService.Close(materialSession.Id); }
    }

    [Fact]
    public void FiltersAndPaginatesParametersWithoutInventingMatches()
    {
        var fixture = JObject.Parse("""
        {"CachedExpressionData":{"Parameters":{"RuntimeEntries":{"ParameterInfos":[{"Name":"beat"},{"Name":"beatGlow"},{"Name":"alpha"}]},"ScalarValues":[1,2,3]}}}
        """);
        var list = MaterialInspectionService.ExtractParameters(fixture);
        var first = JsonSerializer.SerializeToElement(MaterialInspectionService.PageParameters(list, "BEAT", 0, 1));
        Assert.Equal(2, first.GetProperty("totalCount").GetInt32());
        Assert.True(first.GetProperty(HasMoreProperty).GetBoolean());
        Assert.Equal("beat", first.GetProperty(ParametersProperty)[0].GetProperty("Name").GetString());
        var second = JsonSerializer.SerializeToElement(MaterialInspectionService.PageParameters(list, "beat", 1, 1));
        Assert.False(second.GetProperty(HasMoreProperty).GetBoolean());
        Assert.Equal("beatGlow", second.GetProperty(ParametersProperty)[0].GetProperty("Name").GetString());
        var after = JsonSerializer.SerializeToElement(MaterialInspectionService.PageParameters(list, "beat", int.MaxValue, 1));
        Assert.Equal(0, after.GetProperty("count").GetInt32());
        Assert.False(after.GetProperty(HasMoreProperty).GetBoolean());
    }

    [Fact]
    public void NodePagesPreserveSerializedLinksAndBoundOversizedProperties()
    {
        var nodes = new[]
        {
            new MaterialInspectionService.MaterialNode("Add", "MaterialExpressionAdd", () => JObject.Parse("""{"Properties":{"A":{"Expression":"Scalar_1","OutputIndex":0}}}""")),
            new MaterialInspectionService.MaterialNode("Large", CustomExpressionClass, () => new JObject { [PropertiesProperty] = new JObject { ["Code"] = new string('x', 9000) } })
        };
        var first = JsonSerializer.SerializeToElement(MaterialInspectionService.PageNodes(nodes, "add", 0, 1));
        var node = first.GetProperty(NodesProperty)[0];
        Assert.Equal("Scalar_1", node.GetProperty(PropertiesProperty).GetProperty("A").GetProperty("Expression").GetString());
        Assert.False(node.GetProperty(PropertiesOmittedProperty).GetBoolean());
        var second = JsonSerializer.SerializeToElement(MaterialInspectionService.PageNodes(nodes, null, 1, 1));
        Assert.True(second.GetProperty(NodesProperty)[0].GetProperty(PropertiesOmittedProperty).GetBoolean());
        Assert.Equal(JsonValueKind.Null, second.GetProperty(NodesProperty)[0].GetProperty(PropertiesProperty).ValueKind);
    }

    [Fact]
    public void NodePaginationHonorsResponseBudgetAndContinuesWithoutLosingRecords()
    {
        var nodes = Enumerable.Range(0, 7).Select(i => new MaterialInspectionService.MaterialNode($"node{i}", "MaterialExpressionCustom",
            () => new JObject { [PropertiesProperty] = new JObject { ["Code"] = new string('x', 8000) } })).ToArray();
        var first = JsonSerializer.SerializeToElement(MaterialInspectionService.PageNodes(nodes, null, 0, 7));
        var next = first.GetProperty(NextOffsetProperty).GetInt32();
        Assert.InRange(next, 1, 6);
        Assert.True(first.GetProperty(HasMoreProperty).GetBoolean());
        Assert.True(first.GetRawText().Length < 33_500);
        var second = JsonSerializer.SerializeToElement(MaterialInspectionService.PageNodes(nodes, null, next, 7));
        Assert.Equal($"node{next}", second.GetProperty(NodesProperty)[0].GetProperty("Name").GetString());
        Assert.Equal(7, second.GetProperty(NextOffsetProperty).GetInt32());
        Assert.False(second.GetProperty(HasMoreProperty).GetBoolean());
    }

    [Fact]
    public void ParameterPaginationHonorsResponseBudgetAndContinuesWithoutLosingRecords()
    {
        var value = new string('x', 8000);
        var parameters = new JArray(Enumerable.Range(0, 7).Select(i => new JObject { ["Name"] = $"param{i}" }));
        var values = new JArray(Enumerable.Repeat(value, 7));
        var material = new JObject { ["CachedExpressionData"] = new JObject { ["Parameters"] = new JObject
            { ["RuntimeEntries"] = new JObject { ["ParameterInfos"] = parameters }, ["ScalarValues"] = values } } };
        var records = MaterialInspectionService.ExtractParameters(material);
        var first = JsonSerializer.SerializeToElement(MaterialInspectionService.PageParameters(records, null, 0, 7));
        var next = first.GetProperty(NextOffsetProperty).GetInt32();
        Assert.InRange(next, 1, 6);
        Assert.True(first.GetProperty(HasMoreProperty).GetBoolean());
        var second = JsonSerializer.SerializeToElement(MaterialInspectionService.PageParameters(records, null, next, 7));
        Assert.Equal($"param{next}", second.GetProperty(ParametersProperty)[0].GetProperty("Name").GetString());
        var seen = first.GetProperty(ParametersProperty).EnumerateArray().Select(p => p.GetProperty("Name").GetString()).ToList();
        while (true)
        {
            seen.AddRange(second.GetProperty(ParametersProperty).EnumerateArray().Select(p => p.GetProperty("Name").GetString()));
            var cursor = second.GetProperty(NextOffsetProperty).GetInt32();
            Assert.True(cursor > next);
            next = cursor;
            if (!second.GetProperty(HasMoreProperty).GetBoolean()) break;
            second = JsonSerializer.SerializeToElement(MaterialInspectionService.PageParameters(records, null, next, 7));
        }
        Assert.Equal(7, next);
        Assert.Equal(Enumerable.Range(0, 7).Select(i => $"param{i}"), seen);
    }

    [Fact]
    public void MetadataTruncationIsReportedWithoutLosingMatchingRecords()
    {
        var longName = new string('x', 40000) + "match";
        var metadata = new MaterialInspectionService.MaterialNode(longName, "MaterialExpressionConstant", () => new JObject());
        var page = JsonSerializer.SerializeToElement(MaterialInspectionService.PageNodes([metadata], "match", 0, 25));
        Assert.Equal(1, page.GetProperty("count").GetInt32());
        var node = page.GetProperty(NodesProperty)[0];
        Assert.True(node.GetProperty("MetadataTruncated").GetBoolean());
        Assert.Equal(512, node.GetProperty("Name").GetString()!.Length);
        Assert.False(page.GetProperty(HasMoreProperty).GetBoolean());
    }

    [Fact]
    public void UnicodeValuesAndNodesAreBoundedAfterJsonEscaping()
    {
        var unicode = new string('é', 6000);
        var material = new JObject { ["CachedExpressionData"] = new JObject { ["Parameters"] = new JObject
            { ["RuntimeEntries"] = new JObject { ["ParameterInfos"] = new JArray(new JObject { ["Name"] = "large" }, new JObject { ["Name"] = "small" }) },
                ["ScalarValues"] = new JArray(unicode, 7) } } };
        var parameterPage = JsonSerializer.SerializeToElement(MaterialInspectionService.PageParameters(
            MaterialInspectionService.ExtractParameters(material), null, 0, 2));
        Assert.True(parameterPage.GetProperty(ParametersProperty)[0].GetProperty("ValueOmitted").GetBoolean());
        Assert.Equal(7, parameterPage.GetProperty(ParametersProperty)[1].GetProperty("Value").GetInt32());
        Assert.Equal(2, parameterPage.GetProperty(NextOffsetProperty).GetInt32());

        var nodes = new[]
        {
            new MaterialInspectionService.MaterialNode("large", CustomExpressionClass, () => new JObject { [PropertiesProperty] = new JObject { ["Code"] = unicode } }),
            new MaterialInspectionService.MaterialNode("small", "MaterialExpressionConstant", () => JObject.Parse("""{"Properties":{"Value":7}}"""))
        };
        var nodePage = JsonSerializer.SerializeToElement(MaterialInspectionService.PageNodes(nodes, null, 0, 2));
        Assert.True(nodePage.GetProperty(NodesProperty)[0].GetProperty(PropertiesOmittedProperty).GetBoolean());
        Assert.Equal(7, nodePage.GetProperty(NodesProperty)[1].GetProperty(PropertiesProperty).GetProperty("Value").GetInt32());
        Assert.Equal(2, nodePage.GetProperty(NextOffsetProperty).GetInt32());
        Assert.False(nodePage.GetProperty(HasMoreProperty).GetBoolean());
    }

    [Fact]
    public void DeepPropertiesAreOmittedAndFollowingNodesRemainReadable()
    {
        JToken nested = new JValue(1);
        for (var i = 0; i < 80; i++) nested = new JObject { ["nested"] = nested };
        var nodes = new[]
        {
            new MaterialInspectionService.MaterialNode("deep", CustomExpressionClass, () => new JObject { [PropertiesProperty] = nested }),
            new MaterialInspectionService.MaterialNode("small", "MaterialExpressionConstant", () => JObject.Parse("""{"Properties":{"Value":7}}"""))
        };
        var page = JsonSerializer.SerializeToElement(MaterialInspectionService.PageNodes(nodes, null, 0, 2));
        Assert.True(page.GetProperty(NodesProperty)[0].GetProperty(PropertiesOmittedProperty).GetBoolean());
        Assert.Equal(7, page.GetProperty(NodesProperty)[1].GetProperty(PropertiesProperty).GetProperty("Value").GetInt32());
        Assert.Equal(2, page.GetProperty(NextOffsetProperty).GetInt32());
        Assert.False(page.GetProperty(HasMoreProperty).GetBoolean());
    }

    [Fact]
    public async Task ToolRejectsNonMaterialsAndInvalidPaging()
    {
        var session = ArchiveService.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Media"),
            "GAME_UE5_1", mappingsPath: Path.Combine(AppContext.BaseDirectory, "Fixtures", "Clay.usmap"));
        try
        {
            var path = session.Provider.Files.Keys.Single(key => key.EndsWith("WhiteSquareTexture.uasset", StringComparison.OrdinalIgnoreCase));
            using var wrongType = JsonDocument.Parse(await MaterialInspectionTools.GetArchiveMaterialExpressionsAsync(inspection, session.Id, path, "WhiteSquareTexture"));
            Assert.False(wrongType.RootElement.GetProperty(SuccessProperty).GetBoolean());
            Assert.Contains("not a material", wrongType.RootElement.GetProperty("error").GetString());
            using var invalid = JsonDocument.Parse(await MaterialInspectionTools.GetArchiveMaterialExpressionsAsync(inspection, session.Id, path, "WhiteSquareTexture", limit: 101));
            Assert.False(invalid.RootElement.GetProperty(SuccessProperty).GetBoolean());
            Assert.Contains("limit", invalid.RootElement.GetProperty("error").GetString());
        }
        finally { ArchiveService.Close(session.Id); }
    }

}
