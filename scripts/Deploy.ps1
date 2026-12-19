function Get-TransitPackageStamp([string]$Path) {
    $directory = Get-Item -LiteralPath $Path -Force
    if (!$directory.PSIsContainer -or ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unsafe package directory: $Path"
    }
    $items = @(Get-ChildItem -LiteralPath $Path -Force)
    if ($items.Count -ne 2) { throw "Unexpected package contents: $Path" }
    foreach ($item in $items) {
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $item.Name -notin 'manifest.xml','DeepSpaceTransit.dll') { throw "Unexpected entry: $item" }
    }
    $manifest = Join-Path $Path 'manifest.xml'
    if (([xml](Get-Content -LiteralPath $manifest -Raw -Encoding UTF8)).Manifest.ID -cne 'zeroz_deep_space_transit') {
        throw "Different mod at $Path"
    }
    return (Get-FileHash -LiteralPath $manifest).Hash + (Get-FileHash -LiteralPath "$Path\DeepSpaceTransit.dll").Hash
}

function Install-TransitPackage([string]$GameDir, [string]$Package) {
    $ErrorActionPreference = 'Stop'
    $root = (Get-Item -LiteralPath $GameDir).FullName
    $mods = Join-Path $root 'Mods'
    $target = Join-Path $mods 'DeepSpaceTransit'
    $work = Join-Path $root '.DeepSpaceTransit-deploy'
    $stage = Join-Path $work 'candidate'
    $backup = Join-Path $work 'previous'
    $expected = Get-TransitPackageStamp $Package
    if (Get-Process -Name 'Probably Stolen' -ErrorAction SilentlyContinue) { throw 'Close Probably Stolen before deployment.' }
    [void][IO.Directory]::CreateDirectory($mods)
    if ((Get-Item -LiteralPath $mods -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unsafe Mods directory: $mods" }
    # Exclusive directory outside the mod scanner. Never reuse an interrupted transaction.
    if (Test-Path -LiteralPath $work) { throw "Inspect existing deployment before retrying: $work" }
    New-Item -ItemType Directory -Path $work | Out-Null
    $saved = $installed = $false
    $discard = $stage
    try {
        [void][IO.Directory]::CreateDirectory($stage)
        Copy-Item -LiteralPath "$Package\manifest.xml","$Package\DeepSpaceTransit.dll" -Destination $stage
        if ((Get-TransitPackageStamp $stage) -ne $expected) { throw 'Staging mismatch.' }
        $existing = Test-Path -LiteralPath $target
        if ($existing) { $old = Get-TransitPackageStamp $target }
        if (Get-Process -Name 'Probably Stolen' -ErrorAction SilentlyContinue) { throw 'Close Probably Stolen before deployment.' }
        if ($existing) {
            [IO.Directory]::Move($target, $backup)
            $saved = $true
        }
        [IO.Directory]::Move($stage, $target)
        $installed = $true
        if ((Get-TransitPackageStamp $target) -ne $expected) { throw 'Installation mismatch.' }
        $discard = $backup
    }
    catch {
        $failure = $_
        try {
            if ($installed) { [IO.Directory]::Move($target, $stage) }
            if ($saved) {
                [IO.Directory]::Move($backup, $target)
                if ((Get-TransitPackageStamp $target) -ne $old) { throw 'Restore mismatch.' }
            }
        }
        catch {
            $discard = $null
            throw "Deploy failed ($failure). Recovery failed ($_). Inspect $work and $target."
        }
        throw $failure
    }
    finally {
        if ($discard) {
            try {
                # Only remove the two known files. Leave unexpected entries for inspection.
                if (Test-Path -LiteralPath $discard) {
                    if ($discard -eq $backup -and (Get-TransitPackageStamp $backup) -ne $old) { throw 'Backup changed.' }
                    foreach ($name in 'manifest.xml','DeepSpaceTransit.dll') {
                        [IO.File]::Delete((Join-Path $discard $name))
                    }
                    [IO.Directory]::Delete($discard)
                }
                [IO.Directory]::Delete($work)
            }
            catch { Write-Warning "Inspect deployment leftovers at $work ($_)" }
        }
    }
    Write-Output "Deployed and verified: $target"
}
