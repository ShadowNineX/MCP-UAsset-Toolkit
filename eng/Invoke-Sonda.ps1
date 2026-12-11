[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$version = '0.4.1'
$file = "sonda-$version-x86_64-windows.exe"
$sha256 = 'b4fa8c073b29f66c1ca361de28bc616bf38e478daff24d644518d629aedcef56'
$tools = New-Item -ItemType Directory -Force (Join-Path $root 'artifacts/tools')
$scanner = Join-Path $tools.FullName $file
if (!(Test-Path -LiteralPath $scanner)) {
    Invoke-WebRequest "https://github.com/lvaoliveira/sonda/releases/download/v$version/$file" -OutFile $scanner
}
if ((Get-FileHash -LiteralPath $scanner -Algorithm SHA256).Hash -ne $sha256) {
    throw "Sonda $version failed SHA-256 verification. Check $scanner before retrying."
}

Push-Location $root
try {
    # Apply the same full-project gate to branches, pull requests and tags.
    & $scanner scan . --new-code none --no-baseline --format sarif --output artifacts/sonda.sarif
    if ($LASTEXITCODE -eq 1) { throw 'Sonda quality gate failed. See artifacts/sonda.sarif.' }
    if ($LASTEXITCODE -ne 0) { throw "Sonda analysis failed with exit code $LASTEXITCODE." }
}
finally {
    Pop-Location
}
