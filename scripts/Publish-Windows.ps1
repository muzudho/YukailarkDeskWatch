[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$artifacts = Join-Path $repository 'artifacts'
$buildArtifacts = Join-Path $artifacts 'windows-publish'
$version = ([xml](Get-Content -LiteralPath (Join-Path $repository 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
$name = "YukailarkDeskWatch-v$version-win-x64"
$stagingParent = Join-Path $artifacts ('package-staging-' + [Guid]::NewGuid().ToString('N'))
$distribution = Join-Path $stagingParent $name
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_USE_MSBUILD_SERVER = '0'

New-Item -ItemType Directory -Path $distribution -Force | Out-Null
try {
    dotnet publish (Join-Path $repository 'src/YukailarkDeskWatch.App/YukailarkDeskWatch.App.csproj') -c Release -r win-x64 --self-contained true --artifacts-path $buildArtifacts --disable-build-servers -p:UseSharedCompilation=false -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false -o $distribution
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

    foreach ($file in @('LICENSE', 'README.md', 'CHANGELOG.md', 'THIRD-PARTY-NOTICES.md')) {
        Copy-Item -LiteralPath (Join-Path $repository $file) -Destination $distribution
    }
    $publicDocs = Join-Path $distribution 'docs'
    New-Item -ItemType Directory -Path $publicDocs -Force | Out-Null
    foreach ($file in @('ARCHITECTURE.md', 'DEVELOPMENT_DIARY.md', 'FOLDER-INVESTIGATION.md')) {
        Copy-Item -LiteralPath (Join-Path $repository ('docs/' + $file)) -Destination $publicDocs
    }
    $licenses = Join-Path $distribution 'licenses'
    New-Item -ItemType Directory -Path $licenses -Force | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $repository 'third_party/licenses') -File | Copy-Item -Destination $licenses
    Copy-Item -LiteralPath (Join-Path $repository 'third_party/StationeryUI/LICENSE') -Destination (Join-Path $licenses 'StationeryUI-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $repository 'third_party/StationeryUI/UPSTREAM-NOTICES.md') -Destination (Join-Path $licenses 'StationeryUI-UPSTREAM-NOTICES.md')

    $assets = Get-Content -LiteralPath (Join-Path $buildArtifacts 'obj/YukailarkDeskWatch.App/project.assets.json') -Raw | ConvertFrom-Json -AsHashtable
    $deps = Get-Content -LiteralPath (Join-Path $distribution 'YukailarkDeskWatch.deps.json') -Raw | ConvertFrom-Json -AsHashtable
    $runtimePackages = @($deps.libraries.Keys | Where-Object { $_ -like 'runtimepack.Microsoft.NETCore.App.Runtime.*/*' -or $_ -like 'runtimepack.Microsoft.WindowsDesktop.App.Runtime.*/*' })
    if ($runtimePackages.Count -ne 2) { throw 'Expected .NET and Windows Desktop runtime metadata.' }
    foreach ($package in $runtimePackages) {
        $parts = ($package -replace '^runtimepack\.', '') -split '/', 2
        $packageDirectory = $null
        foreach ($cache in $assets.packageFolders.Keys) {
            $candidate = Join-Path $cache ($parts[0].ToLowerInvariant() + '/' + $parts[1])
            if (Test-Path -LiteralPath $candidate -PathType Container) { $packageDirectory = $candidate; break }
        }
        if (-not $packageDirectory) { throw "Runtime package not found: $package" }
        $copied = 0
        foreach ($file in @('LICENSE', 'LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')) {
            $source = Join-Path $packageDirectory $file
            if (Test-Path -LiteralPath $source -PathType Leaf) {
                Copy-Item -LiteralPath $source -Destination (Join-Path $licenses ($parts[0] + '-' + $parts[1] + '-' + $file + '.txt'))
                $copied++
            }
        }
        if ($copied -eq 0) { throw "License not found: $package" }
    }
    if (-not (Test-Path -LiteralPath (Join-Path $distribution 'SDL2.dll'))) { throw 'SDL2.dll missing.' }
    if (-not ((Test-Path -LiteralPath (Join-Path $distribution 'openal.dll')) -or (Test-Path -LiteralPath (Join-Path $distribution 'soft_oal.dll')))) { throw 'OpenAL DLL missing.' }

    $zip = Join-Path $artifacts ($name + '.zip')
    Compress-Archive -LiteralPath $distribution -DestinationPath $zip -Force
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath (Join-Path $artifacts ($name + '.sha256')) -Value ($hash + '  ' + $name + '.zip') -Encoding ascii
    Write-Output $zip
}
finally {
    # Delete only the random staging directory created by this invocation.
    $resolvedStaging = [IO.Path]::GetFullPath($stagingParent)
    $artifactPrefix = [IO.Path]::GetFullPath($artifacts).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    if (-not $resolvedStaging.StartsWith($artifactPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe staging path.' }
    if (Test-Path -LiteralPath $resolvedStaging) { Remove-Item -LiteralPath $resolvedStaging -Recurse -Force }
}
