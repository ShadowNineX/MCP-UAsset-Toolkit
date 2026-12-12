[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Tag
)

$ErrorActionPreference = 'Stop'
# SemVer 2.0 without build metadata: no leading zeroes in core or numeric prerelease identifiers.
$number = '(?:0|[1-9][0-9]*)'
$identifier = '(?:0|[1-9][0-9]*|[0-9]*[A-Za-z-][0-9A-Za-z-]*)'
if ($Tag -cnotmatch "\Av$number\.$number\.$number(?:-$identifier(?:\.$identifier)*)?\z") {
    throw 'Tag must be vX.Y.Z with an optional valid SemVer prerelease, for example v2.0.0-rc.1.'
}
$version = $Tag.Substring(1)
$root = Split-Path -Parent $PSScriptRoot
$releaseDirectory = Join-Path $root 'artifacts/release'
$zip = Join-Path $releaseDirectory "MCP-UAsset-Toolkit-$Tag-win-x64.zip"
$checksum = "$zip.sha256"
if ((Test-Path -LiteralPath $zip) -or (Test-Path -LiteralPath $checksum)) {
    throw "Release output already exists: $zip or $checksum. Move it before packaging again."
}
# Fresh output directories keep prior publish files and configuration out of the archive.
$work = Join-Path $root ("artifacts/release-work/" + [guid]::NewGuid().ToString('N'))
$publish = Join-Path $work 'publish'
$package = Join-Path $work 'package'
New-Item -ItemType Directory -Path $package -Force | Out-Null
& (Join-Path $PSScriptRoot 'Verify.ps1') -Configuration Release -Publish -PublishDirectory $publish -ToolkitVersion $version
$executable = Join-Path $publish 'MCP UAsset Toolkit.exe'
& (Join-Path $PSScriptRoot 'Test-Stdio.ps1') -Executable $executable -ExpectedVersion $version
Get-ChildItem -LiteralPath $publish -File -Recurse | Where-Object { $_.Extension -ine '.pdb' -and $_.Name -ine 'UAssetAPI.xml' } | ForEach-Object {
    $relative = [IO.Path]::GetRelativePath($publish, $_.FullName)
    $destination = Join-Path $package $relative
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    Copy-Item -LiteralPath $_.FullName -Destination $destination
}
Copy-Item -LiteralPath (Join-Path $root 'UAssetAPI/LICENSE') -Destination (Join-Path $package 'UAssetAPI-LICENSE.txt')
Copy-Item -LiteralPath (Join-Path $root 'UAssetAPI/NOTICE.md') -Destination (Join-Path $package 'UAssetAPI-NOTICE.md')
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $package
$skill = Join-Path $package 'skills/uasset-toolkit'
New-Item -ItemType Directory -Path (Join-Path $skill 'references') -Force | Out-Null
foreach ($file in @('SKILL.md', 'references/editing.md', 'references/archives.md')) {
    Copy-Item -LiteralPath (Join-Path $root "skills/uasset-toolkit/$file") -Destination (Join-Path $skill $file)
}
New-Item -ItemType Directory -Path $releaseDirectory -Force | Out-Null
Compress-Archive -Path (Join-Path $package '*') -DestinationPath $zip
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText($checksum, "$hash  $([IO.Path]::GetFileName($zip))`n", [Text.UTF8Encoding]::new($false))
Write-Host "Release archive: $zip"
Write-Host "SHA256: $checksum"
