<#
    Generates src/MarkdownViewer/app.ico.

    The icon is a rounded tile split down the middle — light on the left, dark on the
    right — with a markdown M-arrow glyph spanning the seam and inverting where it
    crosses. The split is the point: this application follows the OS light/dark setting,
    and the icon says so.

    Everything is drawn as vector geometry on a 128-unit design grid and rasterised per
    size, so small sizes get their own clean render rather than a downscale of a large
    one. Colours are the application's own palette (see UI/ThemePalette.cs and
    Rendering/Assets/viewer.css).

    Run:  powershell -ExecutionPolicy Bypass -File tools\generate-icon.ps1
#>

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $PSScriptRoot
$target = Join-Path $root 'src\MarkdownViewer\app.ico'
$previewDir = Join-Path $PSScriptRoot 'preview'

# Sizes Windows actually asks for: title bar and tray (16-24), Alt+Tab and Explorer
# (32-48), taskbar at high DPI (64), tiles and the Store-style large view (128-256).
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)

$Light  = [System.Drawing.Color]::FromArgb(255, 255, 255, 255)  # light-theme surface
$Dark   = [System.Drawing.Color]::FromArgb(255, 0x0D, 0x11, 0x17)  # dark-theme surface
$Accent = [System.Drawing.Color]::FromArgb(255, 0x58, 0xA6, 0xFF)  # dark-theme accent
$Border = [System.Drawing.Color]::FromArgb(255, 0x8B, 0x94, 0x9E)  # muted, legible on both halves

function Get-RoundedPath([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

<#
    The glyph, on the 128 grid: an M on the light half, a down arrow on the dark half,
    with the x=64 seam falling in the gap between them.

         M                 arrow
      19,30   48,30        96,30
        |   \  /  |           |
        |  33.5   |          _|_
        |    ,64  |          \ /
      19,98   48,98        96,106

    The seam sits in the gap rather than cutting through a stroke. A centred lockup and
    a centred seam put the gap at the middle by construction; forcing a stroke to
    straddle means pushing the glyph off-centre, which reads as a mistake and merges the
    M's right stem into the arrow's stem as two parallel bars.
#>
function Add-Glyph([System.Drawing.Graphics]$g, [single]$s, [single]$stroke, [System.Drawing.Color]$colour) {
    $pen = New-Object System.Drawing.Pen $colour, ($stroke * $s)
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Flat
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Flat
    $brush = New-Object System.Drawing.SolidBrush $colour

    try {
        $m = @(
            (New-Object System.Drawing.PointF (19 * $s), (98 * $s)),
            (New-Object System.Drawing.PointF (19 * $s), (30 * $s)),
            (New-Object System.Drawing.PointF (33.5 * $s), (64 * $s)),
            (New-Object System.Drawing.PointF (48 * $s), (30 * $s)),
            (New-Object System.Drawing.PointF (48 * $s), (98 * $s))
        )
        $g.DrawLines($pen, [System.Drawing.PointF[]]$m)

        # Arrow: stem overlaps the head by a few units so no seam shows between them.
        $g.DrawLine($pen, (96 * $s), (30 * $s), (96 * $s), (78 * $s))
        $head = @(
            (New-Object System.Drawing.PointF (74 * $s), (74 * $s)),
            (New-Object System.Drawing.PointF (118 * $s), (74 * $s)),
            (New-Object System.Drawing.PointF (96 * $s), (106 * $s))
        )
        $g.FillPolygon($brush, [System.Drawing.PointF[]]$head)
    }
    finally {
        $pen.Dispose()
        $brush.Dispose()
    }
}

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        $s = $size / 128.0
        $mid = $size / 2.0

        # Thicker strokes and no border at small sizes: at 16px a 15-unit stroke lands
        # under 2px and the glyph turns to mush, and a 1px border eats the whole edge.
        if ($size -le 24) { $stroke = 19 } elseif ($size -le 40) { $stroke = 17 } else { $stroke = 15 }
        $drawBorder = $size -ge 32

        $inset = 2 * $s
        $tile = Get-RoundedPath $inset $inset ($size - (2 * $inset)) ($size - (2 * $inset)) (26 * $s)

        try {
            $g.SetClip($tile)

            $lightBrush = New-Object System.Drawing.SolidBrush $Light
            $darkBrush = New-Object System.Drawing.SolidBrush $Dark
            $accentBrush = New-Object System.Drawing.SolidBrush $Accent
            try {
                $g.FillRectangle($lightBrush, 0.0, 0.0, [single]$mid, [single]$size)
                $g.FillRectangle($darkBrush, [single]$mid, 0.0, [single]($size - $mid), [single]$size)

                $seam = [Math]::Max(1.0, 3 * $s)
                $g.FillRectangle($accentBrush, [single]($mid - ($seam / 2)), 0.0, [single]$seam, [single]$size)
            }
            finally {
                $lightBrush.Dispose(); $darkBrush.Dispose(); $accentBrush.Dispose()
            }

            # Same glyph drawn twice, clipped to each half, in the opposite half's colour.
            $g.SetClip($tile)
            $g.IntersectClip([System.Drawing.RectangleF]::new(0, 0, $mid, $size))
            Add-Glyph $g $s $stroke $Dark

            $g.SetClip($tile)
            $g.IntersectClip([System.Drawing.RectangleF]::new($mid, 0, $size - $mid, $size))
            Add-Glyph $g $s $stroke $Light

            $g.ResetClip()

            if ($drawBorder) {
                $pen = New-Object System.Drawing.Pen $Border, ([single](1.5 * $s))
                try { $g.DrawPath($pen, $tile) } finally { $pen.Dispose() }
            }
        }
        finally {
            $tile.Dispose()
        }
    }
    finally {
        $g.Dispose()
    }

    return $bmp
}

