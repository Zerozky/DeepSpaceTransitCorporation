# Run after build.ps1. Exercise only a disposable copy, never the author's item.
$ErrorActionPreference = 'Stop'
$repo = (Get-Item -LiteralPath "$PSScriptRoot\..").FullName
$fixture = Join-Path $repo ("workshop-test-" + [guid]::NewGuid().ToString('N'))
$package = Join-Path $fixture 'dist\DeepSpaceTransit'
$media = Join-Path $fixture 'workshop'
$script = Join-Path $fixture 'scripts\Prepare-Workshop.ps1'
$vdf = Join-Path $media 'DeepSpaceTransit.local.vdf'
function Assert-WorkshopRefusal([string]$reason) {
    try { & $script }
    catch {
        if ($_.Exception.Message -notlike "*$reason*") { throw }
        return
    }
    throw "Expected preflight to reject: $reason"
}
New-Item -Path $fixture -ItemType Directory | Out-Null
try {
    New-Item -ItemType Directory -Path $package,$media,"$fixture\scripts","$fixture\mods\DeepSpaceTransit" | Out-Null
    Copy-Item -LiteralPath "$repo\scripts\Deploy.ps1","$repo\scripts\Prepare-Workshop.ps1" -Destination "$fixture\scripts"
    Copy-Item -LiteralPath "$repo\mods\DeepSpaceTransit\manifest.xml" -Destination "$fixture\mods\DeepSpaceTransit"
    Copy-Item -LiteralPath "$repo\dist\DeepSpaceTransit\manifest.xml","$repo\dist\DeepSpaceTransit\DeepSpaceTransit.dll" -Destination $package
    $version = ([xml](Get-Content -LiteralPath "$package\manifest.xml" -Raw -Encoding UTF8)).Manifest.ModVersion
    Copy-Item -LiteralPath "$repo\dist\DeepSpaceTransit-$version.zip" -Destination "$fixture\dist"
    Copy-Item -LiteralPath "$repo\workshop\preview.png","$repo\workshop\description.txt" -Destination $media
    Copy-Item -LiteralPath "$repo\workshop\gallery" -Destination $media -Recurse
    $extra = Join-Path $package 'private.txt'
    [IO.File]::WriteAllText($extra, 'never upload')
    Assert-WorkshopRefusal 'Unexpected package contents'
    [IO.File]::Delete($extra)
    [IO.File]::AppendAllText("$package\DeepSpaceTransit.dll", 'changed')
    Assert-WorkshopRefusal 'differs from release archive'
    Copy-Item -LiteralPath "$repo\dist\DeepSpaceTransit\DeepSpaceTransit.dll" -Destination $package -Force
    [IO.File]::WriteAllBytes("$media\preview.png", (New-Object byte[] 1MB))
    Assert-WorkshopRefusal 'square Workshop preview'
    Copy-Item -LiteralPath "$repo\workshop\preview.png" -Destination $media -Force
    $last = "$media\gallery\05-estate.jpg"
    Copy-Item -LiteralPath "$media\preview.png" -Destination $last -Force
    Assert-WorkshopRefusal '1600x900 JPEG'
    Copy-Item -LiteralPath "$media\gallery\01-map.jpg" -Destination $last -Force
    Assert-WorkshopRefusal 'Duplicate gallery image'
    Copy-Item -LiteralPath "$repo\workshop\gallery\05-estate.jpg" -Destination $last -Force
    [IO.File]::WriteAllText("$media\description.txt", 'English only')
    Assert-WorkshopRefusal 'bilingual description'
    Copy-Item -LiteralPath "$repo\workshop\description.txt" -Destination $media -Force
    & $script -VerifyOnly
    if (Test-Path -LiteralPath $vdf) { throw 'Failed preflight created a descriptor' }
    & $script
    & $script
    $text = [IO.File]::ReadAllText($vdf)
    if ($text -notmatch '"appid"\s+"4348910"' -or $text -notmatch '"visibility"\s+"2"' -or
        $text -notmatch '"publishedfileid"\s+"0"' -or !$text.Contains($package.Replace('\','\\')) -or
        !$text.Contains([IO.File]::ReadAllText("$media\description.txt").Trim().Replace("`r`n","`n"))) {
        throw 'Incorrect initial VDF'
    }
    $assigned = $text -replace '("publishedfileid"\s+)"0"', '$1"1234567890"'
    [IO.File]::WriteAllText($vdf, $assigned)
    & $script -VerifyOnly
    Assert-WorkshopRefusal 'existing VDF'
    if ([IO.File]::ReadAllText($vdf) -cne $assigned) { throw 'Lost publishedfileid' }
    Write-Output 'PASS extra file, archive mismatch, cover, gallery, bilingual description, read-only verification, hidden VDF, idempotence and assigned ID protection'
}
finally {
    $resolved = (Resolve-Path -LiteralPath $fixture).Path
    if ($resolved -eq $fixture -and [IO.Path]::GetDirectoryName($resolved) -eq $repo -and
        [IO.Path]::GetFileName($resolved) -match '^workshop-test-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
