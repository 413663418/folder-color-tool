$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'FolderHeat.csproj'
$dist = Join-Path $PSScriptRoot 'dist'
$build = Join-Path (Split-Path $PSScriptRoot) 'artifacts/CutoutBuild'
$assets = Join-Path $build 'downloads'
$props = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup
$zip = Join-Path $dist "FolderHeat-CSharp-v$($props.Version).zip"

function Get-BuildAsset($Name, $Url, $Hash) {
    $destination = Join-Path $assets $Name
    if ((Test-Path -LiteralPath $destination) -and
        (Get-FileHash -LiteralPath $destination).Hash -eq $Hash) { return }
    $download = Join-Path $assets ([guid]::NewGuid().ToString('N') + '.download')
    try {
        Invoke-WebRequest -Uri $Url -OutFile $download -UseBasicParsing
        if ((Get-FileHash -LiteralPath $download).Hash -ne $Hash) { throw "Checksum mismatch for $Name." }
        Move-Item -LiteralPath $download -Destination $destination -Force
    } finally {
        if (Test-Path -LiteralPath $download) { Remove-Item -LiteralPath $download }
    }
}

$paths = @{
    TEMP = 'tmp'
    TMP = 'tmp'
    DOTNET_CLI_HOME = 'cli'
    NUGET_PACKAGES = 'packages'
    NUGET_HTTP_CACHE_PATH = 'http'
    NUGET_PLUGINS_CACHE_PATH = 'plugins'
}
$previous = @{}
try {
    foreach ($name in $paths.Keys) {
        $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        $path = Join-Path $build $paths[$name]
        New-Item -ItemType Directory -Path $path -Force | Out-Null
        [Environment]::SetEnvironmentVariable($name, $path, 'Process')
    }
    New-Item -ItemType Directory -Path $assets,$dist -Force | Out-Null
    Get-BuildAsset 'u2netp.onnx' 'https://github.com/danielgatis/rembg/releases/download/v0.0.0/u2netp.onnx' '309C8469258DDA742793DCE0EBEA8E6DD393174F89934733ECC8B14C76F4DDD8'
    Get-BuildAsset 'U2Net-LICENSE.txt' 'https://raw.githubusercontent.com/xuebinqin/U-2-Net/master/LICENSE' 'C71D239DF91726FC519C6EB72D318EC65820627232B2F796219E87DCF35D0AB4'
    dotnet build $project -c Release --source 'https://api.nuget.org/v3/index.json' --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

    $output = Join-Path $PSScriptRoot "bin/Release/$($props.TargetFramework)"
    $files = @(
        Join-Path $output "$($props.AssemblyName).exe"
        Join-Path $output "$($props.AssemblyName).exe.config"
        Join-Path $output 'cutout'
        Join-Path $PSScriptRoot 'README.md'
        Join-Path $PSScriptRoot 'LICENSE'
    )
    $files += @(Get-ChildItem -LiteralPath $output -File -Filter '*.dll' | ForEach-Object FullName)
    Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
    Get-FileHash -LiteralPath $zip -Algorithm SHA256
} finally {
    foreach ($name in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process')
    }
}