# ---- write the .ico container ------------------------------------------------

<#
    Encodes a frame as an uncompressed 32-bit DIB, the classic icon format.

    Windows has accepted PNG-compressed frames since Vista, but GDI+ cannot decode them
    — System.Drawing's Icon.ToBitmap() returns noise — and other tooling is similarly
    uneven. PNG only earns its keep at 128px and above, where the size saving is real, so
    everything smaller is written as a DIB and stays readable everywhere.

    The header's height is doubled because a DIB icon frame stores an XOR colour image
    followed by an AND mask. With a 32-bit alpha channel the mask is redundant, so it is
    written as zeroes.
#>
function Get-DibBytes([System.Drawing.Bitmap]$bmp) {
    $w = $bmp.Width
    $h = $bmp.Height
    $stream = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter $stream
    try {
        $bw.Write([UInt32]40)            # BITMAPINFOHEADER size
        $bw.Write([Int32]$w)
        $bw.Write([Int32]($h * 2))       # colour image + mask
        $bw.Write([UInt16]1)             # planes
        $bw.Write([UInt16]32)            # bits per pixel
        $bw.Write([UInt32]0)             # BI_RGB
        $bw.Write([UInt32]($w * $h * 4))
        $bw.Write([Int32]0); $bw.Write([Int32]0)
        $bw.Write([UInt32]0); $bw.Write([UInt32]0)

        # DIB rows run bottom-up, pixels are BGRA.
        for ($y = $h - 1; $y -ge 0; $y--) {
            for ($x = 0; $x -lt $w; $x++) {
                $c = $bmp.GetPixel($x, $y)
                $bw.Write([byte]$c.B)
                $bw.Write([byte]$c.G)
                $bw.Write([byte]$c.R)
                $bw.Write([byte]$c.A)
            }
        }

        $maskStride = [int]([Math]::Floor(($w + 31) / 32) * 4)
        $bw.Write([byte[]]::new($maskStride * $h))
        $bw.Flush()
        # -NoEnumerate, or PowerShell unrolls the array into individual bytes on the way
        # out and the caller receives loose objects instead of a byte[].
        Write-Output $stream.ToArray() -NoEnumerate
    }
    finally {
        $bw.Dispose()
        $stream.Dispose()
    }
}

