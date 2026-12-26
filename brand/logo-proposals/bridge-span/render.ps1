Add-Type -AssemblyName System.Drawing

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$pngDir = Join-Path $root "png"
$previewDir = Join-Path $root "preview"
New-Item -ItemType Directory -Force -Path $pngDir, $previewDir | Out-Null

function New-LogoBitmap([int]$size, [string]$variant) {
  $fmt = [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
  $bmp = New-Object System.Drawing.Bitmap $size, $size, $fmt
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
  $g.Clear([System.Drawing.Color]::Transparent)
  $s = $size / 256.0
  if ($variant -eq "span-deep") {
    $blue = [System.Drawing.Color]::FromArgb(255, 0, 103, 178)
  } else {
    $blue = [System.Drawing.Color]::FromArgb(255, 30, 144, 255)
  }
  $brushB = New-Object System.Drawing.SolidBrush $blue
  $brushW = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
  $bounds = New-Object System.Drawing.RectangleF (8 * $s), (8 * $s), (240 * $s), (240 * $s)
  $g.FillEllipse($brushB, $bounds)
  $clip = New-Object System.Drawing.Drawing2D.GraphicsPath
  $clip.AddEllipse($bounds)
  $g.SetClip($clip)

  $arch = New-Object System.Drawing.Drawing2D.GraphicsPath
  $arch.AddBezier((52 * $s), (186 * $s), (102.6667 * $s), (27.3333 * $s), (153.3333 * $s), (27.3333 * $s), (204 * $s), (186 * $s))
  $arch.AddLine((204 * $s), (186 * $s), (168 * $s), (186 * $s))
  $arch.AddBezier((168 * $s), (186 * $s), (141.3333 * $s), (94 * $s), (114.6667 * $s), (94 * $s), (88 * $s), (186 * $s))
  $arch.CloseFigure()
  $g.FillPath($brushW, $arch)

  if ($variant -eq "span-audio") {
    $g.FillRectangle($brushW, (104 * $s), (150 * $s), (14 * $s), (20 * $s))
    $g.FillRectangle($brushW, (121 * $s), (128 * $s), (14 * $s), (42 * $s))
    $g.FillRectangle($brushW, (138 * $s), (150 * $s), (14 * $s), (20 * $s))
  }

  $deck = New-Object System.Drawing.Drawing2D.GraphicsPath
  $x = 16 * $s
  $y = 168 * $s
  $w = 224 * $s
  $h = 38 * $s
  $r = [Math]::Min(8 * $s, $h / 2)
  $d = 2 * $r
  if ($d -ge 1.5) {
    $deck.AddArc($x, $y, $d, $d, 180, 90)
    $deck.AddArc(($x + $w - $d), $y, $d, $d, 270, 90)
    $deck.AddArc(($x + $w - $d), ($y + $h - $d), $d, $d, 0, 90)
    $deck.AddArc($x, ($y + $h - $d), $d, $d, 90, 90)
    $deck.CloseFigure()
    $g.FillPath($brushW, $deck)
  } else {
    $g.FillRectangle($brushW, $x, $y, $w, $h)
  }

  $g.Dispose()
  $brushB.Dispose()
  $brushW.Dispose()
  $arch.Dispose()
  $deck.Dispose()
  $clip.Dispose()
  return $bmp
}

function New-CurrentBitmap([int]$size) {
  $fmt = [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
  $bmp = New-Object System.Drawing.Bitmap $size, $size, $fmt
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $g.Clear([System.Drawing.Color]::Transparent)
  $s = $size / 64.0
  $g.FillEllipse([System.Drawing.Brushes]::DodgerBlue, (1 * $s), (1 * $s), (62 * $s), (62 * $s))
  foreach ($x in @(19, 39)) {
    $g.FillEllipse([System.Drawing.Brushes]::White, (($x - 4) * $s), (15 * $s), (18 * $s), (17 * $s))
    $g.FillRectangle([System.Drawing.Brushes]::White, ($x * $s), (25 * $s), (8 * $s), (23 * $s))
  }
  $g.Dispose()
  return $bmp
}

$sizes = @(16, 20, 24, 32, 48, 64, 256)
$variants = @("span", "span-audio", "span-deep")
foreach ($variant in $variants) {
  foreach ($size in $sizes) {
    $bmp = New-LogoBitmap $size $variant
    $path = Join-Path $pngDir ($variant + "-" + $size + ".png")
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
  }
}

$report = New-Object System.Collections.Generic.List[string]
$report.Add("file`twidth`theight`tformat`tcornerA`tcenterA`tcenterRGB`twhiteA`topaque`tclear")
foreach ($variant in $variants) {
  foreach ($size in @(16, 32, 64, 256)) {
    $path = Join-Path $pngDir ($variant + "-" + $size + ".png")
    $bmp = New-Object System.Drawing.Bitmap $path
    $corner = $bmp.GetPixel(0, 0)
    $center = $bmp.GetPixel([int]($size / 2), [int]($size / 2))
    $opaque = 0
    $clear = 0
    $whiteA = -1
    for ($yy = 0; $yy -lt $size; $yy++) {
      for ($xx = 0; $xx -lt $size; $xx++) {
        $p = $bmp.GetPixel($xx, $yy)
        if ($p.A -eq 0) { $clear++ } elseif ($p.A -eq 255) { $opaque++ }
        if ($whiteA -lt 0 -and $p.R -gt 240 -and $p.G -gt 240 -and $p.B -gt 240 -and $p.A -eq 255) { $whiteA = 255 }
      }
    }
    $fmtName = $bmp.PixelFormat.ToString()
    $report.Add("$($variant)-$size.png`t$($bmp.Width)`t$($bmp.Height)`t$fmtName`t$($corner.A)`t$($center.A)`t$($center.R),$($center.G),$($center.B)`t$whiteA`t$opaque`t$clear")
    $bmp.Dispose()
  }
}
$reportPath = Join-Path $root "MEASUREMENTS.txt"
[System.IO.File]::WriteAllLines($reportPath, $report)

# Comparison sheet: current code icon vs proposals, light and dark, true pixels plus a 4x tray zoom.
$labelW = 132
$cols = @(
  @{ Name = "16"; Kind = "native"; Size = 16; Box = 36 },
  @{ Name = "16 x4"; Kind = "zoom"; Size = 16; Box = 68 },
  @{ Name = "24"; Kind = "native"; Size = 24; Box = 40 },
  @{ Name = "32"; Kind = "native"; Size = 32; Box = 48 },
  @{ Name = "48"; Kind = "native"; Size = 48; Box = 60 },
  @{ Name = "128"; Kind = "native"; Size = 128; Box = 136 }
)
$rowH = 144
$margin = 18
$gap = 8
$sheetW = $margin + $labelW
foreach ($c in $cols) { $sheetW += $c.Box + $gap }
$sheetW += $margin
$rows = @("current", "span", "span-audio", "span-deep")
$labels = @{
  current = "Current code"
  span = "Span (tray)"
  "span-audio" = "Span + audio"
  "span-deep" = "Span deep"
}
$header = 46
$bandLabel = 26
$sheetH = $header + (2 * ($bandLabel + ($rows.Count * $rowH))) + 16
$sheet = New-Object System.Drawing.Bitmap $sheetW, $sheetH, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$sg = [System.Drawing.Graphics]::FromImage($sheet)
$sg.Clear([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
$sg.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit
$font = New-Object System.Drawing.Font "Segoe UI", 11
$fontS = New-Object System.Drawing.Font "Segoe UI", 9
$ink = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 26, 37, 48))
$sg.DrawString("AirBridge logo proposals. Current icon is a redraw of MakeIcon, not a file in the app.", $font, $ink, 16, 14)

function Draw-Band($top, $back, $caption, $captionColor) {
  $bandH = $bandLabel + ($rows.Count * $rowH)
  $bg = New-Object System.Drawing.SolidBrush $back
  $sg.FillRectangle($bg, 0, $top, $sheetW, $bandH)
  $bg.Dispose()
  $cb = New-Object System.Drawing.SolidBrush $captionColor
  $sg.DrawString($caption, $fontS, $cb, 16, ($top + 4))
  $cb.Dispose()
  $y = $top + $bandLabel
  foreach ($row in $rows) {
    $lb = New-Object System.Drawing.SolidBrush $captionColor
    $sg.DrawString($labels[$row], $fontS, $lb, 16, ($y + 8))
    $lb.Dispose()
    $x = $margin + $labelW
    foreach ($c in $cols) {
      if ($row -eq "current") { $icon = New-CurrentBitmap $c.Size } else { $icon = New-LogoBitmap $c.Size $row }
      $dx = $x + [int](($c.Box - $(if ($c.Kind -eq "zoom") { 64 } else { $c.Size })) / 2)
      $dy = $y + [int](($rowH - $(if ($c.Kind -eq "zoom") { 64 } else { $c.Size })) / 2)
      if ($c.Kind -eq "zoom") {
        $sg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
        $sg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::Half
        $sg.DrawImage($icon, (New-Object System.Drawing.Rectangle $dx, $dy, 64, 64))
        $sg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $sg.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
      } else {
        $sg.DrawImage($icon, $dx, $dy, $c.Size, $c.Size)
      }
      $icon.Dispose()
      $x += $c.Box + $gap
    }
    $y += $rowH
  }
}

Draw-Band $header ([System.Drawing.Color]::FromArgb(255, 243, 247, 251)) "On the app background (#F3F7FB)" ([System.Drawing.Color]::FromArgb(255, 26, 37, 48))
Draw-Band ($header + $bandLabel + ($rows.Count * $rowH)) ([System.Drawing.Color]::FromArgb(255, 26, 37, 48)) "On a dark tray (#1A252E)" ([System.Drawing.Color]::White)

# Column captions on the light band, just under the band label.
$x = $margin + $labelW
$capY = $header + $bandLabel - 2
foreach ($c in $cols) {
  $sg.DrawString($c.Name, $fontS, $ink, ($x + 2), $capY)
  $x += $c.Box + $gap
}

$sheetPath = Join-Path $previewDir "compare-sheet.png"
$sheet.Save($sheetPath, [System.Drawing.Imaging.ImageFormat]::Png)
$sg.Dispose()
$font.Dispose()
$fontS.Dispose()
$ink.Dispose()
$sheet.Dispose()

Write-Output "SHEET $sheetW x $sheetH $sheetPath"
Write-Output ($report -join "`n")
