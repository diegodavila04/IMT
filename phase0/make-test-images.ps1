param(
  [string]$Spec = (Join-Path $PSScriptRoot 'test-images\spec.json'),
  [string]$OutDir = (Join-Path $PSScriptRoot 'test-images')
)
# Renders synthetic "screenshots" whose text is known (spec.json = ground truth) for the OCR test.
# ASCII-only on purpose: Windows PowerShell 5.1 misreads non-ASCII in BOM-less scripts; texts live in spec.json.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$installed = (New-Object System.Drawing.Text.InstalledFontCollection).Families | ForEach-Object { $_.Name }
$items = Get-Content $Spec -Encoding UTF8 -Raw | ConvertFrom-Json
function C([string]$hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }
function RoundRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
  $p = New-Object System.Drawing.Drawing2D.GraphicsPath
  $p.AddArc($x, $y, 2 * $r, 2 * $r, 180, 90); $p.AddArc($x + $w - 2 * $r, $y, 2 * $r, 2 * $r, 270, 90)
  $p.AddArc($x + $w - 2 * $r, $y + $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $p.AddArc($x, $y + $h - 2 * $r, 2 * $r, 2 * $r, 90, 90)
  $p.CloseFigure(); $p
}
$probe = [System.Drawing.Graphics]::FromImage((New-Object System.Drawing.Bitmap 1, 1))
foreach ($it in $items) {
  if ($installed -notcontains $it.font) { "{0}: font '{1}' is not installed, skipped" -f $it.id, $it.font; continue }
  $fs = if ($it.bold) { [System.Drawing.FontStyle]::Bold } else { [System.Drawing.FontStyle]::Regular }
  $font = New-Object System.Drawing.Font($it.font, [single]$it.size, $fs, [System.Drawing.GraphicsUnit]::Pixel)
  $lines = @($it.lines)
  $sizes = @($lines | ForEach-Object { $probe.MeasureString($_, $font) })
  $pad = 24; $maxW = ($sizes | Measure-Object Width -Maximum).Maximum; $lh = $sizes[0].Height
  switch -Wildcard ($it.style) {
    'chat*' { $W = [int]($maxW + 20 + 2 * $pad + 80); $H = [int]($lines.Count * ($lh + 22) + 2 * $pad) }
    'manga_vertical' {
      $colW = $it.size * 1.6; $maxLen = ($lines | ForEach-Object { $_.Length } | Measure-Object -Maximum).Maximum
      $W = [int]($lines.Count * $colW + 2 * $pad + 80); $H = [int]($maxLen * $it.size * 1.12 + 2 * $pad + 80) }
    default { $W = [int]($maxW + 2 * $pad); $H = [int]($lines.Count * $lh * 1.5 + 2 * $pad) }
  }
  $bmp = New-Object System.Drawing.Bitmap $W, $H
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'ClearTypeGridFit'
  switch -Wildcard ($it.style) {
    'light' {
      $g.Clear((C '#FFFFFF')); $br = New-Object System.Drawing.SolidBrush (C '#202124')
      for ($i = 0; $i -lt $lines.Count; $i++) { $g.DrawString($lines[$i], $font, $br, $pad, $pad + $i * $lh * 1.5) } }
    'dark' {
      $g.Clear((C '#1E1E1E')); $br = New-Object System.Drawing.SolidBrush (C '#E8E8E8')
      for ($i = 0; $i -lt $lines.Count; $i++) { $g.DrawString($lines[$i], $font, $br, $pad, $pad + $i * $lh * 1.5) } }
    'chat*' {
      $dark = $it.style -eq 'chat_dark'
      $g.Clear((C $(if ($dark) { '#0B141A' } else { '#EFE7DE' })))
      $txt = New-Object System.Drawing.SolidBrush (C $(if ($dark) { '#E9EDEF' } else { '#111B21' }))
      for ($i = 0; $i -lt $lines.Count; $i++) {
        $mine = $i % 2 -eq 1
        $bw = $sizes[$i].Width + 20; $bh = $lh + 12; $y = $pad + $i * ($lh + 22)
        $x = if ($mine) { $W - $pad - $bw } else { $pad }
        $fill = if ($dark) { if ($mine) { '#005C4B' } else { '#202C33' } } else { if ($mine) { '#D9FDD3' } else { '#FFFFFF' } }
        $g.FillPath((New-Object System.Drawing.SolidBrush (C $fill)), (RoundRect $x $y $bw $bh 8))
        $g.DrawString($lines[$i], $font, $txt, $x + 10, $y + 6)
      } }
    'game' {
      $rect = New-Object System.Drawing.Rectangle 0, 0, $W, $H
      $g.FillRectangle((New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, (C '#1B2A4A'), (C '#5A1F5A'), 30.0), $rect)
      $rnd = New-Object System.Random 7
      for ($k = 0; $k -lt 12; $k++) {
        $d = $rnd.Next(20, 90)
        $g.FillEllipse((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(40, 255, 220, 120))), $rnd.Next(0, $W), $rnd.Next(0, $H), $d, $d)
      }
      $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::Black), 4; $pen.LineJoin = 'Round'
      for ($i = 0; $i -lt $lines.Count; $i++) {
        $path = New-Object System.Drawing.Drawing2D.GraphicsPath
        $origin = New-Object System.Drawing.PointF $pad, ($pad + $i * $lh * 1.5)
        $path.AddString($lines[$i], $font.FontFamily, [int]$fs, [single]$it.size, $origin, [System.Drawing.StringFormat]::GenericDefault)
        $g.DrawPath($pen, $path); $g.FillPath([System.Drawing.Brushes]::White, $path)
      } }
    'manga_vertical' {
      $g.Clear((C '#F2F2F2'))
      for ($yy = 0; $yy -lt $H; $yy += 6) { for ($xx = ($yy / 6) % 2 * 3; $xx -lt $W; $xx += 6) { $g.FillEllipse([System.Drawing.Brushes]::Silver, $xx, $yy, 2, 2) } }
      $g.FillEllipse([System.Drawing.Brushes]::White, 10, 10, $W - 20, $H - 20)
      $g.DrawEllipse((New-Object System.Drawing.Pen ([System.Drawing.Color]::Black), 3), 10, 10, $W - 20, $H - 20)
      $vf = New-Object System.Drawing.StringFormat ([System.Drawing.StringFormatFlags]::DirectionVertical)
      for ($i = 0; $i -lt $lines.Count; $i++) {
        $x = $W - $pad - 40 - ($i + 1) * $colW  # first line = rightmost column (Japanese reading order)
        $g.DrawString($lines[$i], $font, [System.Drawing.Brushes]::Black, $x, $pad + 40, $vf)
      } }
  }
  $out = Join-Path $OutDir ($it.id + '.png')
  $bmp.Save($out, [System.Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
  '{0,-24} {1}x{2}' -f $it.id, $W, $H
}
