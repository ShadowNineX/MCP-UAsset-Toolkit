# Project layout

```text
MCP.UAssetToolkit.slnx
src/MCP.UAssetToolkit/
  Program.cs                 Stdio transport, process defaults and MCP registration
  Core/
    AnalysisRegistration.cs  Dependency injection for read-only analysis services
    Assets/                  Asset sessions, editing, inspection, and asset models
    Archives/                CUE4Parse sessions, extraction, and pak creation
    Engine/                  Default Unreal Engine version
    Mappings/                UAssetAPI mapping cache and defaults
    Retoc/                   Optional process integration and its options
  Tools/
    Assets/                  Asset inspection and editing tools
    Archives/                Archive tools
    Engine/                  Version tools and engine://version resource
    Mappings/                Mapping tools
    Retoc/                   IoStore inspection and conversion tools
    Sessions/                Asset session lifecycle tools
    Common/                  MCP execution, JSON responses, and search helpers
Tests/MCP.UAssetToolkit.Tests/
  Assets/                    Asset, search, editing, and mapping tests
  Archives/                  Archive and filesystem safety tests
  Protocol/                  MCP discovery and input schema tests
  Retoc/                     Optional process integration tests
eng/
  Toolkit.props              Shared C# defaults
  Verify.ps1                 Restore, build, test, and optional publish
UAssetAPI/                    Pinned upstream submodule
```

## Responsibilities

`Program.cs` uses the MCP SDK's stdio transport. The client owns the process and closes stdin to stop it. Tool diagnostics go to stderr. There is no HTTP listener. `Tools/` owns MCP method metadata, user-facing validation, and JSON responses. `Core/` owns reusable asset, archive, mapping, and process operations, together with their state and input models. Add code beside the feature it belongs to.

UAssetAPI remains the asset mutation and save implementation. CUE4Parse owns archive discovery, browsing, and extraction. Retoc runs as an optional external executable for IoStore operations.

`AddToolkitAnalysis()` registers the analysis services and session lookup delegates with Microsoft.Extensions.DependencyInjection. Pass the same provider to tool discovery and invocation so injected parameters stay out of public MCP schemas. Each request resolves the active session under the existing operation lock. The Kismet query uses `ForExport(...).Filter(...).Page(...)`. Resolved symbol caches live for a single request to avoid stale results after edits or engine switches. Archive file and package indexes belong to a mounted session and are invalidated when key submission can change its files.

The xUnit stdio suite discovers every page of tools and invokes every registered tool. It checks explicit success and rejection cases, then follows multi-call editing, UE5 bytecode and material workflows. Keep that inventory in sync with discovery and the generated catalog.

The toolkit embeds the Markdown in [skills/uasset-toolkit](../skills/uasset-toolkit/SKILL.md) as assembly resources. `WorkflowGuides` removes the skill metadata and converts relative reference links to MCP resource URIs. The prompts, Markdown resources, and `get_workflow_guide` share that text. The release script includes the original files for clients that discover local skills. The stdio test checks all three interfaces and exercises version recovery on an unversioned package.

Asset tools run through `ToolHelpers.ExecuteAsync`, which holds the existing session operation lock across reads and edits. Asset sessions retain unsaved changes; closing, clearing, or reloading a dirty session requires explicit discard. Retoc's asynchronous process runner keeps its separate cancellation and timeout handling.

## Build and compatibility

The application remains one assembly. Its existing `MCP UAsset Toolkit` assembly/executable name, `MCP_UAsset_Toolkit.Source.*` namespaces, public types, MCP names, and JSON contracts are retained. Moving files into feature directories does not rename these contracts.

The root solution groups the application, tests, and upstream dependency. `Directory.Build.props` imports `eng/Toolkit.props` only for the two toolkit projects, preserving their nullable and implicit-using settings. Each project keeps its target framework and project-specific options. The existing `Directory.Build.targets` compression-package override still applies to UAssetAPI without editing the submodule.

`Directory.Packages.props` centralizes NuGet versions for the two .NET 11 projects. UAssetAPI keeps its own .NET 10 target. CUE4Parse-Conversion requires ImageSharp 3.1.12 exactly. The toolkit pins its transitive dependency to patched 3.2.1, so NuGet reports NU1608. The alternate NuGet resolver keeps that runtime dependency in the graph on the 11.0.1xx SDK. Recheck the override and resolver when upgrading the converter.

`eng/Verify.ps1` builds and tests the solution. `eng/Test-Stdio.ps1` checks live MCP discovery, version changes, mappings, and shutdown. Its `-UpdateCatalog` option refreshes `docs/TOOLS.md`. `eng/Release.ps1` packages a versioned Windows executable and checksum. Both CI workflows run `eng/Invoke-Sonda.ps1` and upload SARIF.

See the [quick start](../README.md#quick-start) for client configuration and the [development guide](DEVELOPMENT.md) for builds, tests, and releases.
