using System.Text.Json;
using MCP_UAsset_Toolkit.Source.Services;
using MCP_UAsset_Toolkit.Source.Tools;
using Xunit;

namespace MCP.UAssetToolkit.Tests;

[Collection("Asset sessions")]
public sealed class MappingWorkflowTests : IDisposable
{
    private static string FixturePath => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Test.usmap");
    public void Dispose() => MappingService.ClearMappings();

    [Fact]
    public async Task CachedMappingsCanBeListedAndClearedWithoutChangingExistingReferences()
    {
        MappingService.SetGlobalMappings(FixturePath);
        var retained = MappingService.GetGlobalMappings();
        using var listed = JsonDocument.Parse(await MappingWorkflowTools.ListLoadedMappingsAsync(limit: 1));
        var data = listed.RootElement.GetProperty("data");
        Assert.Equal(1, data.GetProperty("totalCount").GetInt32());
        Assert.Equal(Path.GetFullPath(FixturePath), data.GetProperty("globalMappingsPath").GetString());
        using var cleared = JsonDocument.Parse(await MappingWorkflowTools.ClearMappingsAsync());
        Assert.True(cleared.RootElement.GetProperty("success").GetBoolean());
        Assert.Null(MappingService.GetGlobalMappings());
        Assert.Empty(MappingService.GetLoadedMappings());
        Assert.NotEmpty(retained!.Schemas);
    }

    [Fact]
    public async Task PropertySearchUsesCachedDefaultsAndPaginates()
    {
        var mappings = MappingService.GetOrLoadMappings(FixturePath);
        var schema = mappings.Schemas.Values.First(value => value.Properties.Count > 1);
        var property = schema.Properties.Values.First();
        schema.DefaultValues = new Dictionary<string, object> { [property.Name] = new string('x', 5000) };
        var result = MappingWorkflowService.SearchProperties(schema.Name, property.Name, FixturePath, schema.ModulePath, true, limit: 1);
        var entry = Assert.Single(result.Matches);
        Assert.True(entry.HasDefault);
        Assert.True(entry.DefaultTruncated);
        Assert.Equal(4096, entry.DefaultJson!.Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => MappingWorkflowService.SearchProperties(schema.Name, mappingsPath: FixturePath, limit: 1001));
        using var response = JsonDocument.Parse(await MappingWorkflowTools.SearchMappingPropertiesAsync(schema.Name, property.Name, FixturePath, schema.ModulePath, true, limit: 1));
        Assert.True(response.RootElement.GetProperty("success").GetBoolean());
        Assert.Equal(1, response.RootElement.GetProperty("data").GetProperty("count").GetInt32());
    }

    [Fact]
    public void PropertySearchIncludesInheritedPropertiesFromFixture()
    {
        var mappings = MappingService.GetOrLoadMappings(FixturePath);
        var child = mappings.Schemas.Values.First(schema => !string.IsNullOrEmpty(schema.SuperType)
            && mappings.Schemas.ContainsKey(schema.SuperType)
            && mappings.Schemas[schema.SuperType].Properties.Count > 0);
        var parent = mappings.Schemas[child.SuperType];
        var inherited = parent.Properties.Values.First();
        var result = MappingWorkflowService.SearchProperties(child.Name, inherited.Name, FixturePath, child.ModulePath, limit: 1000);
        Assert.Contains(result.Matches, item => item.DeclaringSchema == parent.Name && item.Name == inherited.Name);
    }
}
