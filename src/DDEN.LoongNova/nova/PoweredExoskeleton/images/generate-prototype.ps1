# Original right-facing LoongNova pixel equipment; no native artwork is read or copied.
# The game mirrors the whole Body when turning. Do not add a second horizontal flip.
param([string]$PreviewPath)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$palette = @{
    O = [Drawing.Color]::FromArgb(255, 18, 25, 33)
    D = [Drawing.Color]::FromArgb(255, 48, 62, 76)
    M = [Drawing.Color]::FromArgb(255, 88, 110, 125)
    L = [Drawing.Color]::FromArgb(255, 168, 193, 198)
    T = [Drawing.Color]::FromArgb(255, 70, 211, 202)
    Y = [Drawing.Color]::FromArgb(255, 231, 169, 74)
}
$bitmaps = [ordered]@{}
function Start-Sprite([string]$name, [int]$width, [int]$height) {
    $script:canvas = [Drawing.Bitmap]::new($width, $height, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $bitmaps[$name] = $script:canvas
}
function Box([int]$x, [int]$y, [int]$w, [int]$h, [string]$tone) {
    for ($iy = $y; $iy -lt ($y + $h); $iy++) {
        for ($ix = $x; $ix -lt ($x + $w); $ix++) { $script:canvas.SetPixel($ix, $iy, $palette[$tone]) }
    }
}
function Poly([string]$tone, [int[]]$xy) {
    $points = [Drawing.Point[]]::new($xy.Count / 2)
    for ($i = 0; $i -lt $points.Length; $i++) { $points[$i] = [Drawing.Point]::new($xy[2*$i], $xy[2*$i+1]) }
    $g = [Drawing.Graphics]::FromImage($script:canvas)
    $brush = [Drawing.SolidBrush]::new($palette[$tone])
    try { $g.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::None; $g.FillPolygon($brush, $points) }
    finally { $brush.Dispose(); $g.Dispose() }
}

# One side plate and one rear spine rail; never a front-view pair of shoulders.
Start-Sprite 'exo-torso' 16 14
Box 3 2 3 10 O; Box 4 3 1 8 M
Poly O @(6,2, 10,1, 13,4, 13,8, 11,12, 7,12, 5,9)
Poly D @(7,3, 10,2, 12,4, 12,8, 10,11, 7,10)
Poly M @(10,3, 12,5, 11,9, 9,11, 9,8)
Box 11 4 1 4 L; Box 7 4 2 3 T; Box 5 4 2 1 M; Box 5 9 2 1 M; Box 7 10 2 1 Y

Start-Sprite 'exo-hips' 14 16
Poly O @(3,2, 8,2, 11,5, 11,9, 8,14, 5,13, 3,9)
Poly D @(4,3, 8,3, 10,6, 10,9, 7,12, 5,11)
Poly M @(8,4, 10,6, 9,10, 7,12, 6,10)
Box 3 4 1 6 L; Box 5 3 3 1 M; Box 6 10 3 3 O; Box 7 11 1 1 Y

Start-Sprite 'exo-upperarm' 8 14
Poly O @(3,0, 6,1, 7,4, 5,7, 5,11, 3,13, 1,11, 2,5, 1,2)
Box 2 2 4 3 D; Box 3 2 2 1 T; Box 2 6 2 5 M; Box 2 7 1 3 L
Poly M @(5,4, 6,4, 5,8, 4,10, 4,7)
Box 2 11 3 2 O; Box 3 11 1 1 L

Start-Sprite 'exo-forearm' 8 16
Poly O @(3,0, 6,1, 6,4, 7,7, 5,13, 4,15, 1,14, 2,10, 1,3)
Box 2 2 3 2 M; Box 3 2 1 1 L
Poly D @(3,4, 5,4, 6,7, 4,13, 2,13)
Poly M @(4,5, 5,6, 4,11, 3,13, 3,7)
Box 2 5 1 6 L; Box 2 12 2 1 Y

Start-Sprite 'exo-thigh' 12 22
Poly O @(4,1, 8,2, 10,6, 9,11, 7,17, 8,20, 4,21, 2,18, 2,10, 1,5)
Poly D @(4,3, 7,3, 9,6, 8,11, 6,16, 3,16, 3,7)
Poly M @(7,4, 9,7, 7,12, 6,15, 5,13, 6,7)
Poly L @(3,4, 4,5, 3,11, 4,15, 3,16, 2,11)
Box 4 17 4 3 O; Box 5 17 2 2 M; Box 5 18 1 1 T

Start-Sprite 'exo-shin' 8 22
Poly O @(3,1, 6,2, 7,5, 5,11, 4,16, 5,19, 3,21, 1,19, 2,13, 1,8)
Box 3 2 3 3 D; Box 4 2 1 2 L
Poly M @(4,5, 6,5, 4,12, 3,17, 2,17, 3,10)
Poly L @(5,5, 6,5, 4,11, 3,14, 3,11)
Box 2 17 3 3 O; Box 3 18 1 1 Y

# Face-side guards leave the rear ears and Dune horn open.
Start-Sprite 'exo-helmet' 28 14
Poly O @(10,4, 14,2, 18,4, 21,6, 22,9, 20,12, 15,13, 11,10, 9,7)
Poly D @(12,4, 14,3, 17,5, 20,7, 21,9, 19,11, 15,12, 12,9)
Poly M @(17,5, 20,7, 21,9, 19,10, 18,8, 16,7)
Box 14 7 5 1 T; Box 10 6 3 3 O; Box 11 7 1 1 L
Poly L @(13,10, 15,11, 19,11, 18,12, 15,12)

Start-Sprite 'exo-helmet-milky' 14 14
Poly O @(7,3, 10,3, 13,6, 13,9, 10,12, 6,10, 5,7)
Poly D @(7,4, 10,4, 12,6, 12,9, 10,11, 7,9)
Box 8 7 4 1 T; Box 6 6 2 3 O; Box 7 7 1 1 L
Poly M @(8,9, 10,10, 12,8, 11,11, 9,12)

Start-Sprite 'exo-helmet-dune' 20 26
Poly O @(7,10, 10,9, 13,11, 15,13, 17,15, 17,18, 15,21, 11,20, 7,17, 6,13)
Poly D @(8,11, 10,10, 12,12, 14,14, 16,15, 16,18, 14,20, 11,19, 8,16)
Poly M @(12,12, 15,14, 16,16, 16,18, 14,18, 13,15, 11,14)
Box 11 13 4 1 T; Box 7 12 3 4 O; Box 8 13 1 2 L
Poly L @(10,17, 12,19, 15,19, 14,20, 11,19)

Start-Sprite 'exo-claw' 14 10
Poly O @(2,2, 6,1, 9,3, 12,3, 13,5, 12,8, 10,8, 10,6, 7,6, 6,9, 4,8, 4,5, 2,4)
Poly D @(3,3, 6,2, 8,4, 11,4, 11,5, 6,5, 5,7, 4,5)
Box 3 3 2 1 L; Box 7 3 2 1 T; Box 11 5 1 2 L; Box 5 6 1 2 M

# Digitigrade profile follows the native Foot limb's +30 degree rest rotation.
Start-Sprite 'exo-boot' 8 16
Poly O @(4,0, 7,1, 6,4, 4,7, 3,10, 5,12, 7,13, 7,16, 3,15, 1,12, 1,8, 3,3)
Box 4 1 2 2 M
Poly M @(4,3, 5,4, 3,8, 2,10, 2,7)
Poly L @(2,9, 3,10, 3,12, 5,14, 3,14, 1,11)
Box 4 12 2 1 Y; Box 5 14 2 1 L

# Right-facing inventory view, with overlapping and staggered limbs.
Start-Sprite 'exo-item' 32 64
$g = [Drawing.Graphics]::FromImage($script:canvas)
try {
    $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
    function Stamp([string]$part, [int]$x, [int]$y, [int]$w, [int]$h) {
        $g.DrawImage($bitmaps[$part], [Drawing.Rectangle]::new($x, $y, $w, $h))
    }
    Stamp 'exo-thigh' 8 35 7 14; Stamp 'exo-shin' 8 47 5 11; Stamp 'exo-boot' 8 55 5 9
    Stamp 'exo-upperarm' 9 20 5 12; Stamp 'exo-forearm' 9 30 5 13
    Stamp 'exo-helmet' 0 2 28 14
    Stamp 'exo-torso' 8 16 16 14; Stamp 'exo-hips' 8 28 14 16
    Stamp 'exo-thigh' 13 36 8 14; Stamp 'exo-shin' 15 48 5 11; Stamp 'exo-boot' 17 55 5 9
    Stamp 'exo-upperarm' 16 20 6 12; Stamp 'exo-forearm' 17 31 6 13
    Stamp 'exo-claw' 18 43 12 8
} finally { $g.Dispose() }
Box 17 14 2 4 M
try {
    foreach ($entry in $bitmaps.GetEnumerator()) {
        $entry.Value.Save((Join-Path $PSScriptRoot ($entry.Key + '.png')), [Drawing.Imaging.ImageFormat]::Png)
    }
    if ($PreviewPath) {
        $sheet = [Drawing.Bitmap]::new(820, 930)
        $graphics = [Drawing.Graphics]::FromImage($sheet)
        $font = [Drawing.Font]::new('Consolas', 10)
        try {
            $graphics.Clear([Drawing.Color]::FromArgb(29, 36, 46))
            $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
            $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
            $index = 0
            foreach ($entry in $bitmaps.GetEnumerator()) {
                $x = 16 + ($index % 4) * 200
                $y = 22 + [Math]::Floor($index / 4) * 310
                $graphics.DrawImage($entry.Value, [Drawing.Rectangle]::new($x, $y, $entry.Value.Width * 4, $entry.Value.Height * 4))
                $graphics.DrawString(($entry.Key -replace 'exo-', ''), $font, [Drawing.Brushes]::White, [single]$x, [single]($y + 266))
                $index++
            }
            $sheet.Save($PreviewPath, [Drawing.Imaging.ImageFormat]::Png)
        } finally { $font.Dispose(); $graphics.Dispose(); $sheet.Dispose() }
    }
} finally { foreach ($bitmap in $bitmaps.Values) { $bitmap.Dispose() } }
