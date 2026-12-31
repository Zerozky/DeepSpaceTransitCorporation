[CmdletBinding()]
param(
    [string]$GameDir = $env:PROBABLY_STOLEN_DIR,
    [switch]$Deploy
)
$ErrorActionPreference = 'Stop'
$localPath = Join-Path $PSScriptRoot 'GameDir.local.txt'
if (!$GameDir -and (Test-Path -LiteralPath $localPath -PathType Leaf)) {
    $GameDir = [IO.File]::ReadAllText($localPath).Trim()
}
if (!$GameDir) { throw 'Specify -GameDir or set PROBABLY_STOLEN_DIR to your Probably Stolen install directory.' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_HOME = "$PSScriptRoot\.tools\home"
$env:NUGET_PACKAGES = "$PSScriptRoot\.tools\packages"
$env:DOTNET_ROOT = "$PSScriptRoot\.tools\dotnet"
$dotnet = "$env:DOTNET_ROOT\dotnet.exe"
$managed = Join-Path $GameDir 'Probably Stolen_Data\Managed'
if (!(Test-Path -LiteralPath "$managed\Assembly-CSharp.dll")) { throw 'Game not found. Specify -GameDir.' }
if (!(Test-Path -LiteralPath $dotnet)) {
    $dotnet = (Get-Command dotnet.exe).Source
    $env:DOTNET_ROOT = Split-Path -Parent $dotnet
}
$project = "$PSScriptRoot\mods\DeepSpaceTransit"
$out = "$PSScriptRoot\dist\DeepSpaceTransit"
$files = 'manifest.xml','DeepSpaceTransit.dll'
& $dotnet build "$PSScriptRoot\tests\TransitChecks.csproj" -c Release "-p:GameDir=$GameDir"
if ($LASTEXITCODE) { throw 'Build failed.' }
New-Item -Path $out -ItemType Directory -Force | Out-Null
Copy-Item -LiteralPath "$project\manifest.xml","$project\bin\Release\netstandard2.1\DeepSpaceTransit.dll" -Destination $out
if (Get-ChildItem -LiteralPath $out -Force | Where-Object { $_.Name -notin $files }) { throw 'Unexpected file in distribution folder.' }
& $dotnet "$PSScriptRoot\tests\bin\Release\net10.0\TransitChecks.dll" $managed $out
if ($LASTEXITCODE) { throw 'Verification failed. Deployment cancelled.' }
$version = ([xml](Get-Content -LiteralPath "$out\manifest.xml" -Encoding UTF8 -Raw)).Manifest.ModVersion
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid mod version.' }
Compress-Archive -LiteralPath $out -DestinationPath "$PSScriptRoot\dist\DeepSpaceTransit-$version.zip" -Force
if ($Deploy) {
    . "$PSScriptRoot\scripts\Deploy.ps1"
    Install-TransitPackage -GameDir $GameDir -Package $out
}
