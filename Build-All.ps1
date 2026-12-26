$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $sdk = Join-Path $PSScriptRoot 'work\sdk\dotnet.exe'
    if (!(Test-Path $sdk)) { $sdk = 'dotnet' }
    & $sdk publish outputs\TrackerSource -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true --artifacts-path "$PSScriptRoot\work\artifacts" -o "$PSScriptRoot\outputs\Tracker"
    if ($LASTEXITCODE) { throw 'Tracker build failed' }
    & .\outputs\Tracker\aap-headtracker.exe wpods-test
    if ($LASTEXITCODE) { throw 'Pipe test failed' }
    & .\outputs\Build.ps1
    if ($LASTEXITCODE) { throw 'AirBridge build failed' }
} finally { Pop-Location }
