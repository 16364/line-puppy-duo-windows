param(
  [Parameter(Mandatory=$true)][string]$Out,
  [int]$X = 0,
  [int]$Y = 0,
  [int]$W = 0,
  [int]$H = 0
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$screen = [System.Windows.Forms.SystemInformation]::VirtualScreen
if ($W -le 0) { $W = $screen.Width }
if ($H -le 0) { $H = $screen.Height }
if ($X -eq 0) { $X = $screen.X }
if ($Y -eq 0) { $Y = $screen.Y }
$bitmap = New-Object System.Drawing.Bitmap $W, $H
$g = [System.Drawing.Graphics]::FromImage($bitmap)
$g.CopyFromScreen($X, $Y, 0, 0, (New-Object System.Drawing.Size $W, $H))
$g.Dispose()
$bitmap.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bitmap.Dispose()
Write-Output ("captured " + $Out + " " + $W + "x" + $H)
