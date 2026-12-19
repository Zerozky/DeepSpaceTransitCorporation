$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\..\scripts\Deploy.ps1"
$repo = (Get-Item -LiteralPath "$PSScriptRoot\..").FullName
$fixture = Join-Path $repo ("deployment-test-" + [guid]::NewGuid().ToString('N'))
$source = Join-Path $fixture 'dist'
$destination = Join-Path $fixture 'Mods\DeepSpaceTransit'
$work = Join-Path $fixture '.DeepSpaceTransit-deploy'
function Assert-DeploymentFailure([string]$message) {
    try { Install-TransitPackage $fixture $source }
    catch {
        if ($_.Exception.Message -notlike "*$message*") { throw }
        return
    }
    throw "Missing expected failure: $message"
}
# Isolate process detection. Inject an error only once the new directory is installed.
function Get-Process { param($Name, $ErrorAction) if ($running) { 'simulated game' } }
function Get-FileHash {
    param($LiteralPath)
    if ($inject -and $LiteralPath -eq "$destination\manifest.xml" -and
        (Get-Content -LiteralPath "$destination\DeepSpaceTransit.dll" -Raw) -eq 'new') {
        throw 'Injected post-swap failure'
    }
    Microsoft.PowerShell.Utility\Get-FileHash -LiteralPath $LiteralPath
}
New-Item -ItemType Directory -Path $fixture | Out-Null
try {
    New-Item -ItemType Directory -Path $source | Out-Null
    $xml = '<Manifest><ID>zeroz_deep_space_transit</ID><ModVersion>1</ModVersion></Manifest>'
    [IO.File]::WriteAllText("$source\manifest.xml", $xml)
    [IO.File]::WriteAllText("$source\DeepSpaceTransit.dll", 'old')
    $original = Get-TransitPackageStamp $source
    $running = $true
    $inject = $false
    Assert-DeploymentFailure 'Close Probably Stolen'
    $running = $false
    Install-TransitPackage $fixture $source
    if ((Get-TransitPackageStamp $destination) -ne $original) { throw 'First install mismatch' }
    [IO.File]::WriteAllText("$source\manifest.xml", $xml.Replace('1','2'))
    [IO.File]::WriteAllText("$source\DeepSpaceTransit.dll", 'new')
    $inject = $true
    Assert-DeploymentFailure 'Injected post-swap failure'
    if ((Get-TransitPackageStamp $destination) -ne $original -or (Test-Path -LiteralPath $work)) { throw 'Rollback mismatch' }
    $inject = $false
    [IO.File]::WriteAllText("$destination\extra.txt", 'keep')
    Assert-DeploymentFailure 'Unexpected package contents'
    if ((Get-Content -LiteralPath "$destination\extra.txt" -Raw) -ne 'keep') { throw 'Existing data lost' }
    [IO.File]::Delete("$destination\extra.txt")
    [IO.File]::WriteAllText("$destination\manifest.xml", '<Manifest><ID>other</ID></Manifest>')
    Assert-DeploymentFailure 'Different mod'
    [IO.File]::WriteAllText("$destination\manifest.xml", $xml)
    Install-TransitPackage $fixture $source
    if ((Get-TransitPackageStamp $destination) -ne (Get-TransitPackageStamp $source)) { throw 'Upgrade mismatch' }
    New-Item -ItemType Directory -Path $work | Out-Null
    Assert-DeploymentFailure 'Inspect existing deployment'
    Write-Output 'PASS game running, first install, rollback, unexpected files, foreign mod, upgrade, interrupted transaction'
}
finally {
    $resolved = (Resolve-Path -LiteralPath $fixture).Path
    if ($resolved -eq $fixture -and [IO.Path]::GetDirectoryName($resolved) -eq $repo -and
        [IO.Path]::GetFileName($resolved) -match '^deployment-test-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
