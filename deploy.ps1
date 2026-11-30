$ErrorActionPreference = 'Stop'
$proj = Join-Path $PSScriptRoot 'Oracle.csproj'
$out  = Join-Path $PSScriptRoot 'bin\Release'
$dest = "D:\Steam\steamapps\common\Phoenix Point\Mods\Oracle"
dotnet build $proj -c Release
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Copy-Item (Join-Path $out 'Oracle.dll') $dest -Force
$pdb = Join-Path $out 'Oracle.pdb'
if (Test-Path $pdb) { Copy-Item $pdb $dest -Force }
Copy-Item (Join-Path $PSScriptRoot 'meta.json') $dest -Force
$assetsSrc = Join-Path $PSScriptRoot 'Assets'
if (Test-Path $assetsSrc) { Copy-Item $assetsSrc $dest -Recurse -Force }
Write-Host "Deployed Oracle to $dest"