# Typed, so an element can only ever be a byte[].
$payloads = New-Object 'System.Collections.Generic.List[byte[]]'
$bitmaps = New-Object 'System.Collections.Generic.List[System.Drawing.Bitmap]'
foreach ($size in $sizes) {
    $bmp = New-IconBitmap $size
    $bitmaps.Add($bmp)
    if ($size -ge 128) {
        $stream = New-Object System.IO.MemoryStream
        $bmp.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
        $payloads.Add($stream.ToArray())
        $stream.Dispose()
    }
    else {
        $payloads.Add([byte[]](Get-DibBytes $bmp))
    }
}

$file = [System.IO.File]::Create($target)
$writer = New-Object System.IO.BinaryWriter $file
try {
    $writer.Write([UInt16]0)              # reserved
    $writer.Write([UInt16]1)              # type: icon
    $writer.Write([UInt16]$sizes.Count)
    $expected = 6 + (16 * $sizes.Count)
    foreach ($payload in $payloads) { $expected += $payload.Length }

    # Directory entries come first, so the first payload starts after all of them.
    $offset = 6 + (16 * $sizes.Count)
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $size = $sizes[$i]
        # 256 is stored as 0 — the field is a single byte.
        if ($size -ge 256) { $dim = [byte]0 } else { $dim = [byte]$size }
        $writer.Write($dim)               # width
        $writer.Write($dim)               # height
        $writer.Write([byte]0)            # palette entries (0 = truecolour)
        $writer.Write([byte]0)            # reserved
        $writer.Write([UInt16]1)          # colour planes
        $writer.Write([UInt16]32)         # bits per pixel
        $writer.Write([UInt32]$payloads[$i].Length)
        $writer.Write([UInt32]$offset)
        $offset += $payloads[$i].Length
    }

    foreach ($payload in $payloads) { $writer.Write($payload) }
}
finally {
    $writer.Dispose()
    $file.Dispose()
}

$actual = (Get-Item $target).Length
if ($actual -ne $expected) {
    throw "icon is $actual bytes but the directory describes $expected - payloads were not written verbatim"
}

Write-Output ("wrote {0} ({1:N0} bytes, {2} sizes)" -f $target, $actual, $sizes.Count)

# ---- contact sheet, so the result can be judged at real sizes ----------------

if (-not (Test-Path $previewDir)) { New-Item -ItemType Directory -Path $previewDir | Out-Null }

foreach ($background in @('light', 'dark')) {
    $pad = 16
    $sheetWidth = $pad
    foreach ($size in $sizes) { $sheetWidth += [Math]::Max($size, 48) + $pad }
    $sheet = New-Object System.Drawing.Bitmap $sheetWidth, 300
    $sg = [System.Drawing.Graphics]::FromImage($sheet)
    try {
        if ($background -eq 'light') { $fill = [System.Drawing.Color]::FromArgb(255, 243, 243, 243) }
        else { $fill = [System.Drawing.Color]::FromArgb(255, 32, 32, 32) }
        $sg.Clear($fill)

        $x = $pad
        for ($i = 0; $i -lt $sizes.Count; $i++) {
            $bmp = $bitmaps[$i]
            $slot = [Math]::Max($sizes[$i], 48)
            $sg.DrawImage($bmp, ($x + (($slot - $sizes[$i]) / 2)), 40, $sizes[$i], $sizes[$i])
            $x += $slot + $pad
        }
        $sheet.Save((Join-Path $previewDir "contact-$background.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $sg.Dispose(); $sheet.Dispose()
    }
}

foreach ($bmp in $bitmaps) { $bmp.Dispose() }
Write-Output ("preview sheets in {0}" -f $previewDir)
