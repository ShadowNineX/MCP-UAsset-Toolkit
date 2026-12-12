# Building and releasing MCP UAsset Toolkit

For the prebuilt Windows application and client setup, see the [quick start](../README.md#quick-start).

## Build from source

Use Windows x64, Git, PowerShell 7, and the .NET 11 SDK. Run the following commands in PowerShell.

```powershell
git clone --recurse-submodules https://github.com/ShadowNineX/MCP-UAsset-Toolkit.git
Set-Location MCP-UAsset-Toolkit
```

For an existing checkout, run `git submodule update --init --recursive` from the repository root. The [UAssetAPI](https://github.com/atenfyr/UAssetAPI) submodule supplies the asset library and test fixtures.

```powershell
./eng/Verify.ps1 -Publish
./eng/Test-Stdio.ps1 -Executable './artifacts/publish/Release/MCP UAsset Toolkit.exe'
```

The first command restores dependencies, builds and tests Debug and Release in sequence, then publishes a self-contained executable. The second launches that executable and checks MCP tool discovery, live engine changes, asset loading, mappings, PNG export, and clean shutdown.

Run one build at a time in each checkout. UAssetAPI creates and removes `git_commit.txt` during its build.

## Run focused checks

| Goal | Command |
| --- | --- |
| Build and test Debug only | `./eng/Verify.ps1 -Configuration Debug` |
| Build and test Release only | `./eng/Verify.ps1 -Configuration Release` |
| Run the toolkit tests after a Debug build | `dotnet test --solution MCP.UAssetToolkit.slnx --configuration Debug --no-build` |
| Run the same Sonda checks as CI | `./eng/Invoke-Sonda.ps1` |

[global.json](../global.json) selects the SDK and Microsoft.Testing.Platform for the xUnit suite. The tests use small fixtures from UAssetAPI and create temporary `.pak` files. Some tests skip when optional binaries or symlink permissions are unavailable. The root solution excludes UAssetAPI’s own test suite.

[The Sonda script](../eng/Invoke-Sonda.ps1) downloads a pinned [Sonda](https://github.com/lvaoliveira/sonda) executable on first use and verifies its SHA-256 digest before running it. It scans toolkit source and tests using [sonda.toml](../sonda.toml) and writes `artifacts/sonda.sarif`. Both [build CI](../.github/workflows/build.yml) and [release CI](../.github/workflows/release.yml) run the check and upload the report.

## Dependencies and project layout

UAssetAPI handles asset edits and saves. [CUE4Parse and CUE4Parse-Conversion](https://github.com/FabianFG/CUE4Parse) handle archives and media. The [MCP C# SDK](https://github.com/modelcontextprotocol/csharp-sdk) provides the stdio transport. The toolkit manages NuGet versions in [Directory.Packages.props](../Directory.Packages.props).

See [architecture](ARCHITECTURE.md) for the source layout and ImageSharp version constraint. See [UAssetAPI’s license](https://github.com/atenfyr/UAssetAPI/blob/05910ba8f6d278201120e10d87adbb06dfb3a097/LICENSE) and each upstream project for its terms.

## Release from a Git tag

### Test packaging locally

Choose an unused version. The examples below use `v2.1.1`.

```powershell
./eng/Release.ps1 -Tag v2.1.1
```

The script verifies the Release build and checks the version reported over stdio. It writes the Windows ZIP and its `.sha256` file to `artifacts/release/`. It leaves Git and GitHub unchanged. Move earlier outputs aside before repeating the same version.

### Publish to GitHub

Review [the release notes](../eng/ReleaseNotes.md) and wait for the intended commit to pass CI. Check that `HEAD` is the commit you want to release, then create and push its tag.

```powershell
git log -1 --oneline
git tag -a v2.1.1 -m "MCP UAsset Toolkit v2.1.1"
git push origin refs/tags/v2.1.1
```

Pushing the tag starts the [release workflow](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/actions/workflows/release.yml). A push to `main` alone runs build CI. Use `vMAJOR.MINOR.PATCH` for a stable release or a suffix such as `-rc.1` for a prerelease. The packaging script rejects build metadata and leading zeroes in numeric version components.

The workflow runs Sonda, builds and tests the tagged commit, checks the packaged executable over stdio, and creates a GitHub release with the ZIP, SHA-256 checksum, and release notes. Confirm the tag and both assets on the [releases page](https://github.com/ShadowNineX/MCP-UAsset-Toolkit/releases).
