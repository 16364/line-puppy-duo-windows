param(
  [Parameter(Mandatory=$true)][string]$Sheet,
  [Parameter(Mandatory=$true)][string]$Out,
  [int]$Cols = 4,
  [int]$Count = 12,
  [int]$Frame = 192
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$bitmap = [System.Drawing.Bitmap]::FromFile($Sheet)
$frames = [int]($bitmap.Width / $Frame)
Write-Output ("sheet " + $bitmap.Width + "x" + $bitmap.Height + " frames=" + $frames + " bytes=" + (Get-Item $Sheet).Length)
$rows = [int][Math]::Ceiling($Count / $Cols)
$grid = New-Object System.Drawing.Bitmap ($Cols * $Frame), ($rows * $Frame)
$g = [System.Drawing.Graphics]::FromImage($grid)
$g.Clear([System.Drawing.Color]::FromArgb(26, 26, 32))
$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
for ($i = 0; $i -lt $Count; $i++) {
  if ($i -ge $frames) { break }
  $x = ($i % $Cols) * $Frame
  $y = [int][Math]::Floor($i / $Cols) * $Frame
  $g.DrawImage($bitmap, (New-Object System.Drawing.Rectangle $x, $y, $Frame, $Frame), ($i * $Frame), 0, $Frame, $Frame, [System.Drawing.GraphicsUnit]::Pixel)
}
$g.Dispose()
$grid.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose(); $grid.Dispose()
Write-Output ("grid -> " + $Out)
