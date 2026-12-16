$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'FolderHeat.csproj'
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root 'dist'
$props = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup
$exe = "$($props.AssemblyName).exe"
$zip = Join-Path $dist "FolderHeat-CSharp-v$($props.Version).zip"

dotnet build $project -c Release --source $PSScriptRoot --nologo
if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

New-Item -ItemType Directory -Path $dist -Force | Out-Null
$binary = Join-Path $dist $exe
Copy-Item -LiteralPath (Join-Path $PSScriptRoot "bin/Release/$($props.TargetFramework)/$exe") -Destination $binary
$files = $binary, (Join-Path $PSScriptRoot 'README.md'), (Join-Path $root 'LICENSE')
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
Get-FileHash -LiteralPath $zip -Algorithm SHA256
