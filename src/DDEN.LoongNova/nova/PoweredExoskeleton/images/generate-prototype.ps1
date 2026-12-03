# Original LoongNova prototype pixel art. No game or third-party artwork is read.
# Run this file to reproduce the PNGs; optional PreviewPath makes a contact sheet.
param([string]$PreviewPath)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$palette = @{
    '.' = [Drawing.Color]::Transparent
    'O' = [Drawing.Color]::FromArgb(255, 18, 25, 33)
    'D' = [Drawing.Color]::FromArgb(255, 48, 62, 76)
    'M' = [Drawing.Color]::FromArgb(255, 88, 110, 125)
    'L' = [Drawing.Color]::FromArgb(255, 168, 193, 198)
    'T' = [Drawing.Color]::FromArgb(255, 70, 211, 202)
    'Y' = [Drawing.Color]::FromArgb(255, 231, 169, 74)
}
$art = [ordered]@{
    'exo-torso' = @(
        '................',
        '..OOOO....OOOO..',
        '.OMLMDOOOODMLMO.',
        '.OLMMDDDDDDMMLO.',
        '..ODDOTTOTODDO..',
        '..OLDOTTTTODLO..',
        '..OLDODDDTODLO..',
        '..OLD.OOOO.DLO..',
        '..OMD......DMO..',
        '..OMDO....ODMO..',
        '..ODLDO..ODLDO..',
        '...ODMLYYLMDO...',
        '....OOOOOOOO....',
        '................'
    )
    'exo-hips' = @(
        '..............',
        '..OOOOOOOOOO..',
        '.OMLLLLLLLLMO.',
        '.OMDDOYYODDMO.',
        '.ODDOOOOOODDO.',
        '.OLD......DLO.',
        '.OLD......DLO.',
        '.OMD......DMO.',
        '.OMD......DMO.',
        '.ODD......DDO.',
        '.ODO......ODO.',
        '..OO......OO..',
        '..............',
        '..............',
        '..............',
        '..............'
    )
    'exo-upperarm' = @(
        '..OOOO..',
        '.OLMMDO.',
        '.OMTTDO.',
        '.OMDDDO.',
        '..OLDO..',
        '..OLDO..',
        '..OMDO..',
        '..OMDO..',
        '..OMDO..',
        '..OMDO..',
        '.ODMLDO.',
        '.OMLMMO.',
        '..OOOO..',
        '........'
    )
    'exo-forearm' = @(
        '..OOOO..',
        '.OMLMMO.',
        '.ODDDDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OLDDDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OMDDDO.',
        '.OMYYDO.',
        '.ODDDDO.',
        '..OOOO..',
        '........',
        '........'
    )
    'exo-thigh' = @(
        '............',
        '...OOOOOO...',
        '..OMLLLLMO..',
        '..ODDDDDDO..',
        '..OLD..MDO..',
        '..OLD..MDO..',
        '..OLD..MDO..',
        '..OMD..MDO..',
        '..OMD..MDO..',
        '..OMD..MDO..',
        '..OMD..MDO..',
        '..OMD..MDO..',
        '..OMD..MDO..',
        '..OLD..MDO..',
        '..OLD..MDO..',
        '..ODDOODDO..',
        '..OMLTTLMO..',
        '..OLMMMMLO..',
        '...OMDDMO...',
        '....OOOO....',
        '............',
        '............'
    )
    'exo-shin' = @(
        '..OOOO..',
        '.OMLMMO.',
        '.OLMMLO.',
        '.ODDDDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OLDMDO.',
        '.OMDMDO.',
        '.OMDMDO.',
        '.OMDMDO.',
        '.OMDMDO.',
        '.ODDDDO.',
        '.OMYYMO.',
        '.ODDDDO.',
        '..OOOO..',
        '........',
        '........',
        '........'
    )
}
$bitmaps = [ordered]@{}
foreach ($entry in $art.GetEnumerator()) {
    $rows = $entry.Value
    $width = ($rows | ForEach-Object { $_.Length } | Measure-Object -Maximum).Maximum
    if (($rows | Where-Object { $_.Length -ne $width }).Count -gt 0) { throw "Uneven rows: $($entry.Key)" }
    $bitmap = [Drawing.Bitmap]::new([int]$width, $rows.Count, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    for ($y = 0; $y -lt $rows.Count; $y++) {
        for ($x = 0; $x -lt $width; $x++) { $bitmap.SetPixel($x, $y, $palette[[string]$rows[$y][$x]]) }
    }
    $bitmaps[$entry.Key] = $bitmap
}
# Inventory silhouette: a folded, headless frame with visible chest cell and knee actuators.
$icon = [Drawing.Bitmap]::new(32, 48, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
function Fill-Icon([int]$x, [int]$y, [int]$w, [int]$h, [string]$tone) {
    for ($iy = $y; $iy -lt ($y + $h); $iy++) {
        for ($ix = $x; $ix -lt ($x + $w); $ix++) { $icon.SetPixel($ix, $iy, $palette[$tone]) }
    }
}
Fill-Icon 8 2 16 5 'O'; Fill-Icon 9 3 14 3 'M'; Fill-Icon 10 3 12 1 'L'
Fill-Icon 11 6 10 12 'O'; Fill-Icon 12 6 8 5 'D'; Fill-Icon 13 6 6 4 'T'
Fill-Icon 12 12 2 5 'M'; Fill-Icon 18 12 2 5 'M'
Fill-Icon 6 6 5 11 'O'; Fill-Icon 7 7 3 9 'M'; Fill-Icon 7 7 1 7 'L'
Fill-Icon 21 6 5 11 'O'; Fill-Icon 22 7 3 9 'M'; Fill-Icon 24 7 1 7 'L'
Fill-Icon 5 16 6 4 'O'; Fill-Icon 6 17 4 2 'L'
Fill-Icon 21 16 6 4 'O'; Fill-Icon 22 17 4 2 'L'
Fill-Icon 5 20 5 10 'O'; Fill-Icon 6 21 3 7 'D'; Fill-Icon 6 21 1 7 'M'; Fill-Icon 6 27 3 1 'Y'
Fill-Icon 22 20 5 10 'O'; Fill-Icon 23 21 3 7 'D'; Fill-Icon 25 21 1 7 'M'; Fill-Icon 23 27 3 1 'Y'
Fill-Icon 10 17 12 5 'O'; Fill-Icon 11 18 10 3 'M'; Fill-Icon 14 19 4 1 'Y'
Fill-Icon 10 22 5 11 'O'; Fill-Icon 11 22 3 10 'M'; Fill-Icon 11 22 1 10 'L'
Fill-Icon 17 22 5 11 'O'; Fill-Icon 18 22 3 10 'M'; Fill-Icon 20 22 1 10 'L'
Fill-Icon 9 32 7 5 'O'; Fill-Icon 10 33 5 3 'M'; Fill-Icon 11 33 3 1 'T'
Fill-Icon 16 32 7 5 'O'; Fill-Icon 17 33 5 3 'M'; Fill-Icon 18 33 3 1 'T'
Fill-Icon 10 37 5 9 'O'; Fill-Icon 11 37 3 8 'M'; Fill-Icon 11 37 1 8 'L'
Fill-Icon 17 37 5 9 'O'; Fill-Icon 18 37 3 8 'M'; Fill-Icon 20 37 1 8 'L'
$bitmaps['exo-item'] = $icon
try {
    foreach ($entry in $bitmaps.GetEnumerator()) {
        $entry.Value.Save((Join-Path $PSScriptRoot ($entry.Key + '.png')), [Drawing.Imaging.ImageFormat]::Png)
    }
    if ($PreviewPath) {
        $sheet = [Drawing.Bitmap]::new(820, 270)
        $graphics = [Drawing.Graphics]::FromImage($sheet)
        $font = [Drawing.Font]::new('Consolas', 10)
        try {
            $graphics.Clear([Drawing.Color]::FromArgb(29, 36, 46))
            $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
            $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
            $offset = 16
            foreach ($entry in $bitmaps.GetEnumerator()) {
                $scale = 4
                $graphics.DrawImage($entry.Value, [Drawing.Rectangle]::new($offset, 22, $entry.Value.Width * $scale, $entry.Value.Height * $scale))
                $graphics.DrawString(($entry.Key -replace 'exo-', ''), $font, [Drawing.Brushes]::White, [single]$offset, [single]230)
                $offset += 108
            }
            $sheet.Save($PreviewPath, [Drawing.Imaging.ImageFormat]::Png)
        } finally { $font.Dispose(); $graphics.Dispose(); $sheet.Dispose() }
    }
} finally { foreach ($bitmap in $bitmaps.Values) { $bitmap.Dispose() } }
