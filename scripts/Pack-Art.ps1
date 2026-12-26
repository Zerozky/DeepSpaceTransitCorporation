# Windows PowerShell / pwsh on Windows. Same slot order as ArtPanel.cs.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$source = Join-Path $PSScriptRoot '../art/masters'
$target = New-Item -ItemType Directory -Force -Path "$PSScriptRoot/../mods/DeepSpaceTransit/Art"
$slots = @(
    'wind-1', 'wind-2', 'wind-3', 'elm-1', 'elm-2', 'elm-3', 'central-1', 'central-2', 'central-3',
    'lot', 'housing', 'office', 'mall', 'hotel', 'shop', 'construction',
    'shuttle', 'commuter', 'wide', 'express', 'luxury', 'liner'
)
$atlas = [Drawing.Bitmap]::new(1280, 1280)
$g = [Drawing.Graphics]::FromImage($atlas)
try {
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $slot = 0
    foreach ($name in $slots) {
        $image = [Drawing.Bitmap]::new("$source/$name.png")
        try {
            $columns = if ($slot -lt 16) { 1 } else { 2 }
            $size = if ($columns -eq 1) { 512 } else { 384 }
            if ($image.Height -ne $size -or $image.Width -ne $size * $columns) { throw "Bad dimensions: $name" }
            # Top left 6x6 cells hold 3x3 large station previews.
            if ($slot -lt 9) {
                $x = $slot % 3 * 320 + 4
                $y = [Math]::Floor($slot / 3) * 320 + 4
                $g.DrawImage($image, [Drawing.Rectangle]::new($x, $y, 312, 312))
            }
            # Right two columns and bottom two rows hold thumbnails and ships.
            $cell = if ($slot -lt 12) { 6 + $slot % 2 + 8 * [Math]::Floor($slot / 2) }
                    elseif ($slot -lt 16) { 48 + $slot - 12 }
                    else { 52 + ($slot - 16) * 2 }
            $x = $cell % 8 * 160 + 2 * $columns
            $y = [Math]::Floor($cell / 8) * 160 + 2
            $g.DrawImage($image, [Drawing.Rectangle]::new($x, $y, (156 * $columns), 156))
            $slot++
        } finally { $image.Dispose() }
    }
    $atlas.Save("$($target.FullName)/Transit.png", [Drawing.Imaging.ImageFormat]::Png)
} finally {
    $g.Dispose()
    $atlas.Dispose()
}
