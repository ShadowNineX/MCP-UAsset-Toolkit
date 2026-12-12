[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Executable,
    [string]$ExpectedVersion,
    [switch]$UpdateCatalog
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$start = [Diagnostics.ProcessStartInfo]::new((Resolve-Path -LiteralPath $Executable).Path)
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardInput = $true
$start.RedirectStandardOutput = $true
$start.StandardInputEncoding = [Text.UTF8Encoding]::new($false)
$start.StandardOutputEncoding = [Text.Encoding]::UTF8
$process = [Diagnostics.Process]::Start($start)

function Invoke-Request([string]$Method, [hashtable]$Parameters) {
    $id = [guid]::NewGuid().ToString()
    $request = @{ jsonrpc = '2.0'; id = $id; method = $Method; params = $Parameters }
    $process.StandardInput.WriteLine(($request | ConvertTo-Json -Compress -Depth 10))
    $line = $process.StandardOutput.ReadLineAsync().WaitAsync([TimeSpan]::FromSeconds(30)).GetAwaiter().GetResult()
    if (!$line) { throw "No stdio response to $Method" }
    $response = $line | ConvertFrom-Json -Depth 100
    if ($response.id -ne $id -or $response.error) { throw "Invalid response to $Method. $line" }
    return $response.result
}

function Invoke-ToolkitTool([string]$Name, [hashtable]$Arguments) {
    $result = Invoke-Request 'tools/call' @{ name = $Name; arguments = $Arguments }
    if ($result.isError) { throw "$Name failed. $($result.content[0].text)" }
    $payload = $result.content[0].text | ConvertFrom-Json
    if (!$payload.success) { throw "$Name failed. $($payload.error)" }
    return $payload.data
}

function Test-WorkflowGuides {
    $resources = (Invoke-Request 'resources/list' @{}).resources
    $prompts = (Invoke-Request 'prompts/list' @{}).prompts
    $guides = @{ start = 'prepare_asset'; editing = 'edit_asset'; archives = 'browse_archive' }
    foreach ($topic in $guides.Keys) {
        $uri = "uasset://guides/$topic"
        $name = $guides[$topic]
        if ($resources.uri -notcontains $uri -or $prompts.name -notcontains $name) { throw "Missing workflow $topic" }
        $content = (Invoke-Request 'resources/read' @{ uri = $uri }).contents[0]
        $prompt = (Invoke-Request 'prompts/get' @{ name = $name }).messages[0]
        $tool = Invoke-ToolkitTool 'get_workflow_guide' @{ topic = $topic }
        if ($content.mimeType -ne 'text/markdown' -or !$content.text.StartsWith('# ') -or
            $prompt.role -ne 'user' -or $prompt.content.text -cne $content.text -or
            $tool.guide -cne $content.text -or $tool.uri -cne $uri) { throw "Inconsistent workflow $topic" }
        if ($topic -eq 'start' -and ($content.text -notlike '*set_engine_version*' -or
            $content.text -notlike '*uasset://guides/archives*')) { throw 'Missing version guidance or embedded links.' }
    }
    foreach ($uri in @('engine://version', 'engine://supported')) {
        if ($resources.uri -notcontains $uri) { throw "Missing engine resource $uri" }
    }
    $supported = (Invoke-Request 'resources/read' @{ uri = 'engine://supported' }).contents[0].text | ConvertFrom-Json
    $listed = Invoke-ToolkitTool 'get_supported_engine_versions' @{}
    if (!$supported.count -or (Compare-Object $supported.versions.displayVersion $listed.versions.displayVersion)) {
        throw 'Supported engine resource differs from the tool.'
    }
}

try {
    $init = Invoke-Request 'initialize' @{ protocolVersion = '2025-11-25'; capabilities = @{}; clientInfo = @{ name = 'toolkit-smoke'; version = '1.0' } }
    if ($ExpectedVersion -and $init.serverInfo.version -cne $ExpectedVersion) { throw "Unexpected version $($init.serverInfo.version)" }
    $process.StandardInput.WriteLine('{"jsonrpc":"2.0","method":"notifications/initialized"}')
    $parameters = @{}
    $tools = do {
        $page = Invoke-Request 'tools/list' $parameters
        $page.tools
        $parameters.cursor = $page.nextCursor
    } while ($page.nextCursor)
    if ($tools.name -notcontains 'open_asset' -or ($tools.name | Sort-Object -Unique).Count -ne $tools.Count) { throw 'Invalid tool discovery.' }
    $catalog = Join-Path $root 'docs/TOOLS.md'
    if ($UpdateCatalog) {
        $header = (Get-Content $catalog -TotalCount 7) -replace '\*\*\d+ tools\*\*', "**$($tools.Count) tools**"
        $rows = foreach ($tool in $tools | Sort-Object name) {
            $required = $tool.inputSchema.required -join '`, `'
            $description = $tool.description.Replace('|', '\|')
            '| `{0}` | `{1}` | {2} |' -f $tool.name, $required, $description
        }
        Set-Content -LiteralPath $catalog -Value ($header + '| --- | --- | --- |' + $rows) -Encoding utf8NoBOM
    }
    $documented = Get-Content $catalog | ForEach-Object { if ($_ -match '^\| `([a-z0-9_]+)`') { $Matches[1] } }
    if (Compare-Object $tools.name $documented) { throw 'Stdio discovery differs from docs/TOOLS.md.' }

    if ($init.instructions -notlike '*get_engine_version*' -or $init.instructions -notlike '*set_engine_version*') {
        throw 'Missing startup guidance for engine selection.'
    }
    Test-WorkflowGuides
    $table = Join-Path $root 'UAssetAPI/UAssetAPI.Tests/TestAssets/TestManyAssets/Bloodstained/PB_DT_RandomizerRoomCheck.uasset'
    $response = Invoke-Request 'tools/call' @{ name = 'get_package_versions'; arguments = @{ filePath = $table } }
    $failure = $response.content[0].text | ConvertFrom-Json
    if ($failure.code -ne 'engine_version_required' -or $failure.nextTool -ne 'set_engine_version') {
        throw 'Unversioned package did not return recovery guidance.'
    }
    $null = Invoke-ToolkitTool 'set_engine_version' @{ version = '4.18' }
    $null = Invoke-ToolkitTool 'get_package_versions' @{ filePath = $table }
    $null = Invoke-ToolkitTool 'close_session' @{ filePath = $table }

    $asset = Join-Path $root 'UAssetAPI/UAssetAPI.Tests/TestAssets/TestEditorAssets/TestSoundClass.uasset'
    $null = Invoke-ToolkitTool 'set_engine_version' @{ version = '5.4' }
    $null = Invoke-ToolkitTool 'open_asset' @{ filePath = $asset; options = @{ engineVersion = '4.27' } }
    $changed = Invoke-ToolkitTool 'set_engine_version' @{ filePath = $asset; version = 'auto' }
    $current = Invoke-ToolkitTool 'get_engine_version' @{ filePath = $asset }
    $resource = Invoke-Request 'resources/read' @{ uri = 'engine://version' }
    $default = $resource.contents[0].text | ConvertFrom-Json
    if (!$changed.reloaded -or $current.engineVersion -ne 'UNKNOWN' -or $default.version -ne '5.4') { throw 'Version scopes did not stay independent.' }
    $null = Invoke-ToolkitTool 'set_engine_version' @{ version = '4.27' }
    $mappings = Invoke-ToolkitTool 'load_mappings' @{ mappingsFilePath = (Join-Path $root 'UAssetAPI/UAssetAPI.Tests/TestAssets/TestUE5_4/BlankGame/BlankGame_Dumper-7.usmap') }
    if (!$mappings.schemaCount) { throw 'No mapping schemas found.' }

    $clay = Join-Path $root 'UAssetAPI/UAssetAPI.Tests/TestAssets/TestManyAssets/Clay'
    $archive = Invoke-ToolkitTool 'open_archive_session' @{
        directory = (Join-Path $clay 'Engine/Content/EngineResources')
        game = 'GAME_UE5_1'
        mappingsPath = (Join-Path $clay 'Clay.usmap')
    }
    $files = Invoke-ToolkitTool 'list_archive_files' @{ sessionId = $archive.sessionId; query = 'WhiteSquareTexture.uasset' }
    $destination = Join-Path $root "artifacts/stdio/$([guid]::NewGuid().ToString('N'))"
    $export = Invoke-ToolkitTool 'export_archive_object' @{
        sessionId = $archive.sessionId
        virtualPath = $files.files[0].virtualPath
        objectName = 'WhiteSquareTexture'
        outputDirectory = $destination
        options = @{ textureFormat = 'Png' }
    }
    $png = [IO.File]::ReadAllBytes((Join-Path $destination $export.files[0]))
    if (![Convert]::ToHexString($png).StartsWith('89504E470D0A1A0A')) { throw 'Expected a PNG export.' }
    $null = Invoke-ToolkitTool 'close_archive_session' @{ sessionId = $archive.sessionId }

    $process.StandardInput.Close()
    if (!$process.WaitForExit(10000) -or $process.ExitCode -ne 0) { throw 'Stdio process did not exit cleanly on EOF.' }
    Write-Output "Stdio passed for $($init.serverInfo.version) with $($tools.Count) tools, guides, prompts, version recovery, live version changes, asset loading, mappings, PNG conversion and clean EOF."
}
finally {
    if (!$process.HasExited) { $process.Kill($true) }
    $process.Dispose()
}
