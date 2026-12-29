# Offline preflight. No Steam login, upload, or file changes inside the mod.
[CmdletBinding()]
param([switch]$VerifyOnly)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\Deploy.ps1"
$repo = (Get-Item -LiteralPath "$PSScriptRoot\..").FullName
$package = Join-Path $repo 'dist\DeepSpaceTransit'
$media = Join-Path $repo 'workshop'
$preview = Join-Path $media 'preview.png'
$vdf = Join-Path $media 'DeepSpaceTransit.local.vdf'
$stamp = Get-TransitPackageStamp $package
$manifest = ([xml](Get-Content -LiteralPath "$package\manifest.xml" -Encoding UTF8 -Raw)).Manifest
$version = $manifest.ModVersion
if ($version -notmatch '^\d+\.\d+\.\d+$' -or
    [Reflection.AssemblyName]::GetAssemblyName("$package\DeepSpaceTransit.dll").Version.ToString(3) -ne $version -or
    (Get-FileHash -LiteralPath "$repo\mods\DeepSpaceTransit\manifest.xml").Hash -ne $stamp.Substring(0,64)) {
    throw 'Version or manifest mismatch. Rebuild before preparing the Workshop item.'
}

# The exact pair checked by the game scanner must also be in the release ZIP.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead("$repo\dist\DeepSpaceTransit-$version.zip")
try {
    if ($zip.Entries.Count -ne 2) { throw 'Unexpected files in release archive.' }
    $packed = foreach ($name in 'manifest.xml','DeepSpaceTransit.dll') {
        $entry = @($zip.Entries | Where-Object { $_.FullName.Replace('\','/') -ceq "DeepSpaceTransit/$name" })
        if ($entry.Count -ne 1) { throw "Invalid ZIP path for $name" }
        $stream = $entry[0].Open()
        try { (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash } finally { $stream.Dispose() }
    }
    if (($packed -join '') -ne $stamp) { throw 'Package differs from release archive.' }
} finally { $zip.Dispose() }

$png = [IO.File]::ReadAllBytes($preview)
if ($png.Length -lt 24 -or $png.Length -ge 1MB -or
    [BitConverter]::ToString($png,0,8) -ne '89-50-4E-47-0D-0A-1A-0A' -or
    [BitConverter]::ToUInt32($png,16) -ne [BitConverter]::ToUInt32($png,20)) {
    throw 'Expected a square Workshop preview PNG below 1 MiB.'
}
# The five gallery files are page media. Never add them to the game package.
Add-Type -AssemblyName System.Drawing
$gallery = '01-map.jpg','02-origins.jpg','03-fleet.jpg','04-track.jpg','05-estate.jpg'
$hashes = foreach ($name in $gallery) {
    $file = Get-Item -LiteralPath "$media\gallery\$name"
    if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $file.Length -ge 1MB) {
        throw "Invalid gallery image: $name"
    }
    $image = [Drawing.Image]::FromFile($file.FullName)
    try {
        if ($image.RawFormat.Guid -ne [Drawing.Imaging.ImageFormat]::Jpeg.Guid -or
            $image.Width -ne 1600 -or $image.Height -ne 900) { throw "Expected a 1600x900 JPEG: $name" }
    } finally { $image.Dispose() }
    (Get-FileHash -LiteralPath $file.FullName).Hash
}
if (@($hashes | Sort-Object -Unique).Count -ne $gallery.Length) { throw 'Duplicate gallery image.' }
$description = (Get-Content -LiteralPath "$media\description.txt" -Raw -Encoding UTF8).Trim().Replace("`r`n","`n")
if (!$description -or $description -match '["\\\x00]') { throw 'Invalid description for quoted VDF value.' }
if ($description -notmatch '[\u4e00-\u9fff]' -or $description -notmatch '\[h1\]Deep Space Transit\[/h1\]' -or
    [Text.Encoding]::UTF8.GetByteCount($description) -ge 8000) { throw 'Check bilingual description and byte length.' }
if ($VerifyOnly) {
    Write-Output "Verified v$version / ZIP / 2 files / cover / 5 gallery images / bilingual description. No VDF changes or upload."
    return
}
$title = $manifest.Name + ' | Deep Space Transit'
if ($title -match '["\\\r\n]') { throw 'Invalid Workshop title.' }
$text = @"
"workshopitem"
{
    "appid"           "4348910"
    "publishedfileid" "0"
    "contentfolder"   "$($package.Replace('\','\\'))"
    "previewfile"     "$($preview.Replace('\','\\'))"
    "visibility"      "2"
    "title"           "$title"
    "description"     "$description"
    "changenote"      "Deep Space Transit v$version"
}
"@
# Keep the item ID from the publishing client in this file. Never reset an
# assigned ID or replace an author's edited visibility, title or description.
if (Test-Path -LiteralPath $vdf) {
    if ([IO.File]::ReadAllText($vdf).Replace("`r`n","`n") -cne $text.Replace("`r`n","`n")) {
        throw "Keep the existing VDF and its publishedfileid. Review it before updating: $vdf"
    }
} else {
    $data = [Text.Encoding]::UTF8.GetBytes($text)
    $output = [IO.File]::Open($vdf, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try { $output.Write($data, 0, $data.Length) } finally { $output.Dispose() }
}
Write-Output "Verified v$version / 2 files / preview $($png.Length) bytes / visibility 2 (private). No upload."
Write-Output $vdf
