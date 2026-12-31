# Source atlas columns: ore, commerce, tourism, research. Leave a 4 px gutter
# around each 248 px sprite to keep bilinear sampling inside its own tile.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Join-Path $PSScriptRoot '../art/masters'
$stations = [Drawing.Bitmap]::new("$root/station-specialties.png")
$districts = [Drawing.Bitmap]::new("$root/district-specialties.png")
$atlas = [Drawing.Bitmap]::new(1024, 1280)
$g = [Drawing.Graphics]::FromImage($atlas)
try {
    if ($stations.Size -ne [Drawing.Size]::new(1448,1086) -or $districts.Size -ne [Drawing.Size]::new(1774,887)) {
        throw 'Confirm sprite boundaries before processing different source sheets.'
    }
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    for ($row = 0; $row -lt 5; $row++) {
        for ($col = 0; $col -lt 4; $col++) {
            $x = $col * 256 + 4
            $y = $row * 256 + 4
            $g.SetClip([Drawing.Rectangle]::new($x,$y,248,248))
            if ($row -lt 3) {
                # Align all platform rails at 80 percent height regardless of roof height.
                $rail = @(241,580,985)[$row]
                $left = @(2,364,726,1088)[$col]
                $from = [Drawing.Rectangle]::new($left,($rail-287),358,358)
                $to = [Drawing.Rectangle]::new($x,$y,248,248)
                $g.DrawImage($stations,$to,$from,[Drawing.GraphicsUnit]::Pixel)
            } else {
                $left = [int][Math]::Round($col * 443.5)
                $from = [Drawing.Rectangle]::new($left,(($row-3)*444),443,443)
                $to = [Drawing.Rectangle]::new(($x+4),($y+4),240,240)
                $g.DrawImage($districts,$to,$from,[Drawing.GraphicsUnit]::Pixel)
            }
        }
    }
    $atlas.Save("$PSScriptRoot/../mods/DeepSpaceTransit/Art/Specialties.png", [Drawing.Imaging.ImageFormat]::Png)
} finally {
    $g.Dispose()
    $atlas.Dispose()
    $districts.Dispose()
    $stations.Dispose()
}
